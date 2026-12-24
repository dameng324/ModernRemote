using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace ModernRemote.Storage;

internal sealed record ConnectionEntry(Guid Id, Guid? Parent, bool Folder, string Name)
{
    public string? Protocol { get; init; }
    public string? Host { get; init; }
    public int? Port { get; init; }
    public string? User { get; init; }
    public string? Domain { get; init; }
    public string? Gateway { get; init; }
    public string? SshHostKey { get; init; }
    public bool? RedirectClipboard { get; init; }
    public bool? RedirectDrives { get; init; }
    public Guid? Credential { get; init; }
    public bool RequiresPassword { get; init; }
}

internal sealed record ConnectionTarget(string Name, string Protocol, string Host, int Port, string User = "",
    string Domain = "", string Gateway = "", bool RedirectClipboard = true, bool RedirectDrives = false,
    Guid? Credential = null, bool RequiresPassword = false, string? SshHostKey = null)
{
    internal static int DefaultPort(string protocol) => protocol == "SSH" ? 22 : 3389;
    internal static bool Supports(string protocol) => protocol is "RDP" or "SSH";
}

internal sealed record WorkspaceData(List<ConnectionEntry> Entries, bool Dark = true, int SidebarWidth = 270, string? PuttyPath = null);

[JsonSerializable(typeof(WorkspaceData))]
internal sealed partial class WorkspaceJson : JsonSerializerContext;

internal sealed class ConnectionStore(string directory)
{
    private readonly string _path = Path.Combine(directory, "connections.json");

    internal WorkspaceData Load()
    {
        if (!File.Exists(_path))
            return new([]);
        return Read(_path);
    }

    internal static WorkspaceData Read(string path)
    {
        using var file = File.OpenRead(path);
        var data = JsonSerializer.Deserialize(file, WorkspaceJson.Default.WorkspaceData)
            ?? throw new InvalidDataException("连接文件为空。");
        if (data.Entries.Select(entry => entry.Id).Distinct().Count() != data.Entries.Count)
            throw new InvalidDataException("连接文件含有重复 ID。");
        return data;
    }

    internal void Save(WorkspaceData data) => Write(_path, data);

    internal static void Write(string path, WorkspaceData data)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, data, WorkspaceJson.Default.WorkspaceData);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal static ConnectionTarget Resolve(ConnectionEntry entry, IReadOnlyList<ConnectionEntry> entries)
    {
        var chain = new List<ConnectionEntry>();
        var visited = new HashSet<Guid>();
        for (ConnectionEntry? item = entry; item is not null && visited.Add(item.Id);)
        {
            chain.Add(item);
            item = item.Parent is { } parent ? entries.FindFolder(parent) : null;
        }
        var protocol = chain.Select(item => item.Protocol).FirstOrDefault(value => value is not null) ?? "RDP";
        var credential = chain.FirstOrDefault(item => item.Credential is not null || item.RequiresPassword);
        return new(entry.Name, protocol,
            chain.Select(item => item.Host).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.Port).FirstOrDefault(value => value.HasValue) ?? ConnectionTarget.DefaultPort(protocol),
            chain.Select(item => item.User).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.Domain).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.Gateway).FirstOrDefault(value => value is not null) ?? "",
            chain.Select(item => item.RedirectClipboard).FirstOrDefault(value => value.HasValue) ?? true,
            chain.Select(item => item.RedirectDrives).FirstOrDefault(value => value.HasValue) ?? false,
            credential?.Credential, credential?.RequiresPassword ?? false,
            chain.Select(item => item.SshHostKey).FirstOrDefault(value => value is not null));
    }
}

internal static class ConnectionImport
{
    internal static List<ConnectionEntry> ReadModern(string path, IEnumerable<Guid> existing)
    {
        var entries = ConnectionStore.Read(path).Entries;
        var used = existing.ToHashSet();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var entry in entries)
        {
            var id = entry.Id;
            while (!used.Add(id))
                id = Guid.NewGuid();
            ids.Add(entry.Id, id);
        }
        return entries.Select(entry => entry with
        {
            Id = ids[entry.Id],
            Parent = entry.Parent is { } parent && ids.TryGetValue(parent, out var mapped) ? mapped : null,
            Credential = null,
            RequiresPassword = entry.Credential.HasValue || entry.RequiresPassword,
        }).ToList();
    }

    internal static List<ConnectionEntry> Read(string path, IEnumerable<Guid> existing)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16_000_000 });
        var root = XDocument.Load(reader).Root;
        if (root?.Name.LocalName != "Connections")
            throw new InvalidDataException("请选择可读取的 mRemoteNG 连接 XML。");
        var result = new List<ConnectionEntry>();
        var ids = existing.ToHashSet();
        ReadNodes(root, null, result, ids, 0);
        if (result.Count == 0)
            throw new InvalidDataException("文件没有可读的连接。请确认源文件已在 mRemoteNG 中正常解锁或导出。");
        return result;
    }

    private static void ReadNodes(XElement container, Guid? parent, List<ConnectionEntry> result, HashSet<Guid> ids, int depth)
    {
        if (depth >= 128)
            throw new InvalidDataException("连接目录层级超过上限。");
        foreach (var node in container.Elements().Where(node => node.Name.LocalName == "Node"))
        {
            var id = Guid.TryParse((string?)node.Attribute("Id") ?? (string?)node.Attribute("ConstantID"), out var parsed) ? parsed : Guid.NewGuid();
            while (!ids.Add(id))
                id = Guid.NewGuid();
            var folder = string.Equals((string?)node.Attribute("Type"), "Container", StringComparison.OrdinalIgnoreCase);
            var protocol = ReadValue(node, "Protocol")?.ToUpperInvariant();
            if (protocol == "SSH2")
                protocol = "SSH";
            result.Add(new(id, parent, folder, (string?)node.Attribute("Name") ?? "未命名")
            {
                Protocol = protocol,
                Host = ReadValue(node, "Hostname"),
                Port = int.TryParse(ReadValue(node, "Port"), out var port) && port is > 0 and <= 65535 ? port : null,
                User = ReadValue(node, "Username"),
                Domain = ReadValue(node, "Domain"),
                Gateway = Gateway(ReadValue(node, "RDGatewayHostname"), ReadValue(node, "RDGatewayUsageMethod")),
                RedirectClipboard = ReadFlag(node, "RedirectClipboard"),
                RedirectDrives = ReadFlag(node, "RedirectDiskDrives"),
                RequiresPassword = !string.IsNullOrEmpty(ReadValue(node, "Password")),
            });
            if (folder)
                ReadNodes(node, id, result, ids, depth + 1);
        }
    }

    private static string? ReadValue(XElement node, string name)
        => bool.TryParse((string?)node.Attribute("Inherit" + name), out var inherit) && inherit ? null : (string?)node.Attribute(name);

    private static bool? ReadFlag(XElement node, string name)
        => bool.TryParse(ReadValue(node, name), out var enabled) ? enabled : null;

    internal static string? Gateway(string? host, string? usage)
        => string.Equals(usage, "Never", StringComparison.OrdinalIgnoreCase) ? "" : host;
}

internal static class EntryLookup
{
    internal static ConnectionEntry? FindFolder(this IReadOnlyList<ConnectionEntry> entries, Guid id)
        => entries.FirstOrDefault(entry => entry.Folder && entry.Id == id);
}
