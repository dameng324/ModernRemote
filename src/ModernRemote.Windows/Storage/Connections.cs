using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace ModernRemote.Storage;

[JsonConverter(typeof(JsonStringEnumConverter<RdpGatewayMode>))]
internal enum RdpGatewayMode { Never, Always, Detect }

[JsonConverter(typeof(JsonStringEnumConverter<RdpGatewayAuthentication>))]
internal enum RdpGatewayAuthentication { Prompt, SameAsHost, Separate, SmartCard }

[JsonConverter(typeof(JsonStringEnumConverter<RdpServerAuthentication>))]
internal enum RdpServerAuthentication { Require = 1, Warn = 2 }

[JsonConverter(typeof(JsonStringEnumConverter<RdpDisplayMode>))]
internal enum RdpDisplayMode { FitToWindow, SmartSize, Fullscreen, Fixed }

[JsonConverter(typeof(JsonStringEnumConverter<RdpAudioPlayback>))]
internal enum RdpAudioPlayback { Local = 0, Remote = 1, Disabled = 2 }

[JsonConverter(typeof(JsonStringEnumConverter<RdpAudioQuality>))]
internal enum RdpAudioQuality { Dynamic = 0, Medium = 1, High = 2 }

internal static class RdpIdleTimeout
{
    internal const int MaxMinutes = 240;
    internal static int? Parse(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)
            && minutes is >= 0 and <= MaxMinutes ? minutes : null;
}

internal static class RdpDriveSelection
{
    internal static string? Normalize(string value)
    {
        var letters = new SortedSet<char>();
        foreach (var token in value.Split([',', ';', '、', '，', '；'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!char.IsAsciiLetter(token[0]) || (token.Length != 1 && (token.Length != 2 || token[1] != ':')))
                return null;
            letters.Add(char.ToUpperInvariant(token[0]));
        }
        return letters.Count == 0 ? null : string.Join(',', letters);
    }
}

internal readonly record struct RdpPerformance(int? ColorDepth = null, bool? CacheBitmaps = null, bool? Wallpaper = null,
    bool? Themes = null, bool? FontSmoothing = null, bool? DesktopComposition = null)
{
    internal RdpPerformance WithDefaults(RdpPerformance parent) => new(
        ColorDepth ?? parent.ColorDepth, CacheBitmaps ?? parent.CacheBitmaps, Wallpaper ?? parent.Wallpaper,
        Themes ?? parent.Themes, FontSmoothing ?? parent.FontSmoothing, DesktopComposition ?? parent.DesktopComposition);

    internal static bool SupportsColorDepth(int value) => value is 8 or 15 or 16 or 24 or 32;
}

internal static class RdpRoutingToken
{
    // Leave room in the one-byte X.224 length for the header, negotiation, correlation info and CRLF.
    internal const int MaxBytes = 203;
    internal static readonly UTF8Encoding Encoding = new(false, true);

    internal static string WithoutTerminator(string value) => value.EndsWith("\r\n", StringComparison.Ordinal)
        ? value[..^2] : value.EndsWith('\n') ? value[..^1] : value;

    internal static bool IsValid(string value)
    {
        if (value.Any(char.IsControl))
            return false;
        try { return Encoding.GetByteCount(value) <= MaxBytes; }
        catch (EncoderFallbackException) { return false; }
    }
}

internal readonly record struct RdpDisplay(RdpDisplayMode Mode, int Width = 0, int Height = 0)
{
    internal bool FitsWindow => Mode is RdpDisplayMode.FitToWindow or RdpDisplayMode.Fullscreen;
    internal bool IsValid => Mode == RdpDisplayMode.Fixed ? ValidSize(Width, Height) : Enum.IsDefined(Mode);

    internal static RdpDisplay? FixedSize(string? value)
    {
        var parts = value?.Split(['x', 'X', '×'], 2, StringSplitOptions.TrimEntries);
        if (parts is [var width, var height] && int.TryParse(width, out var w) && int.TryParse(height, out var h)
            && ValidSize(w, h))
            return new(RdpDisplayMode.Fixed, w, h);
        return null;
    }

    private static bool ValidSize(int width, int height) => width is >= 200 and <= 8192 && height is >= 200 and <= 8192;
}

public readonly record struct ConnectionTag(string Name, string Color)
{
    internal static bool IsValidName(string? name)
        => !string.IsNullOrWhiteSpace(name) && name.Length <= 24 && !name.Any(char.IsControl);
}

internal sealed record ConnectionEntry(Guid Id, Guid? Parent, bool Folder, string Name)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Collapsed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserField { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LoadCustomIcon { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OpenOnStartup { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConnectionTag[]? Tags { get; init; }
    public string? Protocol { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TerminalCommand { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TerminalWorkingDirectory { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TerminalReview { get; init; }
    public string? Host { get; init; }
    public int? Port { get; init; }
    public string? User { get; init; }
    public string? Domain { get; init; }
    public RdpDisplay? RdpDisplay { get; init; }
    public bool? RdpAutomaticResize { get; init; }
    public bool? RdpAdminSession { get; init; }
    public string? RdpLoadBalanceInfo { get; init; }
    public RdpServerAuthentication? RdpServerAuthentication { get; init; }
    public RdpAudioPlayback? RdpAudioPlayback { get; init; }
    public RdpAudioQuality? RdpAudioQuality { get; init; }
    public int? RdpIdleMinutes { get; init; }
    public bool? RdpAlertOnIdle { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RdpPerformance RdpPerformance { get; init; }
    public string? Gateway { get; init; }
    public RdpGatewayMode? GatewayMode { get; init; }
    public RdpGatewayAuthentication? GatewayAuthentication { get; init; }
    public string? GatewayUser { get; init; }
    public string? GatewayDomain { get; init; }
    public Guid? GatewayCredential { get; init; }
    public bool GatewayRequiresPassword { get; init; }
    public bool IgnoreInheritedGatewayPassword { get; init; }
    public string? SshHostKey { get; init; }
    public string? PuttySession { get; init; }
    public bool? RedirectClipboard { get; init; }
    public bool? RedirectDrives { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RedirectDriveLetters { get; init; }
    public bool? RedirectPrinters { get; init; }
    public bool? RedirectPorts { get; init; }
    public bool? RedirectSmartCards { get; init; }
    public bool? RedirectKeys { get; init; }
    public Guid? Credential { get; init; }
    public bool RequiresPassword { get; init; }
    public bool IgnoreInheritedPassword { get; init; }

    internal bool HasPasswordRule => Credential.HasValue || RequiresPassword || IgnoreInheritedPassword;
    internal bool HasGatewayPasswordRule => GatewayCredential.HasValue || GatewayRequiresPassword || IgnoreInheritedGatewayPassword;

    internal bool SameConfigurationAs(ConnectionEntry other)
        => this == other || (this with { Tags = other.Tags }) == other
            && (Tags ?? []).AsSpan().SequenceEqual(other.Tags ?? []);
}

internal sealed record ConnectionTarget(string Name, string Protocol, string Host, int Port, string User = "",
    string Domain = "", string Gateway = "", bool RedirectClipboard = true, bool RedirectDrives = false,
    Guid? Credential = null, bool RequiresPassword = false, string? SshHostKey = null)
{
    public RdpDisplay RdpDisplay { get; init; }
    public RdpAudioPlayback RdpAudioPlayback { get; init; }
    public RdpAudioQuality RdpAudioQuality { get; init; }
    public int RdpIdleMinutes { get; init; }
    public bool RdpAlertOnIdle { get; init; }
    public RdpPerformance RdpPerformance { get; init; }
    public bool RdpAutomaticResize { get; init; } = true;
    public bool RdpAdminSession { get; init; }
    public string RdpLoadBalanceInfo { get; init; } = "";
    public RdpServerAuthentication RdpServerAuthentication { get; init; } = RdpServerAuthentication.Warn;
    public RdpGatewayMode GatewayMode { get; init; }
    public RdpGatewayAuthentication GatewayAuthentication { get; init; }
    public string GatewayUser { get; init; } = "";
    public string GatewayDomain { get; init; } = "";
    public Guid? GatewayCredential { get; init; }
    public bool GatewayRequiresPassword { get; init; }
    public string PuttySession { get; init; } = "";
    public string? TerminalCommand { get; init; }
    public string? TerminalWorkingDirectory { get; init; }
    public string? TerminalReview { get; init; }
    public bool RedirectPrinters { get; init; }
    public bool RedirectPorts { get; init; }
    public string? RedirectDriveLetters { get; init; }
    public bool RedirectSmartCards { get; init; }
    public bool RedirectKeys { get; init; }

    internal const string TerminalProtocol = "TERMINAL";
    internal static IReadOnlyList<string> SupportedProtocols { get; } = ["RDP", TerminalProtocol];
    internal static bool Supports(string protocol) => protocol is "RDP" or TerminalProtocol;
    internal static string ProtocolLabel(string protocol) => protocol == TerminalProtocol ? "终端" : protocol;
    internal bool IsTerminal => Protocol == TerminalProtocol;
    internal static int DefaultPort(string protocol) => protocol switch
    {
        "SSH" => 22,
        "TELNET" or "RAW" => 23,
        "RLOGIN" => 513,
        _ => 3389,
    };
}

internal sealed record WorkspaceData(List<ConnectionEntry> Entries, bool Dark = true, int SidebarWidth = 270, string? PuttyPath = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IndependentConnections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DisableAutomaticUpdates { get; init; }
}
internal sealed record ExportedPassword(Guid EntryId, string? Password, string? GatewayPassword);
internal sealed record PasswordBackup(string Format, WorkspaceData Data, List<ExportedPassword> Passwords)
{
    internal const string FormatName = "ModernRemote.PlaintextBackup.v1";
}

[JsonSerializable(typeof(WorkspaceData))]
[JsonSerializable(typeof(PasswordBackup))]
internal sealed partial class WorkspaceJson : JsonSerializerContext;

internal sealed class ConnectionStore(string directory, bool independent = false, Func<ConnectionEntry, ConnectionEntry>? upgrade = null)
{
    private readonly string _path = Path.GetFullPath(Path.Combine(directory, "connections.json"));
    private bool _recovered;
    private bool _migrating;

    internal WorkspaceData Load(out bool recovered)
    {
        recovered = _recovered = false;
        if (!File.Exists(_path) && !File.Exists(_path + ".bak"))
            return new([]) { IndependentConnections = independent };
        try { return ReadWorkspace(_path); }
        catch (Exception error) when ((error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) && File.Exists(_path + ".bak"))
        {
            var data = ReadWorkspace(_path + ".bak");
            recovered = _recovered = true;
            return data;
        }
    }

    private WorkspaceData ReadWorkspace(string path)
    {
        var data = Read(path);
        _migrating = independent && !data.IndependentConnections;
        if (_migrating)
            data = data with { Entries = Materialize(data.Entries), IndependentConnections = true };
        if (upgrade is null)
            return data;
        var upgraded = data.Entries.Select(upgrade).ToList();
        if (upgraded.SequenceEqual(data.Entries))
            return data;
        _migrating = true;
        return data with { Entries = upgraded };
    }

    internal static WorkspaceData Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var data = JsonSerializer.Deserialize(file, WorkspaceJson.Default.WorkspaceData)
            ?? throw new InvalidDataException("连接文件为空。");
        EntryLookup.Validate(data.Entries);
        return data;
    }

    internal void Save(WorkspaceData data, WorkspaceData? expected = null)
    {
        using var writer = LockForSave();
        if (expected is not null)
        {
            var current = Load(out _);
            if ((current with { Entries = expected.Entries }) != expected
                || current.Entries.Count != expected.Entries.Count
                || !current.Entries.Zip(expected.Entries, (actual, prior) => actual.SameConfigurationAs(prior)).All(equal => equal))
                throw new InvalidOperationException("连接文件已被另一个窗口或程序更新。请重新打开工作区后再保存。");
        }
        SaveCore(data, preserveBackup: false);
    }

    internal WorkspaceData SetFolderCollapsed(Guid id, bool collapsed)
    {
        using var writer = LockForSave();
        var data = Load(out _);
        var index = data.Entries.FindIndex(entry => entry.Folder && entry.Id == id);
        if (index < 0)
            throw new InvalidOperationException("目录已从连接文件中移除，请重新打开工作区。");

        var folder = data.Entries[index];
        if (folder.Collapsed == collapsed)
            return data;
        data.Entries[index] = folder with { Collapsed = collapsed };
        SaveCore(data, preserveBackup: true);
        return data;
    }

    internal (WorkspaceData Data, ConnectionEntry Copy) Duplicate(Guid id)
    {
        using var writer = LockForSave();
        var data = Load(out _);
        var copy = EntryLookup.Duplicate(data.Entries, id);
        SaveCore(data, preserveBackup: false);
        return (data, copy);
    }

    private FileStream LockForSave()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        return File.Open(_path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
    }

    private void SaveCore(WorkspaceData data, bool preserveBackup)
    {
        var backup = _recovered ? _path + $".invalid.{Guid.NewGuid():N}" : preserveBackup && !_migrating ? null : _path + ".bak";
        Write(_path, data, backup);
        _recovered = _migrating = false;
    }

    internal void Export(string path, WorkspaceData data)
        => Write(ExportDestination(path), data);

    internal void ExportWithPasswords(string path, WorkspaceData data, Func<Guid, string?> readPassword)
    {
        var destination = ExportDestination(path);
        EntryLookup.Validate(data.Entries);
        var passwords = new List<ExportedPassword>();
        var cached = new Dictionary<Guid, string>();
        string? Read(Guid? credential)
        {
            if (credential is not { } id)
                return null;
            if (!cached.TryGetValue(id, out var value))
            {
                value = readPassword(id) ?? throw new InvalidOperationException("有已保存的凭据无法读取，请重新输入该密码后再导出。");
                cached.Add(id, value);
            }
            return value;
        }

        var entries = data.Entries.Select(entry =>
        {
            if (entry.Credential.HasValue || entry.GatewayCredential.HasValue)
                passwords.Add(new(entry.Id, Read(entry.Credential), Read(entry.GatewayCredential)));
            return entry with { Credential = null, GatewayCredential = null, LoadCustomIcon = false };
        }).ToList();
        var backup = new PasswordBackup(PasswordBackup.FormatName, data with { Entries = entries }, passwords);
        WriteAtomic(destination, null, file => JsonSerializer.Serialize(file, backup, WorkspaceJson.Default.PasswordBackup));
    }

    internal string ExportDestination(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("请选择导出文件路径。");
        var destination = Path.GetFullPath(path);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var connectionFile = ComparisonPath(_path);
        var exportFile = ComparisonPath(destination);
        if (exportFile.Equals(connectionFile, comparison) || exportFile.Equals(connectionFile + ".bak", comparison))
            throw new InvalidOperationException("请选择新路径，导出文件不能覆盖当前连接文件或其备份。");

        return destination;
    }

    private static string ComparisonPath(string path)
    {
        if (!OperatingSystem.IsWindows())
            return path;
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[8..];
        if (path.Length >= 7 && path[5] == ':' && (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)))
            return path[4..];
        return path;
    }

    internal static void Write(string path, WorkspaceData data) => Write(path, data, null);

    private static void Write(string path, WorkspaceData data, string? backup)
    {
        EntryLookup.Validate(data.Entries);
        WriteAtomic(path, backup, file => JsonSerializer.Serialize(file, data, WorkspaceJson.Default.WorkspaceData));
    }

    private static void WriteAtomic(string path, string? backup, Action<Stream> serialize)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                serialize(file);
                file.Flush(flushToDisk: true);
            }
            if (backup is not null && File.Exists(path))
                File.Replace(temporary, path, backup);
            else
                File.Move(temporary, path, overwrite: backup is null);
        }
        finally { File.Delete(temporary); }
    }

    internal static ConnectionTarget Resolve(ConnectionEntry entry, IReadOnlyList<ConnectionEntry> entries)
    {
        var chain = entries.Lineage(entry).ToList();
        var performance = new RdpPerformance();
        foreach (var item in chain)
            performance = performance.WithDefaults(item.RdpPerformance);
        var protocol = chain.Select(item => item.Protocol).FirstOrDefault(value => value is not null) ?? "RDP";
        var credential = chain.FirstOrDefault(item => item.HasPasswordRule);
        var gatewayCredential = chain.FirstOrDefault(item => item.HasGatewayPasswordRule);
        var gateway = chain.Select(item => item.Gateway).FirstOrDefault(value => value is not null)?.Trim() ?? "";
        var driveRule = chain.FirstOrDefault(item => item.RedirectDrives.HasValue || item.RedirectDriveLetters is not null);
        var gatewayMode = chain.FirstOrDefault(DefinesGatewayMode)?.GatewayMode
            ?? (gateway.Length == 0 ? RdpGatewayMode.Never : RdpGatewayMode.Always);
        return new(entry.Name, protocol,
            chain.Select(item => item.Host).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.Port).FirstOrDefault(value => value.HasValue) ?? ConnectionTarget.DefaultPort(protocol),
            chain.Select(item => item.User).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.Domain).FirstOrDefault(value => value is not null) ?? "",
            gateway,
            chain.Select(item => item.RedirectClipboard).FirstOrDefault(value => value.HasValue) ?? true,
            driveRule?.RedirectDrives ?? false,
            credential?.Credential, credential?.RequiresPassword ?? false,
            chain.Select(item => item.SshHostKey).FirstOrDefault(value => value is not null))
        {
            RdpDisplay = chain.Select(item => item.RdpDisplay).FirstOrDefault(value => value.HasValue) ?? default,
            RdpAudioPlayback = chain.Select(item => item.RdpAudioPlayback).FirstOrDefault(value => value.HasValue) ?? RdpAudioPlayback.Local,
            RdpAudioQuality = chain.Select(item => item.RdpAudioQuality).FirstOrDefault(value => value.HasValue) ?? RdpAudioQuality.Dynamic,
            RdpIdleMinutes = chain.Select(item => item.RdpIdleMinutes).FirstOrDefault(value => value.HasValue) ?? 0,
            RdpAlertOnIdle = chain.Select(item => item.RdpAlertOnIdle).FirstOrDefault(value => value.HasValue) ?? false,
            RdpPerformance = performance,
            RdpAutomaticResize = chain.Select(item => item.RdpAutomaticResize).FirstOrDefault(value => value.HasValue) ?? true,
            RdpAdminSession = chain.Select(item => item.RdpAdminSession).FirstOrDefault(value => value.HasValue) ?? false,
            RdpLoadBalanceInfo = chain.Select(item => item.RdpLoadBalanceInfo).FirstOrDefault(value => value is not null) ?? "",
            RdpServerAuthentication = chain.Select(item => item.RdpServerAuthentication).FirstOrDefault(value => value.HasValue)
                ?? RdpServerAuthentication.Warn,
            GatewayMode = gatewayMode,
            GatewayAuthentication = chain.Select(item => item.GatewayAuthentication).FirstOrDefault(value => value.HasValue)
                ?? RdpGatewayAuthentication.Prompt,
            GatewayUser = chain.Select(item => item.GatewayUser).FirstOrDefault(value => value is not null) ?? "",
            GatewayDomain = chain.Select(item => item.GatewayDomain).FirstOrDefault(value => value is not null) ?? "",
            GatewayCredential = gatewayCredential?.GatewayCredential,
            GatewayRequiresPassword = gatewayCredential?.GatewayRequiresPassword ?? false,
            PuttySession = chain.Select(item => item.PuttySession).FirstOrDefault(value => value is not null) ?? "",
            TerminalCommand = entry.TerminalCommand,
            TerminalWorkingDirectory = entry.TerminalWorkingDirectory,
            TerminalReview = entry.TerminalReview,
            RedirectPrinters = chain.Select(item => item.RedirectPrinters).FirstOrDefault(value => value.HasValue) ?? false,
            RedirectPorts = chain.Select(item => item.RedirectPorts).FirstOrDefault(value => value.HasValue) ?? false,
            RedirectDriveLetters = driveRule?.RedirectDriveLetters is { } letters ? RdpDriveSelection.Normalize(letters) : null,
            RedirectSmartCards = chain.Select(item => item.RedirectSmartCards).FirstOrDefault(value => value.HasValue) ?? false,
            RedirectKeys = chain.Select(item => item.RedirectKeys).FirstOrDefault(value => value.HasValue) ?? false,
        };
    }

    internal static ConnectionTarget ResolveDirect(ConnectionEntry entry) => Resolve(entry with { Parent = null }, []);

    internal static List<ConnectionEntry> Materialize(IReadOnlyList<ConnectionEntry> entries)
    {
        return entries.Select(entry =>
        {
            if (entry.Folder)
                return entry;
            var chain = entries.Lineage(entry).ToList();
            T Value<T>(Func<ConnectionEntry, T> read) => chain.Select(read).FirstOrDefault(value => value is not null)!;
            var password = chain.Find(item => item.HasPasswordRule);
            var gatewayPassword = chain.Find(item => item.HasGatewayPasswordRule);
            var drives = chain.Find(item => item.RedirectDrives.HasValue || item.RedirectDriveLetters is not null);
            var performance = new RdpPerformance();
            foreach (var item in chain)
                performance = performance.WithDefaults(item.RdpPerformance);
            return entry with
            {
                Description = Value(item => item.Description), UserField = Value(item => item.UserField),
                Protocol = Value(item => item.Protocol), Host = Value(item => item.Host), Port = Value(item => item.Port),
                User = Value(item => item.User), Domain = Value(item => item.Domain),
                Credential = password?.Credential, RequiresPassword = password?.RequiresPassword ?? false, IgnoreInheritedPassword = false,
                Gateway = Value(item => item.Gateway), GatewayMode = chain.Find(DefinesGatewayMode)?.GatewayMode,
                GatewayAuthentication = Value(item => item.GatewayAuthentication), GatewayUser = Value(item => item.GatewayUser),
                GatewayDomain = Value(item => item.GatewayDomain), GatewayCredential = gatewayPassword?.GatewayCredential,
                GatewayRequiresPassword = gatewayPassword?.GatewayRequiresPassword ?? false, IgnoreInheritedGatewayPassword = false,
                SshHostKey = Value(item => item.SshHostKey), PuttySession = Value(item => item.PuttySession),
                RdpDisplay = Value(item => item.RdpDisplay), RdpAutomaticResize = Value(item => item.RdpAutomaticResize),
                RdpAdminSession = Value(item => item.RdpAdminSession), RdpLoadBalanceInfo = Value(item => item.RdpLoadBalanceInfo),
                RdpServerAuthentication = Value(item => item.RdpServerAuthentication), RdpAudioPlayback = Value(item => item.RdpAudioPlayback),
                RdpAudioQuality = Value(item => item.RdpAudioQuality), RdpIdleMinutes = Value(item => item.RdpIdleMinutes),
                RdpAlertOnIdle = Value(item => item.RdpAlertOnIdle), RdpPerformance = performance,
                RedirectClipboard = Value(item => item.RedirectClipboard), RedirectDrives = drives?.RedirectDrives,
                RedirectDriveLetters = drives?.RedirectDriveLetters, RedirectPrinters = Value(item => item.RedirectPrinters),
                RedirectPorts = Value(item => item.RedirectPorts), RedirectSmartCards = Value(item => item.RedirectSmartCards),
                RedirectKeys = Value(item => item.RedirectKeys),
            };
        }).ToList();
    }

    // An explicit empty host in older profiles disabled the gateway for that branch.
    internal static bool DefinesGatewayMode(ConnectionEntry entry) => entry.GatewayMode.HasValue || entry.Gateway == "";
}

internal static class ConnectionImport
{
    internal static List<ConnectionEntry> ReadModern(string path, IEnumerable<Guid> existing)
        => ReadModernWithPasswords(path, existing, out _).Select(item => item.Entry).ToList();

    internal static List<ImportedConnection> ReadModernWithPasswords(string path, IEnumerable<Guid> existing, out bool independent)
    {
        List<ConnectionEntry> entries;
        var passwords = new Dictionary<Guid, ExportedPassword>();
        try
        {
            using var file = File.OpenRead(path);
            using var json = JsonDocument.Parse(file);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Format", out var format))
            {
                if (format.ValueKind != JsonValueKind.String || format.GetString() != PasswordBackup.FormatName)
                    throw new InvalidDataException("此 ModernRemote 备份格式不受支持。");
                var backup = root.Deserialize(WorkspaceJson.Default.PasswordBackup);
                if (backup?.Data?.Entries is not { } saved || backup.Passwords is null)
                    throw new InvalidDataException("ModernRemote 密码备份不完整。");
                entries = saved;
                independent = backup.Data.IndependentConnections;
                var entryIds = entries.Select(item => item.Id).ToHashSet();
                foreach (var password in backup.Passwords)
                    if (password is null || !entryIds.Contains(password.EntryId) || !passwords.TryAdd(password.EntryId, password))
                        throw new InvalidDataException("密码备份包含无效或重复的连接引用。");
            }
            else
            {
                var data = root.Deserialize(WorkspaceJson.Default.WorkspaceData);
                entries = data?.Entries ?? throw new InvalidDataException("连接文件为空。");
                independent = data!.IndependentConnections;
            }
            EntryLookup.Validate(entries);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("JSON 无法作为 ModernRemote 连接文件读取。请检查或重新导出该文件。");
        }
        var used = existing.ToHashSet();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var entry in entries)
        {
            var id = entry.Id;
            while (!used.Add(id))
                id = Guid.NewGuid();
            ids.Add(entry.Id, id);
        }
        return entries.Select(entry =>
        {
            var password = passwords.GetValueOrDefault(entry.Id);
            var imported = entry with
            {
                Id = ids[entry.Id],
                Parent = entry.Parent is { } parent && ids.TryGetValue(parent, out var mapped) ? mapped : null,
                Credential = null,
                RequiresPassword = entry.Credential.HasValue || entry.RequiresPassword || password?.Password is not null,
                GatewayCredential = null,
                GatewayRequiresPassword = entry.GatewayCredential.HasValue || entry.GatewayRequiresPassword || password?.GatewayPassword is not null,
                LoadCustomIcon = false,
            };
            return new ImportedConnection(imported, password?.Password, password?.GatewayPassword);
        }).ToList();
    }

    internal static List<ConnectionEntry> Read(string path, IEnumerable<Guid> existing, ImportDiagnostics? diagnostics = null)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16_000_000 });
        XElement? root;
        try { root = XDocument.Load(reader).Root; }
        catch (XmlException error)
        {
            throw new InvalidDataException($"XML 第 {error.LineNumber} 行无法解析。请检查或重新导出该文件。");
        }
        if (root?.Name.LocalName != "Connections")
            throw new InvalidDataException("请选择可读取的 mRemoteNG 连接 XML。");
        var result = new List<ConnectionEntry>();
        var ids = existing.ToHashSet();
        ReadNodes(root, null, result, ids, 0, diagnostics);
        if (result.Count == 0)
            throw new InvalidDataException("文件没有可读的连接。请确认源文件已在 mRemoteNG 中正常解锁或导出。");
        return result;
    }

    private static void ReadNodes(XElement container, Guid? parent, List<ConnectionEntry> result, HashSet<Guid> ids, int depth,
        ImportDiagnostics? diagnostics)
    {
        if (depth >= 128)
            throw new InvalidDataException("连接目录层级超过上限。");
        foreach (var node in container.Elements().Where(node => node.Name.LocalName == "Node"))
        {
            var type = (string?)node.Attribute("Type");
            var folder = string.Equals(type, "Container", StringComparison.OrdinalIgnoreCase);
            if (!folder && !string.Equals(type, "Connection", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics?.Add("已跳过无法识别的节点类型");
                continue;
            }
            var id = Guid.TryParse((string?)node.Attribute("Id") ?? (string?)node.Attribute("ConstantID"), out var parsed) ? parsed : Guid.NewGuid();
            while (!ids.Add(id))
                id = Guid.NewGuid();
            var protocol = ReadValue(node, "Protocol")?.ToUpperInvariant();
            if (protocol == "SSH2")
                protocol = "SSH";
            var password = ReadValue(node, "Password");
            var gatewayPassword = ReadValue(node, "RDGatewayPassword");
            var gatewayAuth = ReadGatewayAuthentication(ReadValue(node, "RDGatewayUseConnectionCredentials"), diagnostics);
            diagnostics?.CheckFields(name => ReadValue(node, name));
            result.Add(new(id, parent, folder, (string?)node.Attribute("Name") ?? "未命名")
            {
                Collapsed = folder && ReadCollapsed((string?)node.Attribute("Expanded"), diagnostics),
                Description = ReadValue(node, "Description", "Descr"),
                UserField = ReadValue(node, "UserField"),
                Protocol = protocol,
                Host = ReadValue(node, "Hostname"),
                Port = ReadPort(ReadValue(node, "Port"), diagnostics),
                User = ReadValue(node, "Username"),
                PuttySession = ReadPuttySession(ReadValue(node, "PuttySession")),
                Domain = ReadValue(node, "Domain"),
                RdpDisplay = ReadRdpDisplay(ReadValue(node, "Resolution"), diagnostics),
                RdpAutomaticResize = ReadFlag(node, "AutomaticResize"),
                RdpAdminSession = ReadRdpAdminSession(name => (string?)node.Attribute(name)),
                RdpLoadBalanceInfo = ReadRdpLoadBalanceInfo(ReadValue(node, "LoadBalanceInfo"), diagnostics),
                RdpServerAuthentication = ReadRdpServerAuthentication(ReadValue(node, "RDPAuthenticationLevel"), diagnostics),
                RdpAudioPlayback = ReadRdpAudioPlayback(ReadValue(node, "RedirectSound"), diagnostics),
                RdpAudioQuality = ReadRdpAudioQuality(ReadValue(node, "SoundQuality"), diagnostics),
                RdpIdleMinutes = ReadRdpIdleMinutes(ReadValue(node, "RDPMinutesToIdleTimeout"), diagnostics),
                RdpAlertOnIdle = ReadRdpIdleAlert(ReadValue(node, "RDPAlertIdleTimeout"), diagnostics),
                RdpPerformance = ReadRdpPerformance(name => ReadValue(node, name), diagnostics),
                Gateway = ReadValue(node, "RDGatewayHostname")?.Trim(),
                GatewayMode = ReadGatewayMode(ReadValue(node, "RDGatewayUsageMethod"), diagnostics),
                GatewayAuthentication = gatewayAuth,
                GatewayUser = ReadValue(node, "RDGatewayUsername"),
                GatewayDomain = ReadValue(node, "RDGatewayDomain"),
                GatewayRequiresPassword = UsesIndependentGatewayPassword(gatewayAuth) && !string.IsNullOrEmpty(gatewayPassword),
                IgnoreInheritedGatewayPassword = gatewayPassword == "",
                RedirectClipboard = ReadFlag(node, "RedirectClipboard"),
                RedirectDrives = ReadFlag(node, "RedirectDiskDrives"),
                RedirectPrinters = ReadFlag(node, "RedirectPrinters"),
                RedirectPorts = ReadFlag(node, "RedirectPorts"),
                RedirectSmartCards = ReadFlag(node, "RedirectSmartCards"),
                RedirectKeys = ReadFlag(node, "RedirectKeys"),
                RequiresPassword = !string.IsNullOrEmpty(password),
                IgnoreInheritedPassword = password == "",
            });
            if (folder)
                ReadNodes(node, id, result, ids, depth + 1, diagnostics);
        }
    }

    private static string? ReadValue(XElement node, string name, string? legacyAttribute = null)
        => bool.TryParse((string?)node.Attribute("Inherit" + name), out var inherit) && inherit
            ? null : (legacyAttribute is null ? null : (string?)node.Attribute(legacyAttribute)) ?? (string?)node.Attribute(name);

    private static bool? ReadFlag(XElement node, string name)
        => bool.TryParse(ReadValue(node, name), out var enabled) ? enabled : null;

    private static bool ReadCollapsed(string? expanded, ImportDiagnostics? diagnostics)
    {
        if (bool.TryParse(expanded, out var value))
            return !value;
        if (!string.IsNullOrWhiteSpace(expanded))
            diagnostics?.Add("目录展开状态无法识别，已按展开导入");
        return false;
    }

    internal static int? ReadPort(string? value, ImportDiagnostics? diagnostics)
    {
        if (int.TryParse(value, out var port) && port is > 0 and <= 65535)
            return port;
        if (!string.IsNullOrWhiteSpace(value))
            diagnostics?.Add("端口无效，使用继承值或协议默认值");
        return null;
    }

    internal static RdpGatewayMode? ReadGatewayMode(string? value, ImportDiagnostics? diagnostics)
    {
        if (Enum.TryParse<RdpGatewayMode>(value, ignoreCase: true, out var mode) && Enum.IsDefined(mode))
            return mode;
        if (!string.IsNullOrWhiteSpace(value))
            diagnostics?.Add("RD Gateway 模式无法识别，请核对导入后的网关设置");
        return null;
    }

    internal static RdpGatewayAuthentication? ReadGatewayAuthentication(string? value, ImportDiagnostics? diagnostics)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "NO" or "0": return RdpGatewayAuthentication.Separate;
            case "YES" or "1": return RdpGatewayAuthentication.SameAsHost;
            case "SMARTCARD" or "2": return RdpGatewayAuthentication.SmartCard;
            case null or "": return null;
            default:
                diagnostics?.Add("RD Gateway 认证来源无法识别，请核对网关设置");
                return null;
        }
    }

    internal static bool UsesIndependentGatewayPassword(RdpGatewayAuthentication? authentication)
        => authentication is null or RdpGatewayAuthentication.Separate;

    internal static RdpDisplay? ReadRdpDisplay(string? value, ImportDiagnostics? diagnostics)
    {
        var mode = value?.Trim().ToUpperInvariant();
        var display = mode switch
        {
            "FITTOWINDOW" => new RdpDisplay(RdpDisplayMode.FitToWindow),
            "SMARTSIZE" => new RdpDisplay(RdpDisplayMode.SmartSize),
            "FULLSCREEN" => new RdpDisplay(RdpDisplayMode.Fullscreen),
            _ => RdpDisplay.FixedSize(mode?.StartsWith("RES", StringComparison.Ordinal) == true ? mode[3..] : mode),
        };
        if (display is null && !string.IsNullOrWhiteSpace(value))
            diagnostics?.Add("RDP 桌面尺寸无法识别，使用继承值或默认值");
        return display;
    }

    internal static bool? ReadRdpAdminSession(Func<string, string?> field)
    {
        // Legacy exports call the value ConnectToConsole and the inheritance flag InheritUseConsoleSession.
        if (bool.TryParse(field("InheritUseConsoleSession") ?? field("InheritConnectToConsole"), out var inherit) && inherit)
            return null;
        return bool.TryParse(field("UseConsoleSession") ?? field("ConnectToConsole"), out var value) ? value : null;
    }

    internal static string? ReadRdpLoadBalanceInfo(string? value, ImportDiagnostics? diagnostics)
    {
        if (value is null)
            return null;
        var token = RdpRoutingToken.WithoutTerminator(value);
        if (RdpRoutingToken.IsValid(token))
            return token;
        diagnostics?.Add("RDP 负载均衡令牌无效，使用继承值或默认值");
        return null;
    }

    internal static RdpServerAuthentication? ReadRdpServerAuthentication(string? value, ImportDiagnostics? diagnostics)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "AUTHREQUIRED" or "1": return RdpServerAuthentication.Require;
            case "WARNONFAILEDAUTH" or "2": return RdpServerAuthentication.Warn;
            case null or "": return null;
            case "NOAUTH" or "0":
                diagnostics?.Add("旧版 RDP 跳过服务器身份验证的设置已改用继承策略，默认在验证失败时询问");
                return null;
            default:
                diagnostics?.Add("RDP 服务器身份验证策略无法识别，已要求验证成功");
                return RdpServerAuthentication.Require;
        }
    }

    internal static string? ReadPuttySession(string? value)
        => string.Equals(value, "Default Settings", StringComparison.OrdinalIgnoreCase) ? "" : value;

    internal static RdpAudioPlayback? ReadRdpAudioPlayback(string? value, ImportDiagnostics? diagnostics)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "BRINGTOTHISCOMPUTER" or "0": return RdpAudioPlayback.Local;
            case "LEAVEATREMOTECOMPUTER" or "1": return RdpAudioPlayback.Remote;
            case "DONOTPLAY" or "2": return RdpAudioPlayback.Disabled;
            case null or "": return null;
            default:
                diagnostics?.Add("RDP 声音播放位置无法识别，请核对导入后的设置");
                return null;
        }
    }

    internal static RdpAudioQuality? ReadRdpAudioQuality(string? value, ImportDiagnostics? diagnostics)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "DYNAMIC" or "0": return RdpAudioQuality.Dynamic;
            case "MEDIUM" or "1": return RdpAudioQuality.Medium;
            case "HIGH" or "2": return RdpAudioQuality.High;
            case null or "": return null;
            default:
                diagnostics?.Add("RDP 播放音质无法识别，请核对导入后的设置");
                return null;
        }
    }

    internal static int? ReadRdpIdleMinutes(string? value, ImportDiagnostics? diagnostics)
    {
        var minutes = RdpIdleTimeout.Parse(value);
        if (minutes is null && !string.IsNullOrWhiteSpace(value))
            diagnostics?.Add($"RDP 空闲断开时间须为 0 至 {RdpIdleTimeout.MaxMinutes} 分钟，请核对导入后的设置");
        return minutes;
    }

    internal static bool? ReadRdpIdleAlert(string? value, ImportDiagnostics? diagnostics)
    {
        if (bool.TryParse(value, out var alert))
            return alert;
        if (!string.IsNullOrWhiteSpace(value))
            diagnostics?.Add("RDP 空闲断开提醒无法识别，请核对导入后的设置");
        return null;
    }

    internal static RdpPerformance ReadRdpPerformance(Func<string, string?> field, ImportDiagnostics? diagnostics)
    {
        var colors = field("Colors")?.Trim();
        int? depth = colors?.ToUpperInvariant() switch
        {
            "COLORS256" or "8" => 8,
            "COLORS15BIT" or "15" => 15,
            "COLORS16BIT" or "16" => 16,
            "COLORS24BIT" or "24" => 24,
            "COLORS32BIT" or "32" => 32,
            _ => null,
        };
        if (depth is null && !string.IsNullOrEmpty(colors))
            diagnostics?.Add("RDP 颜色深度无法识别，请核对导入后的设置");

        bool? ReadOption(string name, string label)
        {
            var value = field(name);
            if (bool.TryParse(value, out var enabled))
                return enabled;
            if (!string.IsNullOrWhiteSpace(value))
                diagnostics?.Add($"RDP {label}设置无法识别，请核对导入后的设置");
            return null;
        }

        return new(depth, ReadOption("CacheBitmaps", "位图缓存"), ReadOption("DisplayWallpaper", "桌面壁纸"),
            ReadOption("DisplayThemes", "视觉主题"), ReadOption("EnableFontSmoothing", "字体平滑"),
            ReadOption("EnableDesktopComposition", "桌面合成"));
    }
}

internal sealed class ImportDiagnostics
{
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    internal IEnumerable<string> Messages => _counts.Select(issue => $"{issue.Value} 项 · {issue.Key}");

    internal void Add(string message) => _counts[message] = _counts.GetValueOrDefault(message) + 1;

    internal void CheckFields(Func<string, string?> value)
    {
        if (bool.TryParse(value("UseCredSsp"), out var credSsp) && !credSsp)
            Add("RDP 的 CredSSP 已启用，按服务器能力协商网络级别身份验证");
        if (!string.IsNullOrEmpty(value("PreExtApp")) || !string.IsNullOrEmpty(value("PostExtApp")) || !string.IsNullOrEmpty(value("ExtApp")))
            Add("外部工具关联未迁移");
    }
}

internal static class EntryLookup
{
    internal const int MaxDepth = 128;

    internal static ConnectionEntry? FindFolder(this IReadOnlyList<ConnectionEntry> entries, Guid id)
        => entries.FirstOrDefault(entry => entry.Folder && entry.Id == id);

    internal static IEnumerable<ConnectionEntry> Lineage(this IReadOnlyList<ConnectionEntry> entries, ConnectionEntry entry)
    {
        var visited = new HashSet<Guid>();
        for (ConnectionEntry? item = entry; item is not null && visited.Add(item.Id);)
        {
            yield return item;
            item = item.Parent is { } parent ? entries.FindFolder(parent) : null;
        }
    }

    internal static string FolderPath(this IReadOnlyList<ConnectionEntry> entries, Guid? id)
        => id is { } parent && entries.FindFolder(parent) is { } folder
            ? string.Join(" / ", entries.Lineage(folder).Reverse().Select(item => item.Name)) : "根目录";

    internal static ConnectionEntry Duplicate(List<ConnectionEntry> entries, Guid id)
    {
        var index = entries.FindIndex(entry => entry.Id == id);
        if (index < 0)
            throw new InvalidOperationException("所选连接或目录已从连接文件中移除。");

        var source = entries[index];
        var children = entries.ToLookup(entry => entry.Parent);
        var siblingNames = children[source.Parent].Select(entry => entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = $"{source.Name}（副本）";
        for (var number = 2; siblingNames.Contains(name); number++)
            name = $"{source.Name}（副本 {number}）";

        var copies = new List<ConnectionEntry>();
        var copy = source with { Id = Guid.NewGuid(), Name = name };
        void AddBranch(ConnectionEntry original, ConnectionEntry duplicate)
        {
            copies.Add(duplicate);
            foreach (var child in children[original.Id])
                AddBranch(child, child with { Id = Guid.NewGuid(), Parent = duplicate.Id });
        }

        AddBranch(source, copy);
        entries.InsertRange(index + 1, copies);
        return copy;
    }

    internal static void Validate(IReadOnlyList<ConnectionEntry>? entries)
    {
        if (entries is null)
            throw new InvalidDataException("连接文件缺少连接列表。");
        var nodes = new Dictionary<Guid, ConnectionEntry>();
        foreach (var entry in entries)
        {
            if (entry is null || entry.Name is null)
                throw new InvalidDataException("连接文件含有无效的连接或目录。");
            if (entry.Tags?.Any(tag => !ConnectionTag.IsValidName(tag.Name)) == true)
                throw new InvalidDataException("连接文件含有无效的标签名称。");
            if (entry.GatewayMode is { } mode && !Enum.IsDefined(mode))
                throw new InvalidDataException("连接文件含有无法识别的 RD Gateway 模式。");
            if (entry.GatewayAuthentication is { } authentication && !Enum.IsDefined(authentication))
                throw new InvalidDataException("连接文件含有无法识别的 RD Gateway 认证来源。");
            if (entry.RdpDisplay is { IsValid: false })
                throw new InvalidDataException("连接文件含有无法识别的 RDP 桌面尺寸。");
            if (entry.RdpLoadBalanceInfo is { } token && !RdpRoutingToken.IsValid(token))
                throw new InvalidDataException("连接文件含有无效的 RDP 负载均衡令牌。");
            if (entry.RdpServerAuthentication is { } serverAuthentication && !Enum.IsDefined(serverAuthentication))
                throw new InvalidDataException("连接文件含有无法识别的 RDP 服务器身份验证策略。");
            if (entry.RdpAudioPlayback is { } playback && !Enum.IsDefined(playback))
                throw new InvalidDataException("连接文件含有无法识别的 RDP 声音播放位置。");
            if (entry.RdpAudioQuality is { } quality && !Enum.IsDefined(quality))
                throw new InvalidDataException("连接文件含有无法识别的 RDP 播放音质。");
            if (entry.RdpPerformance.ColorDepth is { } depth && !RdpPerformance.SupportsColorDepth(depth))
                throw new InvalidDataException("连接文件含有无法识别的 RDP 颜色深度。");
            if (entry.RdpIdleMinutes is < 0 or > RdpIdleTimeout.MaxMinutes)
                throw new InvalidDataException("连接文件含有无效的 RDP 空闲断开时间。");
            if (entry.RedirectDriveLetters is { } letters && (entry.RedirectDrives.HasValue || RdpDriveSelection.Normalize(letters) is null))
                throw new InvalidDataException("连接文件含有无效的 RDP 驱动器重定向盘符。");
            if (!nodes.TryAdd(entry.Id, entry))
                throw new InvalidDataException("连接文件含有重复 ID。");
        }

        var depths = new Dictionary<Guid, int>();
        var chain = new List<Guid>();
        foreach (var entry in entries)
        {
            if (depths.ContainsKey(entry.Id))
                continue;
            chain.Clear();
            var current = entry;
            int depth;
            while (!depths.TryGetValue(current.Id, out depth))
            {
                if (chain.Contains(current.Id))
                    throw new InvalidDataException("连接目录存在循环。");
                if (chain.Count == MaxDepth)
                    throw new InvalidDataException("连接目录层级超过上限。");
                chain.Add(current.Id);
                if (current.Parent is not { } parent)
                    break;
                if (!nodes.TryGetValue(parent, out current!) || !current.Folder)
                    throw new InvalidDataException("连接文件引用了无效的父目录。");
            }
            if (depth + chain.Count > MaxDepth)
                throw new InvalidDataException("连接目录层级超过上限。");
            for (int i = chain.Count - 1; i >= 0; i--)
                depths.Add(chain[i], ++depth);
        }
    }
}
