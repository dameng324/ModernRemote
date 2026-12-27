using AwAUI.Icons.Lucide;
using AwAUI.Svg;
using AwAUI.UI;

namespace ModernRemote.Workspace;

internal static class ConnectionIcons
{
    private const string Desktop = "<rect x='3' y='4' width='18' height='13' rx='2'/><path d='M8 21h8m-4-4v4'/>";
    private const string Terminal = "<rect x='3' y='4' width='18' height='16' rx='2'/><path d='m7 8 3 3-3 3m6 0h4'/>";
    private const string Server = "<rect x='3' y='3' width='18' height='7' rx='2'/><rect x='3' y='14' width='18' height='7' rx='2'/><path d='M7 6.5h.01m0 11h.01m4-11h6m-6 11h6'/>";
    private const string Network = "<rect x='9' y='3' width='6' height='6' rx='1'/><rect x='3' y='15' width='6' height='6' rx='1'/><rect x='15' y='15' width='6' height='6' rx='1'/><path d='M12 9v3m-6 3v-3h12v3'/>";
    private static readonly SvgDocument DefaultLight = Draw(Desktop, "#07695f");
    private static readonly SvgDocument DefaultDark = Draw(Desktop, "#71ded1");
    private static readonly SvgDocument TerminalLight = Draw(Terminal, "#07695f");
    private static readonly SvgDocument TerminalDark = Draw(Terminal, "#71ded1");
    private static readonly SvgDocument DesktopIcon = Draw(Desktop);
    private static readonly SvgDocument TerminalIcon = Draw(Terminal);
    internal static readonly (string Id, string Label, SvgDocument Icon)[] Presets =
    [
        ("desktop", "桌面", DesktopIcon),
        ("terminal", "终端", TerminalIcon),
        ("server", "服务器", Draw(Server)),
        ("network", "网络", Draw(Network)),
        ("laptop", "笔记本", LoadLucide("laptop")),
        ("cloud", "云主机", LoadLucide("cloud")),
        ("database", "数据库", LoadLucide("database")),
        ("storage", "存储", LoadLucide("hard-drive")),
        ("cpu", "处理器", LoadLucide("cpu")),
        ("router", "路由器", LoadLucide("router")),
        ("wifi", "无线", LoadLucide("wifi")),
        ("globe", "互联网", LoadLucide("globe")),
        ("shield", "安全", LoadLucide("shield")),
        ("key", "密钥", LoadLucide("key-round")),
        ("container", "容器", LoadLucide("container")),
        ("cluster", "集群", LoadLucide("boxes")),
        ("code", "开发", LoadLucide("code")),
        ("git", "版本库", LoadLucide("git-branch")),
        ("activity", "监控", LoadLucide("activity")),
        ("tool", "运维", LoadLucide("wrench")),
    ];

    internal static bool IsPreset(string? value) => Presets.Any(preset => preset.Id == value);

    internal static bool TryWebAddress(string value, out Uri? uri) =>
        Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;

    internal static bool IsCustomLocation(string value) => TryWebAddress(value, out _)
        || (value.Length >= 4 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/'
            && !value.AsSpan(2).Contains(':') && string.Equals(Path.GetPathRoot(value)?.TrimEnd('\\', '/'), value[..2], StringComparison.OrdinalIgnoreCase));

    internal static SvgDocument Preset(string? id, bool folder, bool terminal) => folder ? LucideIcons.Folder
        : Array.Find(Presets, preset => preset.Id == id).Icon ?? (terminal ? TerminalIcon : DesktopIcon);

    internal static ImageSource External(string source, bool terminal, bool dark) => new CustomIconSource(source,
        terminal ? dark ? TerminalDark : TerminalLight : dark ? DefaultDark : DefaultLight);

    private static SvgDocument LoadLucide(string name)
    {
        var resource = $"ConnectionIcons.{name}.svg";
        using var stream = typeof(ConnectionIcons).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded connection icon: {resource}");
        using var reader = new StreamReader(stream);
        return SvgDocument.Parse(reader.ReadToEnd());
    }

    private static SvgDocument Draw(string paths, string stroke = "currentColor") => SvgDocument.Parse(
        $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' width='24' height='24' fill='none' stroke='{stroke}' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'>{paths}</svg>");

    private sealed class CustomIconSource(string source, SvgDocument fallback) : ImageSource
    {
        private const int MaxBytes = 1024 * 1024;
        private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaxBytes,
        };

        public override object Key => (source, fallback);
        public override bool PreferAsync => true;

        protected override ImageContent Load(ImageLoadContext context)
        {
            try
            {
                if (!IsCustomLocation(source))
                    return ImageContent.FromSvg(fallback);
                byte[] bytes;
                if (TryWebAddress(source, out var uri))
                    bytes = Client.GetByteArrayAsync(uri!).GetAwaiter().GetResult();
                else
                {
                    using var file = File.OpenRead(source);
                    bytes = ImageLoadContext.ReadAll(file, MaxBytes);
                }
                return ImageContent.Decode(bytes, context);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
                or HttpRequestException or OperationCanceledException or FormatException or System.Xml.XmlException)
            {
                return ImageContent.FromSvg(fallback);
            }
        }
    }
}
