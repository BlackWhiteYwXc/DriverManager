using System.IO;
using Microsoft.Win32;

namespace HardwareHub;

internal static class GHub
{
    private const string MainFile = "lghub.exe";
    private static bool Equal(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static bool IsMain(string path) => Equal(Path.GetFileName(path), MainFile);
    internal static bool IsHelper(string path)
    {
        var file = Path.GetFileName(path);
        return file.StartsWith("lghub_", StringComparison.OrdinalIgnoreCase) &&
            file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsProduct(string name) =>
        string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant() is "logitechghub" or "lghub" or "ghub" or "罗技ghub";

    internal static bool IsEntry(SoftwareEntry entry) =>
        IsProduct(entry.Name) || IsMain(entry.Path) || IsMain(entry.TargetPath) ||
        IsHelper(entry.Path) || IsHelper(entry.TargetPath);

    // Use the installed user interface, not the DisplayIcon, agent or updater.
    internal static string? InstalledExecutable()
    {
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string folder = Environment.GetFolderPath(root);
            if (folder.Length == 0) continue;
            string path = Path.Combine(folder, "LGHUB", MainFile);
            if (File.Exists(path)) return path;
        }
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var prefix in new[] { @"SOFTWARE\", @"SOFTWARE\WOW6432Node\" })
        {
            try
            {
                var key = prefix + @"Microsoft\Windows\CurrentVersion\";
                using var registered = hive.OpenSubKey(key + @"App Paths\lghub.exe");
                if (registered?.GetValue("") is string raw && ExistingMain(raw.Trim('"')) is { } registeredPath)
                    return registeredPath;
                using var uninstall = hive.OpenSubKey(key + "Uninstall");
                if (uninstall == null) continue;
                foreach (var id in uninstall.GetSubKeyNames())
                {
                    using var app = uninstall.OpenSubKey(id);
                    if (app?.GetValue("DisplayName") is not string name || !IsProduct(name)) continue;
                    if (app.GetValue("InstallLocation") is string location &&
                        ExistingMain(Path.Combine(location.Trim('"'), MainFile)) is { } fromFolder) return fromFolder;
                    if (app.GetValue("DisplayIcon") is string icon &&
                        MainNear(icon.Split(',')[0].Trim('"')) is { } fromIcon) return fromIcon;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        return null;
    }

    private static string? ExistingMain(string path) =>
        Path.IsPathFullyQualified(path) && IsMain(path) && File.Exists(path) ? path : null;

    private static string? MainNear(string path)
    {
        if (ExistingMain(path) is { } main) return main;
        if (!IsHelper(path) || !Path.IsPathFullyQualified(path)) return null;
        var folder = Path.GetDirectoryName(path)!;
        return ExistingMain(Path.Combine(folder, MainFile));
    }

    internal static string Resolve(SoftwareEntry entry)
    {
        // Prefer the actual target of a saved shortcut, including custom install locations.
        var main = MainNear(entry.Path) ?? MainNear(entry.TargetPath) ?? InstalledExecutable();
        if (main != null) return main;
        if (IsHelper(entry.Path) || IsHelper(entry.TargetPath))
            throw new InvalidEntryException("入口指向 G HUB 后台组件，未找到主程序 lghub.exe。");
        return entry.Path;
    }
}
