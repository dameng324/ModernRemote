using Microsoft.VisualBasic.FileIO;

namespace ModernRemote.Storage;

internal sealed record CsvConnection(ConnectionEntry Entry, string? Password);

internal static class ConnectionCsv
{
    internal static List<CsvConnection> Read(string path, IEnumerable<Guid> existing)
    {
        using var source = File.OpenRead(path);
        if (source.Length > 16_000_000)
            throw new InvalidDataException("CSV 文件超过 16 MB。");
        using var csv = new TextFieldParser(source) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        csv.SetDelimiters(";");
        var headers = csv.ReadFields() ?? throw new InvalidDataException("CSV 文件为空。");
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < headers.Length; index++)
            columns.TryAdd(headers[index].Trim(), index);
        if (!new[] { "Name", "Id", "Parent", "NodeType", "Hostname", "Protocol" }.All(columns.ContainsKey))
            throw new InvalidDataException("请选择 mRemoteNG 格式的 CSV 导出文件。");

        var used = existing.ToHashSet();
        var map = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(CsvConnection Item, string? Parent)>();
        while (!csv.EndOfData)
        {
            var fields = csv.ReadFields() ?? [];
            if (fields.Length == 0 || fields.All(string.IsNullOrWhiteSpace))
                continue;
            if (fields.Length != headers.Length)
                throw new InvalidDataException("CSV 数据与列名数量不一致。请从受支持版本重新导出。");
            string? Get(string name) => columns.TryGetValue(name, out var index) ? fields[index] : null;
            string? Value(string name) => IsTrue(Get("Inherit" + name)) ? null : Get(name);
            var originalId = Get("Id")!;
            var id = Guid.TryParse(originalId, out var parsed) ? parsed : Guid.NewGuid();
            while (!used.Add(id)) id = Guid.NewGuid();
            if (originalId.Length != 0 && !map.TryAdd(originalId, id))
                throw new InvalidDataException("CSV 包含重复的连接 ID。");

            var type = Get("NodeType");
            var folder = string.Equals(type, "Container", StringComparison.OrdinalIgnoreCase);
            if (!folder && !string.Equals(type, "Connection", StringComparison.OrdinalIgnoreCase))
                continue;
            var protocol = Value("Protocol")?.ToUpperInvariant();
            var password = Value("Password");
            var entry = new ConnectionEntry(id, null, folder, Value("Name") ?? "未命名")
            {
                Protocol = protocol == "SSH2" ? "SSH" : protocol,
                Host = Value("Hostname"),
                Port = int.TryParse(Value("Port"), out var port) && port is > 0 and <= 65535 ? port : null,
                User = Value("Username"),
                Domain = Value("Domain"),
                Gateway = Value("RDGatewayHostname")?.Trim(),
                GatewayMode = ConnectionImport.ReadGatewayMode(Value("RDGatewayUsageMethod")),
                RedirectClipboard = ParseBoolean(Value("RedirectClipboard")),
                RedirectDrives = ParseBoolean(Value("RedirectDiskDrives")),
                RedirectPrinters = ParseBoolean(Value("RedirectPrinters")),
                RedirectPorts = ParseBoolean(Value("RedirectPorts")),
                RedirectSmartCards = ParseBoolean(Value("RedirectSmartCards")),
                RedirectKeys = ParseBoolean(Value("RedirectKeys")),
                IgnoreInheritedPassword = password == "",
            };
            rows.Add((new(entry, string.IsNullOrEmpty(password) ? null : password), Get("Parent")));
        }
        if (rows.Count == 0)
            throw new InvalidDataException("CSV 没有可导入的连接或目录。");
        var folderIds = rows.Where(row => row.Item.Entry.Folder).Select(row => row.Item.Entry.Id).ToHashSet();
        return rows.Select(row => row.Parent is { } parent && map.TryGetValue(parent, out var id) && folderIds.Contains(id)
            ? row.Item with { Entry = row.Item.Entry with { Parent = id } } : row.Item).ToList();
    }

    private static bool IsTrue(string? value) => ParseBoolean(value) == true;
    private static bool? ParseBoolean(string? value) => bool.TryParse(value, out var result) ? result : null;
}
