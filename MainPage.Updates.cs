using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HardwareHub;

public sealed partial class MainPage
{
    private enum UpdatePhase { Offline, Checking, Current, Available, Downloading, Installing, Failed }
    private UpdatePreferences preferences = UpdatePreferences.Load();
    private UpdatePhase phase;
    private ReleaseInfo? offered;
    private CancellationTokenSource? operation;
    private bool manualCheck;
    private bool updateVisible => UpdateOverlay.Visibility == Visibility.Visible;

    private async Task StartupCheckAsync()
    {
        await Task.Delay(1800);
        _ = Task.Run(ReleaseUpdates.Cleanup);
        if (IsLoaded && !manualCheck && preferences.Automatic && ReleaseUpdates.Configured)
            await CheckUpdatesAsync(false);
    }

    private void ShowUpdatePanel()
    {
        if (updateVisible) return;
        UpdateWarning.Visibility = Visibility.Collapsed;
        Desk.IsEnabled = false;
        UpdateOverlay.Visibility = Visibility.Visible;
        if (new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) UpdateEnter.Begin();
        UpdateClose.Focus(FocusState.Programmatic);
    }

    private void HideUpdatePanel()
    {
        UpdateOverlay.Visibility = Visibility.Collapsed;
        Desk.IsEnabled = true;
        UpdatesButton.Focus(FocusState.Programmatic);
    }

    private void SetUpdatePhase(UpdatePhase state, string title, string status, string detail)
    {
        phase = state;
        bool busy = state is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Installing;
        bool offer = state == UpdatePhase.Available;
        bool single = state is UpdatePhase.Offline or UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Installing;
        UpdateTitle.Text = title;
        UpdateVersion.Text = $"当前  v{ReleaseUpdates.Current}";
        UpdateStatus.Text = status;
        UpdateDetail.Text = detail;
        NotesPanel.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgress.IsIndeterminate = state is UpdatePhase.Checking or UpdatePhase.Installing;
        UpdateProgress.Value = 0;
        AutoCheckButton.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        UpdateSkip.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
        SkipColumn.Width = offer ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        UpdateAction.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
        UpdateAction.Content = offer ? "立即更新" : "重新检查";
        UpdateClose.Content = state switch
        {
            UpdatePhase.Available => "稍后提醒",
            UpdatePhase.Checking => "取消检查",
            UpdatePhase.Downloading => "取消下载",
            UpdatePhase.Installing => "正在准备安装…",
            _ => "关闭"
        };
        UpdateClose.IsEnabled = state != UpdatePhase.Installing;
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(UpdateClose, single ? 0 : 2);
        Microsoft.UI.Xaml.Controls.Grid.SetColumnSpan(UpdateClose, single ? 3 : 1);
        UpdateClose.Background = DialogBrush(single ? "#E5D800" : "#FAFBF9", single ? "#F2E500" : "#222526");
        UpdateClose.Foreground = DialogBrush(single ? "#282500" : "#171A1B", single ? "#282500" : "#F1F2EF");
        UpdateClose.BorderThickness = new Thickness(single ? 0 : 1);
        RefreshAutoCheck();
    }

    private void RefreshAutoCheck()
    {
        bool enabled = preferences.Automatic;
        AutoState.Text = enabled ? "已开启" : "已关闭";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AutoCheckButton, "启动时自动检查更新，" + AutoState.Text);
        AutoTrack.Background = enabled ? DialogBrush("#E5D800", "#F2E500") : DialogBrush("#CDD1CF", "#484E4D");
        AutoKnob.Background = enabled ? DialogBrush("#191B1C", "#191B1C") : DialogBrush("#555C59", "#F1F2EF");
        AutoKnob.HorizontalAlignment = enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    }

    private bool SavePreferences(UpdatePreferences next)
    {
        if (!next.Save())
        {
            UpdateWarning.Text = "未能保存设置，请检查本地文件夹权限。";
            UpdateWarning.Visibility = Visibility.Visible;
            return false;
        }
        UpdateWarning.Visibility = Visibility.Collapsed;
        preferences = next;
        RefreshAutoCheck();
        return true;
    }

    private void AutoCheck_Click(object sender, RoutedEventArgs e) =>
        SavePreferences(preferences with { Automatic = !preferences.Automatic });

    private async void UpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (updateVisible) return;
        manualCheck = true;
        if (!ReleaseUpdates.Configured)
        {
            SetUpdatePhase(UpdatePhase.Offline, "软件更新", "暂未接入更新源",
                "此版本不会联网检查更新。下方设置将在安装已接入 GitHub Releases 的版本后生效。");
            ShowUpdatePanel();
            return;
        }
        await CheckUpdatesAsync(true);
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        operation?.Cancel();
        using var cancel = new CancellationTokenSource();
        operation = cancel;
        if (manual)
        {
            SetUpdatePhase(UpdatePhase.Checking, "软件更新", "正在检查更新", "正在获取最新正式版信息…");
            ShowUpdatePanel();
        }
        try
        {
            var release = await ReleaseUpdates.CheckAsync(cancel.Token);
            if (!IsLoaded || cancel.IsCancellationRequested) return;
            if (release == null)
            {
                UpdateDot.Visibility = Visibility.Collapsed;
                if (manual) SetUpdatePhase(UpdatePhase.Current, "软件更新", "已是最新版本", "当前没有可用的正式版更新。");
                return;
            }

            if (!manual)
            {
                if (!preferences.ShouldNotify(release.Version)) return;
                UpdateDot.Visibility = Visibility.Visible;
                // Never interrupt scans, edits or a hardware launch.
                while (IsLoaded && (!Desk.IsEnabled || VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count != 0))
                    await Task.Delay(500, cancel.Token);
                if (!IsLoaded || cancel.IsCancellationRequested || manualCheck) return;
            }
            offered = release;
            UpdateNotes.Text = string.IsNullOrWhiteSpace(release.Notes) ? "此版本未提供更新说明。" : release.Notes;
            SetUpdatePhase(UpdatePhase.Available, "发现新版本", $"v{ReleaseUpdates.Current}   →   v{release.Version}    ·    {release.Size / 1048576d:F1} MB",
                "安装完成后会自动重启驱动管理器。你的软件列表、标签和快捷方式都会保留。");
            ShowUpdatePanel();
        }
        catch (Exception ex)
        {
            if (manual && IsLoaded && !cancel.IsCancellationRequested)
                UpdateFailed(ex, "检查更新失败");
        }
        finally { if (operation == cancel) operation = null; }
    }

    private void UpdateFailed(Exception ex, string status)
    {
        string message = ex switch
        {
            InvalidDataException => ex.Message,
            OperationCanceledException => "请求超时，请稍后重试。",
            HttpRequestException => "无法连接 GitHub，请检查网络后重试。",
            UnauthorizedAccessException or IOException => "无法读写更新文件，请检查磁盘空间和文件夹权限。",
            _ => "发布信息无效或安装器无法启动，请稍后再试。"
        };
        SetUpdatePhase(UpdatePhase.Failed, "软件更新", status, message);
    }

    private async void UpdateAction_Click(object sender, RoutedEventArgs e)
    {
        if (phase is UpdatePhase.Current or UpdatePhase.Failed) { await CheckUpdatesAsync(true); return; }
        if (phase != UpdatePhase.Available || offered == null || operation != null) return;
        var release = offered;
        using var cancel = new CancellationTokenSource();
        operation = cancel;
        string? path = null;
        bool transferred = false;
        void Abort(object sender, RoutedEventArgs args) => cancel.Cancel();
        Unloaded += Abort;
        try
        {
            SetUpdatePhase(UpdatePhase.Downloading, "正在下载更新", $"驱动管理器  v{release.Version}", "正在连接下载服务…");
            var progress = new Progress<long>(bytes =>
            {
                if (operation != cancel || phase != UpdatePhase.Downloading) return;
                double percent = bytes * 100d / release.Size;
                UpdateProgress.Value = percent;
                UpdateDetail.Text = $"{bytes / 1048576d:F1} / {release.Size / 1048576d:F1} MB     ·     {percent:F0}%";
            });
            path = ReleaseUpdates.NewDownload();
            await ReleaseUpdates.DownloadAsync(release, path, progress, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            SetUpdatePhase(UpdatePhase.Installing, "准备更新", "正在校验安装包", "校验通过后将自动退出，安装完成后重新启动。");
            await Task.Run(() => ReleaseUpdates.HandOffAsync(path, release));
            transferred = true;
            App.Window.Close();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            if (IsLoaded) HideUpdatePanel();
        }
        catch (Exception ex)
        {
            if (IsLoaded) UpdateFailed(ex, "更新未完成");
        }
        finally
        {
            Unloaded -= Abort;
            if (!transferred && path != null) ReleaseUpdates.Delete(path);
            operation = null;
        }
    }

    private void UpdateSkip_Click(object sender, RoutedEventArgs e)
    {
        if (offered != null && SavePreferences(preferences with { Skipped = offered.Version.ToString(), Deferred = null, RemindAt = null }))
        {
            UpdateDot.Visibility = Visibility.Collapsed;
            HideUpdatePanel();
        }
    }

    private void UpdateEscape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!updateVisible) return;
        args.Handled = true;
        CloseUpdate();
    }

    private void UpdateClose_Click(object sender, RoutedEventArgs e) => CloseUpdate();

    private void CloseUpdate()
    {
        if (phase == UpdatePhase.Installing) return;
        if (phase == UpdatePhase.Downloading) { operation?.Cancel(); return; }
        if (phase == UpdatePhase.Available && offered != null &&
            !SavePreferences(preferences with { Skipped = null, Deferred = offered.Version.ToString(), RemindAt = DateTimeOffset.UtcNow.AddDays(1) })) return;
        operation?.Cancel();
        UpdateDot.Visibility = Visibility.Collapsed;
        HideUpdatePanel();
    }
}
