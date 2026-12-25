using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ModernRemote.Updates;

internal sealed record ReleasePackage(Version Version, string Name, Uri Url, long Size, string Sha256);
internal sealed record DownloadedUpdate(string Path, ReleasePackage Package)
{
    internal void StartInstaller(int previousProcess)
    {
        using (var installer = File.OpenRead(Path))
        {
            if (installer.Length != Package.Size ||
                !Convert.ToHexString(SHA256.HashData(installer)).Equals(Package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下载的安装包校验失败，请重新下载。");
        }
        var start = new ProcessStartInfo(Path) { UseShellExecute = false };
        start.ArgumentList.Add("/SP-");
        start.ArgumentList.Add("/SILENT");
        start.ArgumentList.Add("/NORESTART");
        start.ArgumentList.Add($"/WAITPID={previousProcess}");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动更新安装程序。");
    }
}

internal sealed class ReleaseUpdater(HttpClient client)
{
    internal const string Repository = "dameng324/ModernRemote";
    private const int MaxAssetSize = 200 * 1024 * 1024;
    private static readonly Assembly Assembly = typeof(ReleaseUpdater).Assembly;
    internal static Version CurrentVersion { get; } = Version.Parse(Assembly.GetName().Version!.ToString(3));
    internal static string DisplayVersion { get; } = (Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? CurrentVersion.ToString()).Split('+', 2)[0];
    internal static bool IsInstalled => File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "ModernRemote.install.ini"));
    internal static ReleaseUpdater Instance { get; } = new(CreateClient());

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 1024 * 1024,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"ModernRemote/{CurrentVersion}");
        return http;
    }

    internal async Task<(bool HasRelease, ReleasePackage? Update)> CheckAsync(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", timeout.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return (false, null);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false));
        return (true, ReadRelease(json.RootElement, CurrentVersion, DisplayVersion.Contains('-')));
    }

    internal static ReleasePackage? ReadRelease(JsonElement release, Version current, bool currentIsPreview)
    {
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (tag.Length < 2 || tag[0] != 'v' || !Version.TryParse(tag[1..], out var version) || version.Build < 0
            || version.Revision >= 0 || tag != $"v{version}")
            throw new InvalidDataException("GitHub 返回了无法识别的正式版本标签。");
        if (version < current || (version == current && !currentIsPreview))
            return null;

        var name = $"ModernRemote-{version}-win-x64-setup.exe";
        var url = new Uri($"https://github.com/{Repository}/releases/download/{tag}/{name}");
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name || asset.GetProperty("browser_download_url").GetString() != url.AbsoluteUri)
                continue;
            var bytes = asset.GetProperty("size").GetInt64();
            var digest = asset.GetProperty("digest").GetString() ?? "";
            if (bytes is <= 0 or > MaxAssetSize || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 71
                || !digest[7..].All(Uri.IsHexDigit))
                throw new InvalidDataException("此版本缺少有效的安装包大小或 SHA-256。");
            return new(version, name, url, bytes, digest[7..]);
        }
        throw new InvalidDataException("此版本没有可用的 Windows x64 安装包。");
    }

    internal async Task<DownloadedUpdate> DownloadAsync(ReleasePackage package, string directory, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var token = timeout.Token;
        using var response = await OpenDownloadAsync(package.Url, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is { } length && length != package.Size)
            throw new InvalidDataException("安装包大小与发布记录不符。");
        await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var stage = Directory.CreateDirectory(Path.Combine(directory, Guid.NewGuid().ToString("N")));
        var path = Path.Combine(stage.FullName, package.Name);
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, useAsync: true);
            var buffer = new byte[64 * 1024];
            int count;
            while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                if (file.Length + count > package.Size)
                    throw new InvalidDataException("安装包大小与发布记录不符。");
                await file.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            }
            if (file.Length != package.Size)
                throw new InvalidDataException("安装包下载不完整。");
            file.Position = 0;
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));
            if (!hash.Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下载的安装包 SHA-256 校验失败。");
            return new(path, package);
        }
        catch
        {
            File.Delete(path);
            stage.Delete();
            throw;
        }
    }

    private async Task<HttpResponseMessage> OpenDownloadAsync(Uri url, CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
                url.IdnHost is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new InvalidDataException("GitHub 返回了不受支持的下载地址。");
            var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } location)
                    response.EnsureSuccessStatusCode();
                else
                    url = new Uri(url, location);
            }
        }
        throw new InvalidDataException("GitHub 下载重定向次数过多。");
    }
}
