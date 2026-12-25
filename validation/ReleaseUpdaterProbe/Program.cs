using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ModernRemote.Updates;

const string tag = "v1.2.3";
const string name = "ModernRemote-1.2.3-win-x64-setup.exe";
const string url = $"https://github.com/{ReleaseUpdater.Repository}/releases/download/{tag}/{name}";
var bytes = "Synthetic installer data"u8.ToArray();
var hash = Convert.ToHexString(SHA256.HashData(bytes));
var responseJson = JsonSerializer.Serialize(new
{
    tag_name = tag,
    assets = new[] { new { name, browser_download_url = url, size = bytes.Length, digest = $"sha256:{hash}" } },
});

using var json = JsonDocument.Parse(responseJson);
var sameVersion = new Version(1, 2, 3);
var package = ReleaseUpdater.ReadRelease(json.RootElement, sameVersion, currentIsPreview: true)!;
Require(package is { Name: name } && package.Sha256 == hash, "a stable release supersedes its prerelease");
Require(ReleaseUpdater.ReadRelease(json.RootElement, sameVersion, currentIsPreview: false) is null, "the installed stable version is current");
Require(ReleaseUpdater.ReadRelease(json.RootElement, new(1, 2, 4), currentIsPreview: true) is null, "checks never offer a downgrade");

using var published = new HttpClient(new FixtureHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseJson) }));
Require((await new ReleaseUpdater(published).CheckAsync(CancellationToken.None)).HasRelease, "anonymous release metadata is read");
using var empty = new HttpClient(new FixtureHandler(new HttpResponseMessage(HttpStatusCode.NotFound)));
Require(await new ReleaseUpdater(empty).CheckAsync(CancellationToken.None) == (false, null), "an empty public release feed is reported");

var directory = Directory.CreateTempSubdirectory("modernremote-updater-");
try
{
    using var source = new HttpClient(new FixtureHandler(
        Redirect("https://release-assets.githubusercontent.com/test"),
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }));
    var verified = await new ReleaseUpdater(source).DownloadAsync(package, directory.FullName, CancellationToken.None);
    Require(File.ReadAllBytes(verified.Path).SequenceEqual(bytes), "a GitHub CDN download must match its size and SHA-256");

    using var tampered = new HttpClient(new FixtureHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[bytes.Length]) }));
    await Reject(() => new ReleaseUpdater(tampered).DownloadAsync(package, directory.FullName, CancellationToken.None));
    using var truncated = new HttpClient(new FixtureHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes[..^1]) }));
    await Reject(() => new ReleaseUpdater(truncated).DownloadAsync(package, directory.FullName, CancellationToken.None));
    using var external = new HttpClient(new FixtureHandler(Redirect("http://example.invalid/installer.exe")));
    await Reject(() => new ReleaseUpdater(external).DownloadAsync(package, directory.FullName, CancellationToken.None));
    Require(directory.GetDirectories().Single().GetFiles().Single().FullName == verified.Path, "failed downloads leave no installer behind");
    Console.WriteLine("PASS update discovery, stable version comparison, and installer integrity checks");
}
finally { directory.Delete(recursive: true); }

static HttpResponseMessage Redirect(string location)
{
    var response = new HttpResponseMessage(HttpStatusCode.Redirect);
    response.Headers.Location = new(location);
    return response;
}

static void Require(bool condition, string caseName)
{
    if (!condition) throw new InvalidOperationException(caseName);
}

static async Task Reject(Func<Task<DownloadedUpdate>> operation)
{
    try { await operation(); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException("The invalid download was accepted.");
}

internal sealed class FixtureHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
{
    private readonly Queue<HttpResponseMessage> _responses = new(responses);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is not null)
            throw new InvalidOperationException("Update checks use anonymous GitHub endpoints.");
        return Task.FromResult(_responses.Dequeue());
    }
}
