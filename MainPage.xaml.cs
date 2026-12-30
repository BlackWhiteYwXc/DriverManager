using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;

namespace HardwareHub;

public sealed partial class MainPage : Page
{
    private readonly ObservableCollection<SoftwareEntry> entries = new();
    private readonly string dataFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub", "entries.json");
    private bool darkTheme;
    private ScrollViewer? softwareScrollViewer;
    private bool isDraggingSoftwareScrollThumb;
    private double softwareScrollDragStartY;
    private double softwareScrollDragStartOffset;

    public MainPage()
    {
        InitializeComponent();
        VersionFooter.Text = $"DRIVER MANAGER  /  v{ReleaseUpdates.Current}";
        AppLogoImage.Source = AppLogo.Load();
        SoftwareList.ItemsSource = entries;
        LoadEntries();
        RefreshList();
        Loaded += OnPageLoaded;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        CompositionTarget.Rendered += OnFirstFrame;
        _ = StartupCheckAsync();
        if (!File.Exists(dataFile)) _ = ScanAfterLoadAsync();
    }

    private static void OnFirstFrame(object? sender, object args)
    {
        CompositionTarget.Rendered -= OnFirstFrame;
        StartupCard.Dismiss();

        const string key = "HARDWAREHUB_SETUP_READY";
        if (!Guid.TryParseExact(Environment.GetEnvironmentVariable(key), "N", out var launchId)) return;
        Environment.SetEnvironmentVariable(key, null);
        try
        {
            using var ready = EventWaitHandle.OpenExisting($@"Local\HardwareHub.Setup.{launchId:N}");
            ready.Set();
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            // The installer can be closed independently while the app loads.
            Debug.WriteLine(ex);
        }
    }

    private void SoftwareScrollHost_Loaded(object sender, RoutedEventArgs e)
    {
        SoftwareList.ApplyTemplate();
        softwareScrollViewer = FindDescendant<ScrollViewer>(SoftwareList);
        if (softwareScrollViewer != null)
        {
            softwareScrollViewer.ViewChanged += (_, _) => UpdateSoftwareScrollIndicator();
            softwareScrollViewer.SizeChanged += (_, _) => UpdateSoftwareScrollIndicator();
        }
        SoftwareList.SizeChanged += (_, _) => UpdateSoftwareScrollIndicator();
        SoftwareScrollTrack.SizeChanged += (_, _) => UpdateSoftwareScrollIndicator();
        DispatcherQueue.TryEnqueue(UpdateSoftwareScrollIndicator);
    }

    private void SoftwareList_Loaded(object sender, RoutedEventArgs e)
    {
        SoftwareList.ApplyTemplate();
        softwareScrollViewer ??= FindDescendant<ScrollViewer>(SoftwareList);
        if (softwareScrollViewer != null)
        {
            softwareScrollViewer.ViewChanged += (_, _) => UpdateSoftwareScrollIndicator();
            softwareScrollViewer.SizeChanged += (_, _) => UpdateSoftwareScrollIndicator();
        }
        UpdateSoftwareScrollIndicator();
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private void UpdateSoftwareScrollIndicator()
    {
        if (softwareScrollViewer == null) return;
        var trackHeight = SoftwareScrollTrack.ActualHeight;
        var scrollableHeight = softwareScrollViewer.ScrollableHeight;
        var viewportHeight = softwareScrollViewer.ViewportHeight;
        if (trackHeight <= 0 || scrollableHeight <= 0 || viewportHeight <= 0)
        {
            SoftwareScrollTrack.Visibility = Visibility.Visible;
            SoftwareScrollThumb.Height = 44;
            SoftwareScrollThumb.Margin = new Thickness(0);
            return;
        }

        SoftwareScrollTrack.Visibility = Visibility.Visible;
        var thumbHeight = Math.Min(trackHeight, Math.Max(34, trackHeight * viewportHeight / softwareScrollViewer.ExtentHeight));
        var travel = Math.Max(0, trackHeight - thumbHeight);
        var progress = Math.Clamp(softwareScrollViewer.VerticalOffset / scrollableHeight, 0, 1);
        SoftwareScrollThumb.Height = thumbHeight;
        SoftwareScrollThumb.Margin = new Thickness(0, travel * progress, 0, 0);
    }

    private void SoftwareScrollRail_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (softwareScrollViewer == null || softwareScrollViewer.ScrollableHeight <= 0) return;
        var pointY = e.GetCurrentPoint(SoftwareScrollRail).Position.Y;
        var thumbTop = SoftwareScrollThumb.Margin.Top;
        var thumbHeight = SoftwareScrollThumb.ActualHeight;
        var trackHeight = SoftwareScrollTrack.ActualHeight;
        var travel = Math.Max(1, trackHeight - thumbHeight);
        var isThumbHit = pointY >= thumbTop && pointY <= thumbTop + thumbHeight;
        var startOffset = softwareScrollViewer.VerticalOffset;
        if (!isThumbHit)
        {
            var thumbTarget = Math.Clamp(pointY - thumbHeight / 2, 0, travel);
            startOffset = thumbTarget / travel * softwareScrollViewer.ScrollableHeight;
            softwareScrollViewer.ChangeView(null, startOffset, null, true);
        }
        isDraggingSoftwareScrollThumb = true;
        softwareScrollDragStartY = pointY;
        softwareScrollDragStartOffset = startOffset;
        SoftwareScrollRail.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void SoftwareScrollRail_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!isDraggingSoftwareScrollThumb || softwareScrollViewer == null) return;
        var travel = Math.Max(1, SoftwareScrollTrack.ActualHeight - SoftwareScrollThumb.ActualHeight);
        var deltaY = e.GetCurrentPoint(SoftwareScrollRail).Position.Y - softwareScrollDragStartY;
        var offset = softwareScrollDragStartOffset + deltaY / travel * softwareScrollViewer.ScrollableHeight;
        softwareScrollViewer.ChangeView(null, Math.Clamp(offset, 0, softwareScrollViewer.ScrollableHeight), null, true);
        e.Handled = true;
    }

    private void SoftwareScrollRail_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        isDraggingSoftwareScrollThumb = false;
        SoftwareScrollRail.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void SoftwareScrollRail_PointerCaptureLost(object sender, PointerRoutedEventArgs e) => isDraggingSoftwareScrollThumb = false;

    private async Task ScanAfterLoadAsync()
    {
        await Task.Delay(600);
        while (IsLoaded && !Desk.IsEnabled) await Task.Delay(250);
        if (IsLoaded && XamlRoot != null) Scan_Click(this, new RoutedEventArgs());
    }

    private void RefreshList()
    {
        var query = SearchBox?.Text?.Trim() ?? "";
        SoftwareList.ItemsSource = entries.Where(x => string.IsNullOrWhiteSpace(query) || x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) || x.HardwareTypes.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
        SummaryText.Text = $"{entries.Count} 个入口";
    }

    private void LoadEntries()
    {
        try
        {
            if (!File.Exists(dataFile)) return;
            foreach (var e in JsonSerializer.Deserialize<List<SoftwareEntry>>(File.ReadAllText(dataFile)) ?? [])
            {
                // Remove previously accepted installer, compatibility, and cleanup helpers
                // from the launcher list when it is next opened.
                if (string.IsNullOrWhiteSpace(e.TargetPath)) e.TargetPath = e.Path;
                bool gHub = GHub.IsEntry(e);
                if (!gHub && IsBackgroundComponent($"{e.Name} {e.Path} {e.TargetPath}")) continue;
                var savedExecutable = e.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(e.Path) ? e.Path : e.TargetPath;
                if (!gHub && File.Exists(savedExecutable) && savedExecutable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !IsUserFacingExecutable(savedExecutable)) continue;
                var metadataPath = e.TargetPath;
                if (e.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    try { var shellType = Type.GetTypeFromProgID("WScript.Shell"); if (shellType != null) { var shell = Activator.CreateInstance(shellType)!; dynamic shortcut = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { e.Path })!; metadataPath = (string)shortcut.TargetPath; } } catch { }
                }
                if (IsDesktopShortcut(e.Path) && File.Exists(metadataPath))
                {
                    e.TargetPath = metadataPath;
                    e.Path = metadataPath;
                }
                if (string.IsNullOrWhiteSpace(e.Publisher) || e.Publisher is "未知厂商" or "手动添加")
                {
                    var company = File.Exists(metadataPath) ? FileVersionInfo.GetVersionInfo(metadataPath).CompanyName : "";
                    e.Publisher = ControllerCatalog.Match(e.Name, company + " " + metadataPath)?.Brand
                        ?? (!string.IsNullOrWhiteSpace(company) ? company : GuessPublisher(e.Name + " " + metadataPath));
                }
                // Pre-feature lists were guesses. Clear those unless the user explicitly confirmed a type.
                if (!e.HardwareTypeConfirmed) e.HardwareTypes = [];
                entries.Add(e);
            }
            SaveEntries();
        }
        catch { }
    }
    private void SaveEntries()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dataFile)!);
        File.WriteAllText(dataFile, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        using var cancellation = new CancellationTokenSource();
        var progressDialog = CreateScanProgressDialog();
        var scanTask = Task.Run(() => ScanCandidates(cancellation.Token), cancellation.Token);
        var dialogTask = ShowProgressDialogAsync(progressDialog);
        var finishedTask = await Task.WhenAny(scanTask, dialogTask);
        if (finishedTask == dialogTask)
        {
            cancellation.Cancel();
            try { await scanTask; } catch (OperationCanceledException) { }
            return;
        }
        progressDialog.Hide();
        await dialogTask;
        List<SoftwareEntry> found;
        try { found = await scanTask; }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { await ShowMessage($"扫描未能完成：{ex.Message}", "扫描出错"); return; }
        var candidates = found.Where(c => !entries.Any(x => SameProgram(x, c))).ToList();
        if (candidates.Count == 0) { await ShowMessage("没有发现新的候选软件。你也可以用“手动添加”选择快捷方式或程序文件。", "扫描完成"); return; }
        var cards = new StackPanel { Spacing = 8, Width = 544 };
        var checks = new List<CheckBox>();
        foreach (var candidate in candidates)
        {
            var detail = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            detail.Children.Add(new TextBlock { Text = candidate.Name, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = DialogBrush("#171A1B", "#F1F2EF"), TextTrimming = TextTrimming.CharacterEllipsis });
            detail.Children.Add(new TextBlock { Text = $"{candidate.Publisher}   /   {EntryKindLabel(candidate.Path)}", FontSize = 11, Foreground = DialogBrush("#707778", "#A1A7A6"), TextTrimming = TextTrimming.CharacterEllipsis });
            detail.Children.Add(new TextBlock { Text = DisplayEntryPath(candidate.Path), FontSize = 10, Foreground = DialogBrush("#707778", "#A1A7A6"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 470 });
            var check = new CheckBox { Content = detail, Tag = candidate, MinHeight = 76, Width = 544, Style = (Style)Resources["ScanCandidateCheckBoxStyle"] };
            checks.Add(check);
            cards.Children.Add(check);
        }
        var content = new StackPanel { Spacing = 12, Width = 544 };
        content.Children.Add(DialogEyebrow("// HARDWARE DISCOVERY"));
        content.Children.Add(new TextBlock { Text = $"发现 {candidates.Count} 个可用入口", FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = DialogBrush("#171A1B", "#F1F2EF") });
        content.Children.Add(new TextBlock { Text = "选择要添加到驱动管理器的软件。点击整张卡片即可勾选。", FontSize = 12, Foreground = DialogBrush("#707778", "#A1A7A6"), TextWrapping = TextWrapping.Wrap });
        var scroll = new ScrollViewer { Content = cards, Width = 560, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = DialogBrush("#00000000", "#00000000") };
        content.Children.Add(scroll);
        var dialog = CreateStyledDialog("确认扫描结果", content, "加入已选项目 (0)", "取消");
        dialog.Dialog.Width = 620;
        dialog.PrimaryButton!.IsEnabled = false;
        void UpdateSelection()
        {
            var selected = checks.Count(x => x.IsChecked == true);
            dialog.PrimaryButton.Content = $"加入已选项目 ({selected})";
            dialog.PrimaryButton.IsEnabled = selected > 0;
        }
        foreach (var check in checks)
        {
            check.Checked += (_, _) => UpdateSelection();
            check.Unchecked += (_, _) => UpdateSelection();
        }
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            foreach (var check in checks) if (check.IsChecked == true && check.Tag is SoftwareEntry item) entries.Add(item);
            SaveEntries(); RefreshList();
        }
    }

    private ContentDialog CreateScanProgressDialog()
    {
        var ring = new ProgressRing
        {
            Width = 42,
            Height = 42,
            IsActive = true,
            Foreground = DialogBrush("#6E5600", "#F2E500")
        };
        var icon = new FontIcon
        {
            Glyph = "\uE721",
            FontSize = 15,
            Foreground = DialogBrush("#383400", "#282500"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var scanGlyph = new Grid();
        scanGlyph.Children.Add(ring);
        scanGlyph.Children.Add(icon);
        var scanMark = new Border
        {
            Width = 58,
            Height = 58,
            Background = DialogBrush("#E5D800", "#F2E500"),
            BorderBrush = DialogBrush("#C9BD00", "#C9BD00"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = scanGlyph
        };

        var statusContent = new StackPanel { Spacing = 8 };
        statusContent.Children.Add(new TextBlock
        {
            Text = "DISCOVERY  /  ACTIVE",
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Saira, Consolas"),
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 120,
            Foreground = DialogBrush("#6E5600", "#F2E500")
        });
        statusContent.Children.Add(new ProgressBar
        {
            Height = 5,
            IsIndeterminate = true,
            Foreground = DialogBrush("#6E5600", "#F2E500"),
            Background = DialogBrush("#D5D9D6", "#45494A")
        });
        var statusPanel = new Border
        {
            Padding = new Thickness(14, 12, 14, 12),
            Background = DialogBrush("#F0F1EF", "#2B2F30"),
            BorderBrush = DialogBrush("#D5D9D6", "#3A3F40"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Child = statusContent
        };

        var content = new StackPanel
        {
            Width = 400,
            Spacing = 16,
            Padding = new Thickness(0, 2, 0, 0)
        };
        content.Children.Add(DialogEyebrow("// HARDWARE DISCOVERY"));
        var intro = new Grid { ColumnSpacing = 16 };
        intro.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        intro.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        intro.Children.Add(scanMark);
        var copy = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock
        {
            Text = "正在扫描电脑",
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = DialogBrush("#171A1B", "#F1F2EF")
        });
        copy.Children.Add(new TextBlock
        {
            Text = "正在查找可直接启动的硬件控制软件",
            FontSize = 12,
            Foreground = DialogBrush("#707778", "#A1A7A6"),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 310
        });
        Grid.SetColumn(copy, 1);
        intro.Children.Add(copy);
        content.Children.Add(intro);
        content.Children.Add(statusPanel);
        content.Children.Add(new TextBlock
        {
            Text = "SCAN IN PROGRESS     ·     这通常只需几秒",
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Saira, Microsoft YaHei UI"),
            FontSize = 10,
            CharacterSpacing = 45,
            Foreground = DialogBrush("#707778", "#A1A7A6")
        });
        var dialog = CreateStyledDialog("正在扫描电脑", content, null, "取消扫描");
        dialog.Dialog.Width = 500;
        dialog.Dialog.Closed += (_, _) => ring.IsActive = false;
        return dialog.Dialog;
    }

    private static async Task ShowProgressDialogAsync(ContentDialog dialog) => await dialog.ShowAsync();

    private static List<SoftwareEntry> ScanCandidates(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (GHub.InstalledExecutable() is { } gHubMain) paths.Add(gHubMain);
        var registryByPath = new Dictionary<string, (string Name, string Publisher)>(StringComparer.OrdinalIgnoreCase);
        var registryByName = new Dictionary<string, (string Name, string Publisher)>(StringComparer.OrdinalIgnoreCase);
        // Use installed program locations and Start Menu app registrations. Desktop links are
        // intentionally excluded because they can be deleted or moved by the user.
        var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) };
        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { if (Directory.Exists(root)) foreach (var p in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories)) { cancellationToken.ThrowIfCancellationRequested(); paths.Add(p); } }
            catch (OperationCanceledException) { throw; }
            catch { }
        }
        var installLocations = new List<(string Path, string Name, string Publisher)>();
        var registeredInstallFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine }) foreach (var keyPath in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var key = hive.OpenSubKey(keyPath); if (key == null) continue;
            foreach (var sub in key.GetSubKeyNames())
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var app = key.OpenSubKey(sub);
                var name = app?.GetValue("DisplayName") as string;
                var publisher = app?.GetValue("Publisher") as string ?? "";
                var icon = app?.GetValue("DisplayIcon") as string;
                var installLocation = app?.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(name) || !IsSupportedController(name) || IsBackgroundComponent(name)) continue;
                registryByName[NormalizeName(name)] = (name, publisher);
                var hasPrimaryLauncher = false;
                if (!string.IsNullOrWhiteSpace(icon))
                {
                    var p = icon.Split(',')[0].Trim('"');
                    if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(p) && IsUserFacingExecutable(p) && !IsBackgroundComponent(p) && !IsMaintenanceTool(Path.GetFileName(p)))
                    {
                        paths.Add(p);
                        registryByPath[NormalizeProgram(p)] = (name, publisher);
                        hasPrimaryLauncher = true;
                    }
                }
                // The registered DisplayIcon usually points to the real app launcher. Only
                // search inside InstallLocation when Windows has no usable primary launcher.
                if (!string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation))
                {
                    if (GHub.IsProduct(name) && File.Exists(Path.Combine(installLocation, "lghub.exe")))
                        paths.Add(Path.Combine(installLocation, "lghub.exe"));
                    registeredInstallFolders.Add(NormalizeProgram(installLocation));
                    if (!hasPrimaryLauncher) installLocations.Add((installLocation, name, publisher));
                }
            }
        }

        void ScanInstallFolder(string folder, string knownName = "", string knownPublisher = "")
        {
            try
            {
                foreach (var exe in Directory.EnumerateFiles(folder, "*.exe", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var info = FileVersionInfo.GetVersionInfo(exe);
                        var stem = Path.GetFileNameWithoutExtension(exe);
                        if (IsBackgroundComponent(stem + " " + info.FileDescription) || IsMaintenanceTool(stem) || !IsUserFacingExecutable(exe)) continue;
                        if (!IsSupportedController(stem) && !IsSupportedController(info.FileDescription ?? "")) continue;
                        paths.Add(exe);
                        registryByPath[NormalizeProgram(exe)] = (knownName, knownPublisher);
                    }
                    catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Read launchable executables from each matched product's registered install folder.
        foreach (var location in installLocations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScanInstallFolder(location.Path, location.Name, location.Publisher);
        }

        // Also look for recognizable controller-app folders directly on fixed drives. This
        // covers portable installs and vendor folders that have no uninstall registry entry.
        var vendorFolders = new[] { "asus", "nvidia", "amd", "advanced micro devices", "intel", "realtek", "razer", "logitech", "steelseries", "corsair", "msi", "gigabyte", "asrock", "lenovo", "dell", "hp", "elgato", "creative" };
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var containers = new List<string> { drive.RootDirectory.FullName };
            foreach (var special in new[] { "Program Files", "Program Files (x86)" })
            {
                var path = Path.Combine(drive.RootDirectory.FullName, special);
                if (Directory.Exists(path)) containers.Add(path);
            }

            foreach (var container in containers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IEnumerable<string> folders;
                try { folders = Directory.EnumerateDirectories(container).ToList(); }
                catch (OperationCanceledException) { throw; }
                catch { continue; }
                foreach (var folder in folders)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (registeredInstallFolders.Contains(NormalizeProgram(folder))) continue;
                    var folderName = Path.GetFileName(folder);
                    if (IsSupportedController(folderName))
                    {
                        ScanInstallFolder(folder, folderName);
                        continue;
                    }
                    if (ControllerCatalog.IsVendorFolder(folderName))
                    {
                        ScanInstallFolder(folder);
                        continue;
                    }
                    if (!vendorFolders.Any(v => folderName.Contains(v, StringComparison.OrdinalIgnoreCase))) continue;
                    try
                    {
                        foreach (var productFolder in Directory.EnumerateDirectories(folder))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var productName = Path.GetFileName(productFolder);
                            if (IsSupportedController(productName)) ScanInstallFolder(productFolder, productName, folderName);
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
        }

        // Store apps such as AMD Software are registered in AppsFolder, not as ordinary
        // .lnk files or Win32 uninstall entries. Read their registered launch identities.
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType != null)
            {
                dynamic shell = Activator.CreateInstance(shellType)!;
                dynamic appFolder = shell.NameSpace("shell:AppsFolder");
                foreach (dynamic appItem in appFolder.Items())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = (string)appItem.Name;
                    var appId = (string)appItem.Path;
                    if (string.IsNullOrWhiteSpace(appId) || !IsSupportedController(name) || IsBackgroundComponent(name + " " + appId)) continue;
                    // AppsFolder also exposes ordinary Win32 shortcuts by executable path.
                    // Those are already handled by registry/install scanning and are not AUMIDs.
                    if (appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || appId.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                    var appPath = $"shell:AppsFolder\\{appId}";
                    paths.Add(appPath);
                    registryByPath[NormalizeProgram(appPath)] = (name, GuessPublisher(name));
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        var result = new List<SoftwareEntry>();
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var name = Path.GetFileNameWithoutExtension(path); var target = path;
                var isAppsFolderEntry = IsAppsFolderEntry(path);
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var shellType = Type.GetTypeFromProgID("WScript.Shell"); if (shellType == null) continue;
                    var shell = Activator.CreateInstance(shellType)!; dynamic shortcut = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { path })!; target = (string)shortcut.TargetPath; if (!string.IsNullOrWhiteSpace(shortcut.Description)) name = shortcut.Description;
                    if (string.IsNullOrEmpty(target)) continue;
                }
                var isShortcut = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                // Store apps and shell-folder links have non-file targets, but their .lnk entries remain launchable.
                if (!isAppsFolderEntry && !IsAppsFolderEntry(target) && (string.IsNullOrWhiteSpace(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(target) || !IsUserFacingExecutable(target))) continue;
                var stem = Path.GetFileNameWithoutExtension(target);
                if (GHub.IsHelper(target)) continue;
                var label = Path.GetFileNameWithoutExtension(path);
                if (IsBackgroundComponent($"{label} {name} {target}")) continue;
                if (IsMaintenanceTool(label) || IsMaintenanceTool(stem)) continue;
                registryByPath.TryGetValue(NormalizeProgram(target), out var regMeta);
                if (string.IsNullOrWhiteSpace(regMeta.Name)) registryByName.TryGetValue(NormalizeName(label), out regMeta);
                var info = IsAppsFolderEntry(target) ? null : FileVersionInfo.GetVersionInfo(target);
                if (IsBackgroundComponent(info?.FileDescription ?? "") || IsMaintenanceTool(info?.FileDescription ?? "")) continue;
                var evidence = $"{info?.CompanyName} {regMeta.Publisher} {(isAppsFolderEntry ? target : Path.GetDirectoryName(target))}";
                var product = ControllerCatalog.Match(label, evidence) ?? ControllerCatalog.Match(stem, evidence)
                    ?? ControllerCatalog.Match(info?.FileDescription, evidence) ?? ControllerCatalog.Match(regMeta.Name, evidence)
                    ?? ControllerCatalog.Match(name, evidence);
                if (product == null && !MatchesLegacy($"{label} {name} {stem} {regMeta.Name}")) continue;
                if (!string.IsNullOrWhiteSpace(info?.FileDescription)) name = info.FileDescription;
                if (!string.IsNullOrWhiteSpace(regMeta.Name) && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = regMeta.Name;
                var publisher = !string.IsNullOrWhiteSpace(info?.CompanyName) ? info.CompanyName : !string.IsNullOrWhiteSpace(regMeta.Publisher) ? regMeta.Publisher : GuessPublisher(name);
                if (isAppsFolderEntry && !string.IsNullOrWhiteSpace(regMeta.Name)) name = regMeta.Name;
                if (product != null)
                {
                    publisher = product.Brand;
                    name = product.Models.Length == 0 ? product.Name
                        : new[] { regMeta.Name, label, info?.FileDescription, stem, name }
                            .FirstOrDefault(n => ControllerCatalog.Match(n, evidence) == product) ?? product.Name;
                }
                if (GHub.IsMain(target))
                {
                    result.Add(new SoftwareEntry { Name = "Logitech G HUB", Publisher = "罗技 Logitech", Path = target, TargetPath = target });
                    continue;
                }
                if (GHub.IsProduct(name) && !IsAppsFolderEntry(target)) continue;
                result.Add(new SoftwareEntry { Name = name, Publisher = publisher, Path = path, TargetPath = target });
            } catch { }
        }
        // Collapse shortcut, registry, and duplicate Start Menu entries for the same app.
        return result.GroupBy(x => NormalizeProgram(x.TargetPath), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).First())
            .GroupBy(x => NormalizeName(x.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => GHub.IsMain(x.Path)).ThenByDescending(x => IsAppsFolderEntry(x.Path)).ThenByDescending(x => x.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).First())
            .OrderBy(x => x.Name).ToList();
    }
    private static readonly string[] ControllerNames = { "nvidia app", "nvidia control panel", "amd software", "radeon settings", "intel graphics command center", "intel arc control", "realtek audio console", "armoury crate", "aura creator", "asus info hub", "asus cyberview portal", "open synapse", "opensynapse", "logitech g hub", "razer synapse", "steelseries gg", "corsair icue", "hyperx ngenuity", "msi center", "gigabyte control center", "rgb fusion", "asrock polychrome", "openrgb", "signalrgb", "fan control", "l-connect", "elgato control center", "alienware command center", "dell peripheral manager", "lenovo vantage", "omen gaming hub", "dolby access", "dts sound unbound", "sonic studio", "sonic radar", "jbl quantumengine", "creative app", "aorus engine", "evga precision x1", "gpu tweak" };
    private static bool MatchesLegacy(string n) => ControllerNames.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase));
    private static bool IsSupportedController(string n) => MatchesLegacy(n) || ControllerCatalog.Match(n, discovery: true) != null;
    private static bool IsDesktopShortcut(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
        var fullPath = Path.GetFullPath(path);
        var desktopRoots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };
        return desktopRoots.Where(root => !string.IsNullOrWhiteSpace(root)).Any(root =>
        {
            var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        });
    }
    private static bool IsAppsFolderEntry(string path) => path.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase);
    private static string GuessPublisher(string n)
    {
        if (ControllerCatalog.Match(n) is { } product) return product.Brand;
        var s = n.ToLowerInvariant();
        if (s.Contains("nvidia")) return "NVIDIA"; if (s.Contains("amd") || s.Contains("radeon")) return "AMD"; if (s.Contains("intel")) return "Intel";
        if (s.Contains("asus") || s.Contains("armoury") || s.Contains("aura")) return "ASUS"; if (s.Contains("realtek")) return "Realtek";
        if (s.Contains("razer")) return "Razer"; if (s.Contains("logitech")) return "Logitech"; if (s.Contains("steelseries")) return "SteelSeries";
        if (s.Contains("corsair")) return "Corsair"; if (s.Contains("openrgb")) return "OpenRGB"; return "未知厂商";
    }
    private static bool IsBackgroundComponent(string n) => new[] { "service", "installer", "uninstaller", "update service", "updater", "crash handler", "telemetry", "helper", "daemon", "firmware updater", "driver setup", "setup.exe", "repair tool", "compatibility", "cleanup", "install manager", "driver checker", "compatibility checker", "broker", "recovery host", "recoveryhost", "watchdog", "worker", "headless", "restart agent" }.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase));
    private static bool IsMaintenanceTool(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name,
            @"unins|installer|firmware|bootloader|crashpad|crashreport|updat(e|er)|setup|pairing|固件|刷机|对码|配对工具|升级工具|卸载|安装程序|更新程序",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static bool IsUserFacingExecutable(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 256) return false;
            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();
            if (peOffset < 0 || peOffset + 92 > stream.Length) return false;
            stream.Position = peOffset;
            if (reader.ReadUInt32() != 0x00004550) return false;
            stream.Position = peOffset + 24;
            var optionalHeaderMagic = reader.ReadUInt16();
            if (optionalHeaderMagic is not (0x10B or 0x20B)) return false;
            stream.Position = peOffset + 24 + 68;
            return reader.ReadUInt16() == 2; // IMAGE_SUBSYSTEM_WINDOWS_GUI
        }
        catch { return false; }
    }
    private static string NormalizeProgram(string p) => string.IsNullOrWhiteSpace(p) ? "" : IsAppsFolderEntry(p) ? p.Trim().Replace('/', '\\').TrimEnd('\\').ToLowerInvariant() : Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant();
    private static string NormalizeName(string n) => string.Join(' ', n.ToLowerInvariant().Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries));
    private static bool SameProgram(SoftwareEntry a, SoftwareEntry b) => (!string.IsNullOrWhiteSpace(a.TargetPath) && string.Equals(NormalizeProgram(a.TargetPath), NormalizeProgram(b.TargetPath), StringComparison.OrdinalIgnoreCase)) || string.Equals(NormalizeName(a.Name), NormalizeName(b.Name), StringComparison.OrdinalIgnoreCase);
    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".lnk"); picker.FileTypeFilter.Add(".exe"); WinRT.Interop.InitializeWithWindow.Initialize(picker, App.WindowHandle);
        var file = await picker.PickSingleFileAsync(); if (file == null) return;
        var info = FileVersionInfo.GetVersionInfo(file.Path);
        var entry = new SoftwareEntry { Name = string.IsNullOrWhiteSpace(info.FileDescription) ? Path.GetFileNameWithoutExtension(file.Path) : info.FileDescription, Publisher = string.IsNullOrWhiteSpace(info.CompanyName) ? "手动添加" : info.CompanyName, Path = file.Path, TargetPath = file.Path };
        entries.Add(entry); SaveEntries(); RefreshList();
    }

    private CancellationTokenSource? currentLaunch;
    private SoftwareEntry? failedEntry;

    private void CloseLaunchPanel()
    {
        failedEntry = null;
        LaunchOverlay.Visibility = Visibility.Collapsed;
        Desk.IsEnabled = true;
    }

    private void DismissLaunch()
    {
        if (currentLaunch != null) currentLaunch.Cancel();
        else CloseLaunchPanel();
    }

    private void StopWaiting_Click(object sender, RoutedEventArgs e) => DismissLaunch();

    private void StopWaiting_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (LaunchOverlay.Visibility != Visibility.Visible) return;
        args.Handled = true;
        DismissLaunch();
    }

    private async void RetryLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (failedEntry is { } entry) await LaunchAsync(entry);
    }

    private async void EditLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (failedEntry is not { } entry) return;
        CloseLaunchPanel();
        await EditEntryAsync(entry);
    }

    private void ShowLaunchFailure(SoftwareEntry entry, LaunchFailure failure)
    {
        failedEntry = entry;
        LaunchTrack.Visibility = Visibility.Collapsed;
        LaunchLabel.Text = "// LAUNCH FAILED";
        LaunchTitle.Text = "无法打开驱动";
        LaunchGlyph.Glyph = "\uE7BA";
        StopWaiting.Content = "关闭  ·  Esc";
        LaunchReason.Text = failure.Reason;
        LaunchAdvice.Text = failure.Advice;
        LaunchFailurePanel.Visibility = Visibility.Visible;
        RetryLaunch.Focus(FocusState.Programmatic);
    }

    private void LaunchTrack_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ((Grid)sender).Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
    }

    private async void SoftwareList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SoftwareEntry entry && failedEntry == null) await LaunchAsync(entry);
    }

    private async Task LaunchAsync(SoftwareEntry entry)
    {
        if (currentLaunch != null) return;
        var animate = new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        LaunchFailure? failure = null;
        var progress = new LaunchProgress();
        using var limit = new CancellationTokenSource();
        currentLaunch = limit;
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LaunchProgress.TimeoutSeconds) };
        bool timedOut = false;
        void OnTimeout(object? sender, object args)
        {
            if (currentLaunch != limit) return;
            timedOut = true;
            limit.Cancel();
        }
        watchdog.Tick += OnTimeout;
        void CancelWait(object sender, RoutedEventArgs args) => limit.Cancel();
        Unloaded += CancelWait;
        try
        {
            failedEntry = null;
            LaunchFailurePanel.Visibility = Visibility.Collapsed;
            LaunchTrack.Visibility = Visibility.Visible;
            LaunchLabel.Text = "// SOFTWARE LAUNCH";
            LaunchTitle.Text = "正在加载中";
            StopWaiting.Content = "停止等待  ·  Esc";
            LaunchName.Text = string.IsNullOrWhiteSpace(entry.Name) ? "硬件控制软件" : entry.Name;
            LaunchGlyph.Glyph = entry.HardwareTypes.FirstOrDefault() switch
            {
                "鼠标" => "\uE962", "键盘" => "\uE765", "耳机" => "\uE7F6", "音箱" => "\uE767",
                "麦克风" => "\uE720", "摄像头" => "\uE722", "游戏手柄" => "\uE7FC",
                "网卡" => "\uE701", "灯效" => "\uEA80", _ => "\uE7F4"
            };
            Desk.IsEnabled = false;
            LaunchOverlay.Visibility = Visibility.Visible;
            StopWaiting.Focus(FocusState.Programmatic);
            watchdog.Start();
            if (animate)
            {
                LaunchEnter.Begin();
                LaunchSweep.Begin();
            }
            // Give WinUI a chance to present the loading card before invoking Windows.
            await Task.Delay(32, limit.Token);
            var minimum = Task.Delay(450, limit.Token);
            await Task.WhenAll(SoftwareLauncher.OpenAsync(entry, progress, limit.Token), minimum);
            watchdog.Stop();
            if (animate)
            {
                LaunchExit.Begin();
                await Task.Delay(140, limit.Token);
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            if (timedOut) failure = progress.Timeout;
            SoftwareLauncher.Log(entry, timedOut ? "timeout" : "cancelled");
        }
        catch (Exception ex)
        {
            if (!limit.IsCancellationRequested) failure = LaunchFailure.FromException(ex);
            SoftwareLauncher.Log(entry, $"failed {ex.GetType().Name} 0x{ex.HResult:X8}");
        }
        finally
        {
            watchdog.Stop();
            watchdog.Tick -= OnTimeout;
            Unloaded -= CancelWait;
            currentLaunch = null;
            if (animate)
            {
                LaunchSweep.Stop();
                LaunchEnter.Stop();
                LaunchExit.Stop();
            }
            if (failure != null && IsLoaded) ShowLaunchFailure(entry, failure);
            else CloseLaunchPanel();
        }
    }
    private async void HardwareTypes_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not SoftwareEntry item) return;
        var options = new[] { "显卡", "主板", "鼠标", "键盘", "耳机", "音箱", "麦克风", "摄像头", "显示器", "灯效", "散热/风扇", "游戏手柄", "网卡", "采集卡", "综合控制中心", "其他" };
        var checks = options.Select(t => new CheckBox
        {
            Content = new TextBlock { Text = t, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = DialogBrush("#171A1B", "#F1F2EF") },
            Tag = t,
            IsChecked = item.HardwareTypes.Contains(t, StringComparer.OrdinalIgnoreCase),
            MinHeight = 52,
            Width = 544,
            Style = (Style)Resources["ScanCandidateCheckBoxStyle"]
        }).ToList();
        var cards = new StackPanel { Spacing = 7, Width = 544 };
        foreach (var check in checks) cards.Children.Add(check);
        var content = new StackPanel { Spacing = 12, Width = 544 };
        content.Children.Add(DialogEyebrow("// HARDWARE LABELS"));
        content.Children.Add(new TextBlock { Text = "选择这个软件实际管理的硬件类型，可多选。", FontSize = 13, Foreground = DialogBrush("#707778", "#A1A7A6") });
        var scroll = new ScrollViewer { Content = cards, Width = 560, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = DialogBrush("#00000000", "#00000000") };
        content.Children.Add(scroll);
        var dialog = CreateStyledDialog($"选择硬件 · {item.Name}", content, "保存选择", "取消", "清除选择", secondaryIsDestructive: true);
        dialog.Dialog.Width = 620;
        dialog.PrimaryButton!.IsEnabled = checks.Any(c => c.IsChecked == true);
        void UpdateHardwareSelection()
        {
            var selected = checks.Count(c => c.IsChecked == true);
            dialog.PrimaryButton.Content = $"保存选择 ({selected})";
            dialog.PrimaryButton.IsEnabled = selected > 0;
        }
        dialog.PrimaryButton.Content = $"保存选择 ({checks.Count(c => c.IsChecked == true)})";
        foreach (var check in checks)
        {
            check.Checked += (_, _) => UpdateHardwareSelection();
            check.Unchecked += (_, _) => UpdateHardwareSelection();
        }
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary) item.HardwareTypes = checks.Where(c => c.IsChecked == true).Select(c => (string)c.Tag!).ToList();
        else if (result == ContentDialogResult.Secondary) item.HardwareTypes.Clear();
        else return;
        item.HardwareTypeConfirmed = true; SaveEntries(); RefreshList();
    }
    private async void More_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not SoftwareEntry item) return;
        await EditEntryAsync(item);
    }

    private async Task EditEntryAsync(SoftwareEntry item)
    {
        var nameBox = MakeDialogTextBox("软件名称", item.Name);
        var publisherBox = MakeDialogTextBox("厂商", item.Publisher);
        var pathBox = MakeDialogTextBox("启动入口路径", item.Path);
        pathBox.TextWrapping = TextWrapping.Wrap;
        pathBox.AcceptsReturn = true;
        pathBox.MinHeight = 54;
        var identity = new Grid { ColumnSpacing = 12 };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        identity.Children.Add(nameBox);
        Grid.SetColumn(publisherBox, 1);
        identity.Children.Add(publisherBox);
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(DialogEyebrow("// ENTRY CONFIGURATION"));
        panel.Children.Add(identity);
        panel.Children.Add(pathBox);
        panel.Width = 480;
        var dialog = CreateStyledDialog("编辑软件入口", panel, "保存修改", "取消", "移除入口", secondaryIsDestructive: true);
        dialog.Dialog.Width = 600;
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            item.Name = nameBox.Text.Trim();
            item.Publisher = publisherBox.Text.Trim();
            var newPath = pathBox.Text.Trim().Trim('"');
            if (!string.Equals(item.Path, newPath, StringComparison.OrdinalIgnoreCase))
            {
                item.Path = newPath;
                item.TargetPath = newPath;
            }
            SaveEntries(); RefreshList();
        }
        else if (result == ContentDialogResult.Secondary) { entries.Remove(item); SaveEntries(); RefreshList(); }
    }
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshList();
    private void ThemeButton_Click(object sender, RoutedEventArgs e) { darkTheme = !darkTheme; Root.RequestedTheme = darkTheme ? ElementTheme.Dark : ElementTheme.Light; }

    private StyledDialog CreateStyledDialog(string title, object content, string? primaryText, string closeText, string? secondaryText = null, bool secondaryIsDestructive = false)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = darkTheme ? ElementTheme.Dark : ElementTheme.Light,
            Title = title,
            DefaultButton = ContentDialogButton.None,
            Background = DialogBrush("#FAFBF9", "#222526"),
            Foreground = DialogBrush("#171A1B", "#F1F2EF"),
            BorderBrush = DialogBrush("#D5D9D6", "#3A3F40"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3)
        };
        var result = new StyledDialog(dialog);
        var shell = new Grid { RowSpacing = 0 };
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (content is FrameworkElement body)
        {
            Grid.SetRow(body, 0);
            shell.Children.Add(body);
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        void AddAction(string text, ContentDialogResult actionResult, bool primary, bool destructive = false)
        {
            var button = new Button { Content = text, Style = CreateDialogButtonStyle(primary, destructive) };
            button.Click += (_, _) => { result.Result = actionResult; dialog.Hide(); };
            actions.Children.Add(button);
            if (actionResult == ContentDialogResult.Primary) result.PrimaryButton = button;
        }
        if (!string.IsNullOrWhiteSpace(primaryText)) AddAction(primaryText, ContentDialogResult.Primary, true);
        if (!string.IsNullOrWhiteSpace(secondaryText)) AddAction(secondaryText, ContentDialogResult.Secondary, false, secondaryIsDestructive);
        AddAction(closeText, ContentDialogResult.None, false);
        var footer = new Border
        {
            Margin = new Thickness(-24, 16, -24, -20),
            Padding = new Thickness(24, 14, 24, 14),
            BorderBrush = DialogBrush("#D5D9D6", "#3A3F40"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = DialogBrush("#F0F1EF", "#202425"),
            Child = actions
        };
        Grid.SetRow(footer, 1);
        shell.Children.Add(footer);
        dialog.Content = shell;
        return result;
    }

    private sealed class StyledDialog(ContentDialog dialog)
    {
        public ContentDialog Dialog { get; } = dialog;
        public Button? PrimaryButton { get; set; }
        public ContentDialogResult Result { get; set; }
        public async Task<ContentDialogResult> ShowAsync()
        {
            await Dialog.ShowAsync();
            return Result;
        }
    }

    private Style CreateDialogButtonStyle(bool primary, bool destructive = false)
    {
        var style = new Style(typeof(Button)) { BasedOn = (Style)Resources["DialogButtonTemplateStyle"] };
        style.Setters.Add(new Setter(Control.BackgroundProperty, DialogBrush(primary ? "#E5D800" : "#F0F1EF", primary ? "#F2E500" : "#2B2F30")));
        style.Setters.Add(new Setter(Control.ForegroundProperty, DialogBrush(primary ? "#383400" : destructive ? "#8B3D12" : "#171A1B", primary ? "#282500" : destructive ? "#FF9A58" : "#F1F2EF")));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, DialogBrush(primary ? "#C9BD00" : destructive ? "#D77A42" : "#D5D9D6", primary ? "#F2E500" : destructive ? "#A9582A" : "#3A3F40")));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(2)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(16, 0, 16, 0)));
        style.Setters.Add(new Setter(Control.WidthProperty, 160d));
        style.Setters.Add(new Setter(Control.MinWidthProperty, 160d));
        style.Setters.Add(new Setter(Control.HeightProperty, 42d));
        style.Setters.Add(new Setter(Control.MinHeightProperty, 42d));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 12d));
        return style;
    }

    private TextBlock DialogEyebrow(string text) => new()
    {
        Text = text,
        FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Saira, Microsoft YaHei UI"),
        FontSize = 10,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        CharacterSpacing = 140,
        Foreground = DialogBrush("#6E5600", "#F2E500")
    };

    private TextBox MakeDialogTextBox(string header, string value) => new()
    {
        Header = header,
        Text = value,
        FontSize = 13,
        Background = DialogBrush("#F0F1EF", "#2B2F30"),
        Foreground = DialogBrush("#171A1B", "#F1F2EF"),
        BorderBrush = DialogBrush("#D5D9D6", "#3A3F40"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(2),
        Padding = new Thickness(10, 7, 10, 7),
        Resources = new ResourceDictionary
        {
            ["SystemControlHighlightAccentBrush"] = DialogBrush("#E5D800", "#F2E500"),
            ["TextControlBorderBrushFocused"] = DialogBrush("#B8AC00", "#F2E500"),
            ["TextControlBorderBrushPointerOver"] = DialogBrush("#A89D00", "#C6BD00")
        }
    };

    private SolidColorBrush DialogBrush(string light, string dark)
    {
        var hex = (darkTheme ? dark : light).TrimStart('#');
        byte a = 255;
        var offset = 0;
        if (hex.Length == 8) { a = Convert.ToByte(hex[..2], 16); offset = 2; }
        var r = Convert.ToByte(hex.Substring(offset, 2), 16);
        var g = Convert.ToByte(hex.Substring(offset + 2, 2), 16);
        var b = Convert.ToByte(hex.Substring(offset + 4, 2), 16);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(a, r, g, b));
    }

    private static string EntryKindLabel(string path) => IsAppsFolderEntry(path) ? "Windows 应用" : path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? "快捷方式" : "程序文件";
    private static string DisplayEntryPath(string path) => IsAppsFolderEntry(path) ? "通过 Windows 应用列表启动" : path;

    private async Task ShowMessage(string text, string title)
    {
        var content = new StackPanel { Spacing = 12, Width = 440 };
        content.Children.Add(DialogEyebrow(title == "扫描完成" ? "// SCAN COMPLETE" : "// SYSTEM MESSAGE"));
        var message = new Grid { ColumnSpacing = 12, Padding = new Thickness(12), Background = DialogBrush("#F0F1EF", "#2B2F30") };
        message.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        message.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        message.Children.Add(new Border { Background = DialogBrush("#E5D800", "#F2E500") });
        var messageText = new TextBlock { Text = text, FontSize = 13, Foreground = DialogBrush("#171A1B", "#F1F2EF"), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(messageText, 1);
        message.Children.Add(messageText);
        content.Children.Add(message);
        var dialog = CreateStyledDialog(title, content, null, "知道了");
        dialog.Dialog.Width = 520;
        await dialog.ShowAsync();
    }
}

public sealed class SoftwareEntry
{
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Path { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public List<string> HardwareTypes { get; set; } = [];
    public bool HardwareTypeConfirmed { get; set; }
    public string TypeLabel => string.Join(" · ", HardwareTypes);
    public string HardwareTypeButtonLabel => HardwareTypes.Count == 0 ? "选择硬件" : string.Join("、", HardwareTypes);
}
