using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HardwareHub;

internal sealed record UpdatePreferences(bool Automatic = true, string? Skipped = null,
    string? Deferred = null, DateTimeOffset? RemindAt = null)
{
    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HardwareHub");
    private static readonly string FilePath = Path.Combine(Folder, "updates.json");

    internal static UpdatePreferences Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.WriteLine(e);
            return new(false);
        }
        return new();
    }

    internal bool Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = FilePath + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(e);
            return false;
        }
    }

    internal bool ShouldNotify(Version version) => Automatic && version.ToString() != Skipped &&
        !(version.ToString() == Deferred && RemindAt > DateTimeOffset.UtcNow);
}

internal sealed record ReleaseInfo(Version Version, string Notes, long AssetId, long Size, string Sha256);

internal static class ReleaseUpdates
{
    internal static readonly Version Current = Version.Parse(typeof(App).Assembly.GetName().Version!.ToString(3));
    internal static readonly string Repository = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepository")?.Value ?? "";
    internal static bool Configured => Regex.IsMatch(Repository,
        @"\A[a-zA-Z0-9][a-zA-Z0-9-]*/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\z");
    private const string InstallerName = "驱动管理器-Setup.exe";
    private const long MaxBytes = 512L * 1024 * 1024;
    private static readonly string Cache = Path.Combine(UpdatePreferences.Folder, "Updates");
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 2 * 1024 * 1024
    };

    private static HttpRequestMessage Request(Uri uri, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd($"HardwareHub/{Current}");
        request.Headers.Accept.ParseAdd(accept);
        return request;
    }

    internal static async Task<ReleaseInfo?> CheckAsync(CancellationToken token)
    {
        if (!Configured) throw new InvalidOperationException("此版本尚未配置更新源。");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = Request(new Uri($"https://api.github.com/repos/{Repository}/releases/latest"),
            "application/vnd.github+json");
        using var response = await Client.SendAsync(request, limit.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("未找到公开的正式版本，请稍后再试。");
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new InvalidDataException("GitHub 暂时限制了请求，请稍后再试。");
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
    }

    internal static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("此版本不属于正式发布通道。");
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"\A[vV]?[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !Version.TryParse(tag.TrimStart('v','V'), out var version))
            throw new InvalidDataException("版本标签无效，无法比较版本。");
        if (version <= Current) return null;

        var assets = root.GetProperty("assets").EnumerateArray().Where(asset =>
            asset.GetProperty("name").GetString() is InstallerName or "DriverManager-Setup.exe" &&
            asset.GetProperty("state").GetString() == "uploaded").ToList();
        if (assets.Count != 1) throw new InvalidDataException("没有找到唯一的 Windows x64 安装包。");
        var file = assets[0];
        var digest = file.TryGetProperty("digest", out var hash) ? hash.GetString() ?? "" : "";
        long size = file.GetProperty("size").GetInt64(), id = file.GetProperty("id").GetInt64();
        if (id <= 0 || size is <= 0 or > MaxBytes || !Regex.IsMatch(digest, @"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("安装包大小或校验信息无效，已停止更新。");
        string notes = root.TryGetProperty("body", out var body) ? body.GetString()?.Trim() ?? "" : "";
        if (notes.Length > 16000) notes = notes[..16000] + "…";
        return new(version, notes, id, size, digest[7..]);
    }

    // Build the asset URL from our pinned repository. Never run a URL in the release notes.
    private static async Task<HttpResponseMessage> OpenAssetAsync(long id, CancellationToken token)
    {
        var uri = new Uri($"https://api.github.com/repos/{Repository}/releases/assets/{id}");
        for (int hop = 0; hop < 5; hop++)
        {
            using var request = Request(uri, "application/octet-stream");
            var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
                    response.Headers.Location is not Uri redirect)
                    throw new HttpRequestException("无法下载安装包。");
                uri = new Uri(uri, redirect);
                if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                    !(uri.Host is "github.com" or "api.github.com" or "release-assets.githubusercontent.com"
                        or "objects.githubusercontent.com" or "github-releases.githubusercontent.com"))
                    throw new InvalidDataException("安装包下载地址不在允许范围内。");
            }
        }
        throw new InvalidDataException("下载地址重定向次数过多。");
    }

    internal static async Task VerifyAndSaveAsync(Stream source, Stream output, ReleaseInfo release,
        IProgress<long> progress, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072];
        long total = 0;
        var timer = Stopwatch.StartNew();
        int count;
        while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > release.Size) throw new InvalidDataException("下载大小与发布记录不符。");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            if (timer.ElapsedMilliseconds >= 90 || total == release.Size)
            {
                progress.Report(total);
                timer.Restart();
            }
        }
        if (total != release.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装包不完整或 SHA-256 校验失败，已取消安装。");
    }

    internal static async Task DownloadAsync(ReleaseInfo release, string path, IProgress<long> progress, CancellationToken token)
    {
        if (!Configured) throw new InvalidOperationException("此版本尚未配置更新源。");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(20));
        using var response = await OpenAssetAsync(release.AssetId, limit.Token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long size && size != release.Size)
            throw new InvalidDataException("下载大小与发布记录不符。");
        using var input = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        await VerifyAndSaveAsync(input, output, release, progress, limit.Token).ConfigureAwait(false);
    }

    internal static string NewDownload()
    {
        Directory.CreateDirectory(Cache);
        return Path.Combine(Cache, $"setup-{Guid.NewGuid():N}.exe");
    }

    internal static void Cleanup()
    {
        try
        {
            if (!Directory.Exists(Cache)) return;
            foreach (var path in Directory.EnumerateFiles(Cache, "setup-*.exe"))
                if (Regex.IsMatch(Path.GetFileName(path), @"^setup-[a-f0-9]{32}\.exe$") &&
                    File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1)) Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e); }
    }

    internal static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e); }
    }

    internal static async Task HandOffAsync(string path, ReleaseInfo release)
    {
        // Recheck the on-disk file while holding a read-only lock until setup takes over.
        using var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var digest = await SHA256.HashDataAsync(locked).ConfigureAwait(false);
        var info = FileVersionInfo.GetVersionInfo(path);
        if (locked.Length != release.Size || release.Version <= Current ||
            !Convert.ToHexString(digest).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase) ||
            info.OriginalFilename != InstallerName || info.ProductName != "驱动管理器" ||
            new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != release.Version)
            throw new InvalidDataException("安装包身份或版本与发布记录不符，已停止更新。");

        string ticket = Guid.NewGuid().ToString("N");
        using var accepted = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\HardwareHub.Update." + ticket);
        var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Cache };
        start.ArgumentList.Add("--update");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add(ticket);
        using var setup = Process.Start(start) ?? throw new InvalidOperationException("无法启动安装器。");
        var timer = Stopwatch.StartNew();
        while (!accepted.WaitOne(0))
        {
            if (setup.HasExited || timer.Elapsed.TotalSeconds > 25)
                throw new InvalidDataException("安装器未能接管更新。请确认安装目录可写，或手动安装新版。");
            await Task.Delay(100).ConfigureAwait(false);
        }
    }
}
