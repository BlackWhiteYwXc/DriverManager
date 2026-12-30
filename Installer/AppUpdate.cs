using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace HardwareHubInstaller
{
    public partial class MainWindow
    {
        private bool updateMode;
        private sealed class StartupPendingException : Exception { }

        private void PrepareUpdate(string[] args)
        {
            updateMode = installing = true;
            Title = HeaderTitle.Text = "正在更新驱动管理器";
            HeaderLabel.Text = "// DRIVER MANAGER   /   UPDATE";
            Options.Visibility = Visibility.Collapsed;
            StatusPanel.Visibility = Visibility.Visible;
            StatusText.Text = "正在确认安装目录…";
            FooterLabel.Text = $"Windows x64   /   v{typeof(MainWindow).Assembly.GetName().Version.ToString(3)}";
            InstallButton.IsEnabled = false;
            InstallButton.Content = "更新中";
            ContentRendered += async (_, _) => await ApplyUpdateAsync(args);
        }

        private async Task ApplyUpdateAsync(string[] args)
        {
            if (!installing) return;
            try
            {
                if (args.Length != 4 || !int.TryParse(args[2], out int pid) ||
                    !Guid.TryParseExact(args[3], "N", out var ticket))
                    throw new InvalidOperationException("更新请求无效。");

                using var accepted = EventWaitHandle.OpenExisting(@"Local\HardwareHub.Update." + ticket.ToString("N"));
                using var parent = Process.GetProcessById(pid);
                var exe = parent.MainModule.FileName;
                var directory = Path.GetDirectoryName(exe);
                var dll = Path.Combine(directory, AppFolder + ".dll");
                if (!string.Equals(Path.GetFileName(exe), AppFile, StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(dll) || FileVersionInfo.GetVersionInfo(dll).ProductName != AppFolder ||
                    typeof(MainWindow).Assembly.GetName().Version <= System.Reflection.AssemblyName.GetAssemblyName(dll).Version ||
                    (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("无法确认当前程序目录或更新版本。");

                // Confirm write access before asking the running application to exit.
                using (File.Create(Path.Combine(directory, ".probe-" + Guid.NewGuid().ToString("N")), 4096,
                    FileOptions.DeleteOnClose)) { }
                StatusText.Text = "正在等待旧版本退出…";
                accepted.Set();
                if (!await Task.Run(() => parent.WaitForExit(30000)))
                    throw new IOException("旧版本仍在运行，请关闭后重试。");

                StatusText.Text = "正在更新应用和软件识别库…";
                var progress = new Progress<int>(value =>
                {
                    InstallProgress.Value = value;
                    if (value == 99) StatusText.Text = "正在启动新版驱动管理器…";
                });
                await Task.Run(() => ExtractApplication(directory, progress, false, () => VerifyStartup(exe)));
                installing = false;
                Close();
            }
            catch (Exception ex)
            {
                installing = false;
                Title = HeaderTitle.Text = "未能完成更新";
                ShowError(ex is IOException && (ex.HResult & 0xffff) is 32 or 33
                    ? "有文件正在使用，更新已取消。请关闭其他驱动管理器窗口后重新尝试。"
                    : ex.Message);
                InstallButton.Content = "关闭";
                InstallButton.IsEnabled = true;
            }
        }

        private static void VerifyStartup(string exe)
        {
            var id = Guid.NewGuid().ToString("N");
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\HardwareHub.Setup." + id);
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)
            };
            start.EnvironmentVariables["HARDWAREHUB_SETUP_READY"] = id;
            using var app = Process.Start(start) ?? throw new IOException("新版无法启动。");
            var timer = Stopwatch.StartNew();
            while (!ready.WaitOne(100))
            {
                if (app.HasExited) throw new IOException("新版启动后提前退出，已回退到旧版本。");
                if (timer.Elapsed.TotalSeconds > 45) throw new StartupPendingException();
            }
        }
    }
}
