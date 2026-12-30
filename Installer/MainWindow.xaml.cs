using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using HardwareHub;

namespace HardwareHubInstaller
{
    public partial class MainWindow : Window
    {
        private const string AppFolder = "驱动管理器";
        private const string AppFile = AppFolder + ".exe";
        private const string LegacyFile = "HardwareHub.exe";
        private bool installing;
        private bool launching;
        private string? installedPath;

        public MainWindow()
        {
            InitializeComponent();
            ContentRendered += (_, _) => StartupCard.Dismiss();
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && args[1] == "--update")
            {
                PrepareUpdate(args);
                return;
            }
            var programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            var existing = new[] { AppFolder, "Hardware Hub", "HardwareHub" }
                .Select(name => Path.Combine(programs, name)).FirstOrDefault(HasInstallation);
            DisplayDirectory(existing ?? Path.Combine(programs, AppFolder));
        }

        private static bool HasLegacyInstallation(string directory)
        {
            var path = Path.Combine(directory, LegacyFile);
            return File.Exists(path) && FileVersionInfo.GetVersionInfo(path).ProductName == "HardwareHub";
        }

        private static bool HasInstallation(string directory) =>
            File.Exists(Path.Combine(directory, AppFile)) || HasLegacyInstallation(directory);

        // The text box shows the final destination. Resolving it again must be idempotent.
        private static string ResolveDirectory(string input)
        {
            var path = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
            if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/'))
                throw new ArgumentException(@"请选择本机文件夹，例如 E:\Test。");

            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (full.Length == root.Length) return Path.Combine(root, AppFolder);
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(Path.GetFileName(full), AppFolder, StringComparison.OrdinalIgnoreCase) ||
                HasInstallation(full)) return full;
            return Path.Combine(full, AppFolder);
        }

        private void DisplayDirectory(string directory)
        {
            InstallPathBox.Text = directory;
            InstallPathBox.CaretIndex = directory.Length;
            InstallPathBox.ScrollToEnd();
            ErrorText.Visibility = Visibility.Collapsed;
        }

        private void InstallPathBox_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            if (installing || installedPath != null) return;
            try { DisplayDirectory(ResolveDirectory(InstallPathBox.Text)); }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException)
            {
                ShowError(ex.Message);
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (installing) e.Cancel = true;
            base.OnClosing(e);
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var current = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            try
            {
                var parent = Directory.GetParent(ResolveDirectory(InstallPathBox.Text));
                if (parent?.Exists == true) current = parent.FullName;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException)
            {
                // The picker remains usable even when the typed path is invalid.
            }
            using var picker = new FolderBrowserDialog
            {
                Description = "选择上级文件夹，安装程序会自动创建“驱动管理器”文件夹。",
                ShowNewFolderButton = true,
                SelectedPath = current
            };
            if (picker.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            try { DisplayDirectory(ResolveDirectory(picker.SelectedPath)); }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (installing) return;
            if (updateMode) { Close(); return; }
            if (launching)
            {
                if (InstallButton.IsEnabled) Close();
                return;
            }
            if (installedPath != null)
            {
                await LaunchInstalledAppAsync(installedPath);
                return;
            }

            bool createShortcut = DesktopShortcutCheckBox.IsChecked == true;
            try
            {
                var directory = ResolveDirectory(InstallPathBox.Text);
                DisplayDirectory(directory);
                var target = Path.Combine(directory, AppFile);
                bool legacy = HasLegacyInstallation(directory);
                bool updating = legacy || File.Exists(target);
                if (Directory.Exists(directory) && !updating && Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    ShowError("该目录已包含其他文件。请选择空文件夹或原来的驱动管理器目录。");
                    return;
                }
                if (updating && System.Windows.MessageBox.Show(this,
                    "该目录已有驱动管理器。请关闭已运行的程序，是否更新主程序和配套文件？\n" + directory,
                    "确认更新", MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;

                installing = true;
                InstallButton.IsEnabled = Options.IsEnabled = false;
                ErrorText.Visibility = Visibility.Collapsed;
                StatusPanel.Visibility = Visibility.Visible;
                StatusText.Text = "正在安装驱动管理器…";
                InstallProgress.Value = 0;
                var progress = new Progress<int>(value => InstallProgress.Value = value);
                await Task.Run(() => ExtractApplication(directory, progress, legacy));
                installedPath = target;
                InstallButton.Content = "启动应用";
                InstallProgress.Value = 100;
                StatusText.Text = "安装完成，可从安装目录启动驱动管理器。";
                if ((createShortcut || legacy) && UpdateDesktopShortcut(target, createShortcut))
                    StatusText.Text = "安装完成，桌面快捷方式已就绪。";
            }
            catch (Exception ex)
            {
                ShowError((installedPath == null ? "安装失败，" : "已安装，更新快捷方式失败。") + ex.Message);
            }
            finally
            {
                installing = false;
                InstallButton.IsEnabled = true;
                Options.IsEnabled = installedPath == null;
            }
        }

        private async Task LaunchInstalledAppAsync(string path)
        {
            launching = true;
            InstallButton.IsEnabled = false;
            ErrorText.Visibility = Visibility.Collapsed;
            StatusPanel.Visibility = Visibility.Visible;
            StatusText.Text = "正在启动驱动管理器…";
            try
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if (!IsVisible) return;

                // Scope the notification to this launch, even if another copy is running.
                var launchId = Guid.NewGuid().ToString("N");
                using var ready = new EventWaitHandle(false, EventResetMode.ManualReset,
                    @"Local\HardwareHub.Setup." + launchId);
                var start = new ProcessStartInfo(path)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(path)
                };
                start.EnvironmentVariables["HARDWAREHUB_SETUP_READY"] = launchId;
                using var app = await Task.Run(() => Process.Start(start))
                    ?? throw new InvalidOperationException("未能创建应用进程。");
                var elapsed = Stopwatch.StartNew();
                bool slow = false;
                while (IsVisible)
                {
                    if (ready.WaitOne(0))
                    {
                        Close();
                        return;
                    }
                    if (app.HasExited)
                        throw new InvalidOperationException($"应用已提前退出（0x{app.ExitCode:X8}）。");
                    if (!slow && elapsed.Elapsed.TotalSeconds >= 45)
                    {
                        slow = true;
                        InstallButton.Content = "关闭安装器";
                        InstallButton.IsEnabled = true;
                        ShowError("应用仍在启动，尚未收到主界面就绪通知。可关闭安装器，应用会继续运行。");
                    }
                    await Task.Delay(slow ? 500 : 80);
                }
            }
            catch (Exception ex)
            {
                if (IsVisible) ShowError("无法启动驱动管理器。" + ex.Message);
            }
            finally
            {
                launching = false;
                InstallButton.Content = "启动应用";
                InstallButton.IsEnabled = true;
            }
        }

        private static void ExtractApplication(string directory, IProgress<int> progress, bool legacy,
            Action? verifyStartup = null)
        {
            using var source = typeof(MainWindow).Assembly.GetManifestResourceStream("HardwareHub.zip")
                ?? throw new InvalidDataException("请重新下载安装包。");
            using var zip = new ZipArchive(source, ZipArchiveMode.Read);
            var files = zip.Entries.Where(e => e.Name.Length > 0)
                .OrderBy(e => e.FullName == AppFile).ToArray();
            long total = files.Sum(e => e.Length);
            if (total == 0 || zip.GetEntry(AppFile) == null || zip.GetEntry(AppFolder + ".dll") == null)
                throw new InvalidDataException("安装包不完整，请重新下载。");

            var stage = Directory.CreateDirectory(Path.Combine(directory, ".setup-" + Guid.NewGuid().ToString("N"))).FullName;
            var pending = Path.Combine(stage, "new") + Path.DirectorySeparatorChar;
            var applied = new Stack<(string Target, string? Backup)>();
            bool keepBackup = false;
            try
            {
                long copied = 0;
                int reported = 0;
                foreach (var entry in files)
                {
                    var path = Path.GetFullPath(Path.Combine(pending, entry.FullName));
                    if (!path.StartsWith(pending, StringComparison.OrdinalIgnoreCase) || entry.FullName.Contains(":"))
                        throw new InvalidDataException("安装包内的文件路径无效。");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using var input = entry.Open();
                    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    input.CopyTo(output);
                    if (output.Length != entry.Length)
                        throw new InvalidDataException("安装包不完整，请重新下载。");
                    copied += entry.Length;
                    int percent = (int)(copied * 94 / total);
                    if (percent > reported) progress.Report(reported = percent);
                }
                // Commit the executable last. Keep each replaced file until the update completes.
                foreach (var entry in files)
                {
                    var path = Path.GetFullPath(Path.Combine(pending, entry.FullName));
                    var target = Path.Combine(directory, path.Substring(pending.Length));
                    var parent = Directory.CreateDirectory(Path.GetDirectoryName(target));
                    for (var folder = parent; folder != null && folder.FullName.Length > directory.TrimEnd('\\').Length; folder = folder.Parent)
                        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("安装目录中含有链接文件夹，请选择其他目录。");
                    string? backup = null;
                    if (File.Exists(target))
                    {
                        backup = Path.Combine(stage, applied.Count + ".bak");
                        File.Replace(path, target, backup);
                    }
                    else File.Move(path, target);
                    applied.Push((target, backup));
                }
                if (legacy)
                {
                    foreach (var oldName in new[] { LegacyFile, "HardwareHub.dll", "HardwareHub.pri",
                        "HardwareHub.deps.json", "HardwareHub.runtimeconfig.json" })
                    {
                        var oldPath = Path.Combine(directory, oldName);
                        if (!File.Exists(oldPath)) continue;
                        var backup = Path.Combine(stage, oldName);
                        File.Move(oldPath, backup);
                        applied.Push((oldPath, backup));
                    }
                }
                progress.Report(99);
                verifyStartup?.Invoke();
            }
            catch (StartupPendingException)
            {
                // A live process may still hold the new files. Never roll back under it.
                keepBackup = true;
                throw new IOException("新版仍在启动。请检查主界面。旧文件保存在 " + stage);
            }
            catch
            {
                foreach (var file in applied)
                {
                    try
                    {
                        if (file.Backup == null) File.Delete(file.Target);
                        else if (File.Exists(file.Target)) File.Replace(file.Backup, file.Target, null);
                        else File.Move(file.Backup, file.Target);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { keepBackup = true; }
                }
                if (keepBackup) throw new IOException("部分文件无法还原，备份保存在 " + stage);
                throw;
            }
            finally
            {
                if (!keepBackup)
                {
                    try { Directory.Delete(stage, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static bool UpdateDesktopShortcut(string target, bool create)
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!Directory.Exists(desktop)) throw new DirectoryNotFoundException("未找到桌面文件夹。");
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("Windows 快捷方式组件不可用。");
            var shell = Activator.CreateInstance(shellType);
            try
            {
                var oldTarget = Path.Combine(Path.GetDirectoryName(target), LegacyFile);
                string? previous = null;
                foreach (var path in Directory.EnumerateFiles(desktop, "驱动控制台*.lnk"))
                {
                    dynamic oldLink = ((dynamic)shell).CreateShortcut(path);
                    try
                    {
                        if (!string.Equals((string)oldLink.TargetPath, oldTarget, StringComparison.OrdinalIgnoreCase)) continue;
                        previous = path;
                        break;
                    }
                    finally { Marshal.FinalReleaseComObject(oldLink); }
                }
                if (!create && previous == null) return false;
                for (int index = 1; ; index++)
                {
                    string name = index == 1 ? "驱动管理器.lnk" : $"驱动管理器 ({index}).lnk";
                    var shortcutPath = Path.Combine(desktop, name);
                    dynamic link = ((dynamic)shell).CreateShortcut(shortcutPath);
                    try
                    {
                        if (File.Exists(shortcutPath) &&
                            !string.Equals((string)link.TargetPath, target, StringComparison.OrdinalIgnoreCase)) continue;
                        link.TargetPath = target;
                        link.WorkingDirectory = Path.GetDirectoryName(target);
                        link.IconLocation = target + ",0";
                        link.Description = "打开驱动管理器";
                        link.Save();
                        if (previous != null) File.Delete(previous);
                        return true;
                    }
                    finally { Marshal.FinalReleaseComObject(link); }
                }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        private void ShowError(string message)
        {
            StatusPanel.Visibility = Visibility.Collapsed;
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
