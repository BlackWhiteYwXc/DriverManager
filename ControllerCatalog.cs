using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HardwareHub;

internal static class ControllerCatalog
{
    internal sealed class Product
    {
        public string Name { get; set; } = "";
        public string Brand { get; set; } = "";
        public string[] Aliases { get; set; } = [];
        public string[] GuardedAliases { get; set; } = [];
        public string[] Publishers { get; set; } = [];
        public string[] Models { get; set; } = [];
        public bool Guard { get; set; }
        public bool WebOnly { get; set; }
        public string[] Hints { get; set; } = [];
    }

    private static readonly Dictionary<string, List<Product>> Index = new();
    private static readonly List<Product> ModelRules = [];
    private static readonly HashSet<string> Folders = new();
    private static readonly Regex Version = new(@"(?:[\s_.-]+v?\d+(?:\.\d+)*|\s*\((?:x64|x86|arm64|64-bit|32-bit)\))+$", RegexOptions.IgnoreCase);
    private static string Key(string value) => string.Concat(value.ToLowerInvariant().Replace("+","plus").Where(char.IsLetterOrDigit));

    static ControllerCatalog()
    {
        foreach (string file in new[] { "winget.json", "domestic.json" })
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Database", file);
                var products = JsonSerializer.Deserialize<Product[]>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                foreach (var item in products ?? [])
                {
                    if (item.WebOnly || string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Brand)) continue;
                    item.Hints = item.Publishers.Concat(item.Brand.Split(' ')).Append(item.Brand)
                        .Select(Key).Where(x => x.Length >= 2).Distinct().ToArray();
                    foreach (var hint in item.Hints)
                        if (hint is not ("microsoft" or "intel" or "xyz" or "github" or "rk" or "project")) Folders.Add(hint);
                    foreach (var alias in item.Aliases.Concat(item.GuardedAliases).Prepend(item.Name))
                    {
                        var key = Key(alias);
                        if (key.Length < 3) continue;
                        if (!Index.TryGetValue(key, out var matches)) Index[key] = matches = [];
                        if (!matches.Contains(item)) matches.Add(item);
                    }
                    if (item.Models.Length > 0) ModelRules.Add(item);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                System.Diagnostics.Debug.WriteLine($"Catalog {file}: {e.Message}");
            }
        }
    }

    internal static bool IsVendorFolder(string folder) => Folders.Contains(Key(folder));

    internal static Product? Match(string? value, string? evidence = null, bool discovery = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string key = Key(value);
        var context = Key(evidence ?? "");
        bool Supported(Product p) => p.Hints.Any(h => context.Contains(h, StringComparison.Ordinal));
        if (Index.TryGetValue(key, out var candidates) ||
            Index.TryGetValue(Key(Version.Replace(value, "")), out candidates))
        {
            if (discovery) return candidates[0];
            var confirmed = candidates.FirstOrDefault(Supported);
            if (confirmed != null) return confirmed;
            if (candidates.Any(p => p.GuardedAliases.Any(a => Key(a) == Key(Version.Replace(value, ""))))) return null;
            if (candidates.Count == 1 && !candidates[0].Guard) return candidates[0];
            // Different tools share the normalized name FanControl.
            if (candidates.Count > 1)
                return candidates.FirstOrDefault(p => p.Name.Equals(value, StringComparison.OrdinalIgnoreCase));
        }
        // Model-based drivers must contain both a known brand and a hardware term.
        foreach (var p in ModelRules)
        {
            if (!p.Hints.Any(h => key.StartsWith(h, StringComparison.Ordinal))) continue;
            if (p.Models.Any(m => key.Contains(Key(m), StringComparison.Ordinal))) return p;
        }
        return null;
    }
}
