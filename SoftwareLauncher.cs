using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HardwareHub;

internal static class SoftwareLauncher
{
    private const string AppsFolder = @"shell:AppsFolder\";
    private static readonly object LogLock = new();

    // Record launch stages only. No user paths, arguments or window captions.
    internal static void Log(SoftwareEntry entry, string stage)
    {
        if (!GHub.IsEntry(entry)) return;
        var line = $"{DateTimeOffset.Now:O} G HUB {stage}{Environment.NewLine}";
        _ = Task.Run(() =>
        {
            try
            {
                lock (LogLock)
                {
                    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub");
                    Directory.CreateDirectory(folder);
                    var file = new FileInfo(Path.Combine(folder, "launch.log"));
                    if (file.Exists && file.Length > 65536) File.WriteAllText(file.FullName, line);
                    else File.AppendAllText(file.FullName, line);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
    }

    // Shell activation can block, and a returned process may be only a broker.
    internal static Task OpenAsync(SoftwareEntry entry, LaunchProgress progress, CancellationToken token) =>
        Task.Run(() => OpenAndWatchAsync(entry, progress, token), token).WaitAsync(token);

    private static async Task OpenAndWatchAsync(SoftwareEntry entry, LaunchProgress progress, CancellationToken token)
    {
        var gHub = GHub.IsEntry(entry);
        Log(entry, "resolve " + (entry.Path.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) ? "AppsFolder" :
            GHub.IsHelper(entry.Path) ? "component" : GHub.IsMain(entry.Path) ? "main" : "other"));
        var path = gHub ? GHub.Resolve(entry) : entry.Path;
        token.ThrowIfCancellationRequested();
        var direct = GHub.IsMain(path);
        if (gHub && TryActivateGHub(token))
        {
            Log(entry, "activated existing window");
            return;
        }
        var appId = path.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)
            ? path[AppsFolder.Length..] : null;
        if (string.IsNullOrWhiteSpace(path) || (appId != null && string.IsNullOrWhiteSpace(appId)))
            throw new InvalidEntryException("启动入口为空。");
        if (appId == null && File.GetAttributes(path).HasFlag(FileAttributes.Directory))
            throw new InvalidEntryException("启动入口指向了文件夹，无法直接运行。");

        var executable = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? entry.TargetPath : path;
        var fileName = executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(executable) : "";
        var title = Normalize(entry.Name);
        var previous = new HashSet<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (IsShown(hwnd)) previous.Add(hwnd);
            return true;
        }, 0);

        token.ThrowIfCancellationRequested();
        var info = appId == null
            ? new ProcessStartInfo(path) { UseShellExecute = !direct, WorkingDirectory = Path.GetDirectoryName(path) ?? "" }
            : new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { path } };
        Log(entry, direct ? "launch lghub.exe" : "launch shell");
        progress.Starting();
        using var launched = Start(info, direct);
        progress.Waiting(gHub);
        int launchedPid = appId == null && launched != null ? launched.Id : 0;
        Log(entry, "waiting for window");

        bool Matches(nint hwnd)
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == Environment.ProcessId) return false;
            if (pid == launchedPid && !gHub) return true;
            var caption = new StringBuilder(512);
            GetWindowText(hwnd, caption, caption.Capacity);
            if (gHub)
            {
                if (caption.Length == 0) return false;
                if (IsGHubWindow(pid, caption.ToString())) return true;
                if (appId == null) return false;
            }
            else if (title.Length >= 3 && Normalize(caption.ToString()).Contains(title, StringComparison.Ordinal)) return true;

            using var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process.IsInvalid) return false;
            if (appId != null && HasAppId(process, appId)) return true;
            var image = new StringBuilder(1024);
            int length = image.Capacity;
            if (!QueryFullProcessImageName(process, 0, image, ref length)) return false;
            var name = Path.GetFileNameWithoutExtension(image.ToString());
            if (fileName.Length > 0 && name.Equals(fileName, StringComparison.OrdinalIgnoreCase)) return true;
            if (title.Length >= 3 && Normalize(name) == title) return true;
            if (appId == null || !name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return false;

            // UWP windows may be owned by the frame host, with the app in a child window.
            bool found = false;
            EnumChildWindows(hwnd, (child, _) =>
            {
                GetWindowThreadProcessId(child, out var childId);
                if (childId == pid) return true;
                using var owner = OpenProcess(0x1000, false, childId);
                found = !owner.IsInvalid && HasAppId(owner, appId);
                return !found;
            }, 0);
            return found;
        }

        bool observeExit = launchedPid != 0 && launched != null;
        nint candidate = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var foreground = GetForegroundWindow();
            nint visible = 0;
            EnumWindows((hwnd, _) =>
            {
                if ((hwnd == foreground || !previous.Contains(hwnd)) && IsShown(hwnd) && Matches(hwnd))
                    visible = hwnd;
                return visible == 0 && !token.IsCancellationRequested;
            }, 0);
            // Skip transient windows that disappear immediately after process creation.
            if (visible != 0 && visible == candidate)
            {
                Log(entry, "window detected");
                return;
            }
            candidate = visible;
            if (observeExit)
            {
                try
                {
                    if (launched!.HasExited)
                    {
                        progress.Exited(launched.ExitCode);
                        observeExit = false;
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    observeExit = false;
                }
            }
            await Task.Delay(160, token).ConfigureAwait(false);
        }
    }

    private static Process? Start(ProcessStartInfo info, bool direct)
    {
        try { return Process.Start(info); }
        catch (System.ComponentModel.Win32Exception ex) when (direct && ex.NativeErrorCode == 740)
        {
            // Defer to Windows when the executable requires elevation.
            info.UseShellExecute = true;
            return Process.Start(info);
        }
    }

    private static bool IsGHubWindow(int pid, string caption)
    {
        if (!GHub.IsProduct(caption)) return false;
        using var process = OpenProcess(0x1000, false, pid);
        if (process.IsInvalid) return true;
        var image = new StringBuilder(1024);
        int length = image.Capacity;
        return QueryFullProcessImageName(process, 0, image, ref length) && GHub.IsMain(image.ToString());
    }

    private static bool TryActivateGHub(CancellationToken token)
    {
        nint window = 0;
        EnumWindows((hwnd, _) =>
        {
            if (token.IsCancellationRequested) return false;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == Environment.ProcessId || !IsWindowVisible(hwnd)) return true;
            var caption = new StringBuilder(256);
            GetWindowText(hwnd, caption, caption.Capacity);
            if (!IsGHubWindow(pid, caption.ToString())) return true;
            window = hwnd;
            return false;
        }, 0);
        token.ThrowIfCancellationRequested();
        if (window == 0) return false;
        if (IsIconic(window)) ShowWindowAsync(window, 9); // SW_RESTORE
        return SetForegroundWindow(window) && IsShown(window);
    }

    private static bool HasAppId(SafeProcessHandle handle, string expected)
    {
        var id = new StringBuilder(256);
        int size = id.Capacity;
        return GetApplicationUserModelId(handle, ref size, id) == 0 &&
            expected.Equals(id.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string text) =>
        string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static bool IsShown(nint hwnd) => IsWindowVisible(hwnd) && !IsIconic(hwnd) &&
        (DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out var cloaked, sizeof(int)) != 0 || cloaked == 0);

    private delegate bool WindowCallback(nint hwnd, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int key, out int value, int size);
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref int size, StringBuilder id);
}
