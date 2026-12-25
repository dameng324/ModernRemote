using Microsoft.VisualBasic.FileIO;

namespace ModernRemote.Storage;

internal sealed record ImportedConnection(ConnectionEntry Entry, string? Password, string? GatewayPassword);

internal static class ConnectionCsv
{
    internal static List<ImportedConnection> Read(string path, IEnumerable<Guid> existing, ImportDiagnostics? diagnostics = null)
    {
        using var source = File.OpenRead(path);
        if (source.Length > 16_000_000)
            throw new InvalidDataException("CSV 文件超过 16 MB。");
        using var csv = new TextFieldParser(source) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        csv.SetDelimiters(";");
        var headers = ReadFields(csv) ?? throw new InvalidDataException("CSV 文件为空。");
        var columnCount = headers.Length > 0 && headers[^1].Length == 0 ? headers.Length - 1 : headers.Length;
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < columnCount; index++)
        {
            var name = headers[index].Trim();
            if (name.Length > 0 && !columns.TryAdd(name, index))
                throw new InvalidDataException($"CSV 表头第 {index + 1} 列与前面的列重名。");
        }
        if (!new[] { "Name", "Id", "Parent", "NodeType", "Hostname", "Protocol" }.All(columns.ContainsKey))
            throw new InvalidDataException("请选择 mRemoteNG 格式的 CSV 导出文件。");
        if (!columns.ContainsKey("SoundQuality") && (columns.ContainsKey("RedirectSound") || columns.ContainsKey("InheritSoundQuality")))
            diagnostics?.Add("CSV 未导出 RDP 播放音质，可从原 XML 导入或在属性中设置");
        if ((!columns.ContainsKey("RDPMinutesToIdleTimeout") && (columns.ContainsKey("RDPAuthenticationLevel") || columns.ContainsKey("InheritRDPMinutesToIdleTimeout")))
            || (!columns.ContainsKey("RDPAlertIdleTimeout") && columns.ContainsKey("InheritRDPAlertIdleTimeout")))
            diagnostics?.Add("CSV 缺少 RDP 空闲断开设置，可从原 XML 导入或在属性中设置");

        var used = existing.ToHashSet();
        var map = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(ImportedConnection Item, string? Parent)>();
        while (!csv.EndOfData)
        {
            var line = csv.LineNumber;
            var fields = ReadFields(csv) ?? [];
            if (fields.Length == 0 || fields.All(string.IsNullOrWhiteSpace))
                continue;
            // mRemoteNG 1.76.20 adds a trailing delimiter to every row, even when the inheritance header has none.
            if (fields.Length != columnCount && (fields.Length != columnCount + 1 || fields[^1].Length != 0))
                throw new InvalidDataException($"CSV 第 {line} 行的列数与表头不一致。请检查或重新导出该文件。");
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
            {
                diagnostics?.Add("已跳过无法识别的节点类型");
                continue;
            }
            var protocol = Value("Protocol")?.ToUpperInvariant();
            var password = Value("Password");
            var gatewayPassword = Value("RDGatewayPassword");
            var gatewayAuth = ConnectionImport.ReadGatewayAuthentication(Value("RDGatewayUseConnectionCredentials"), diagnostics);
            diagnostics?.CheckFields(Value);
            var entry = new ConnectionEntry(id, null, folder, Value("Name") ?? "未命名")
            {
                Description = Value("Description"),
                UserField = Value("UserField"),
                Protocol = protocol == "SSH2" ? "SSH" : protocol,
                Host = Value("Hostname"),
                Port = ConnectionImport.ReadPort(Value("Port"), diagnostics),
                User = Value("Username"),
                PuttySession = ConnectionImport.ReadPuttySession(Value("PuttySession")),
                Domain = Value("Domain"),
                RdpDisplay = ConnectionImport.ReadRdpDisplay(Value("Resolution"), diagnostics),
                RdpAutomaticResize = ParseBoolean(Value("AutomaticResize")),
                RdpAdminSession = ConnectionImport.ReadRdpAdminSession(Get),
                RdpLoadBalanceInfo = ConnectionImport.ReadRdpLoadBalanceInfo(Value("LoadBalanceInfo"), diagnostics),
                RdpServerAuthentication = ConnectionImport.ReadRdpServerAuthentication(Value("RDPAuthenticationLevel"), diagnostics),
                RdpAudioPlayback = ConnectionImport.ReadRdpAudioPlayback(Value("RedirectSound"), diagnostics),
                RdpAudioQuality = ConnectionImport.ReadRdpAudioQuality(Value("SoundQuality"), diagnostics),
                RdpIdleMinutes = ConnectionImport.ReadRdpIdleMinutes(Value("RDPMinutesToIdleTimeout"), diagnostics),
                RdpAlertOnIdle = ConnectionImport.ReadRdpIdleAlert(Value("RDPAlertIdleTimeout"), diagnostics),
                RdpPerformance = ConnectionImport.ReadRdpPerformance(Value, diagnostics),
                Gateway = Value("RDGatewayHostname")?.Trim(),
                GatewayMode = ConnectionImport.ReadGatewayMode(Value("RDGatewayUsageMethod"), diagnostics),
                GatewayAuthentication = gatewayAuth,
                GatewayUser = Value("RDGatewayUsername"),
                GatewayDomain = Value("RDGatewayDomain"),
                IgnoreInheritedGatewayPassword = gatewayPassword == "",
                RedirectClipboard = ParseBoolean(Value("RedirectClipboard")),
                RedirectDrives = ParseBoolean(Value("RedirectDiskDrives")),
                RedirectPrinters = ParseBoolean(Value("RedirectPrinters")),
                RedirectPorts = ParseBoolean(Value("RedirectPorts")),
                RedirectSmartCards = ParseBoolean(Value("RedirectSmartCards")),
                RedirectKeys = ParseBoolean(Value("RedirectKeys")),
                IgnoreInheritedPassword = password == "",
            };
            rows.Add((new(entry, string.IsNullOrEmpty(password) ? null : password,
                ConnectionImport.UsesIndependentGatewayPassword(gatewayAuth) && !string.IsNullOrEmpty(gatewayPassword) ? gatewayPassword : null), Get("Parent")));
        }
        if (rows.Count == 0)
            throw new InvalidDataException("CSV 没有可导入的连接或目录。");
        var folderIds = rows.Where(row => row.Item.Entry.Folder).Select(row => row.Item.Entry.Id).ToHashSet();
        var result = new List<ImportedConnection>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Parent is { Length: > 0 } parent && map.TryGetValue(parent, out var id))
            {
                if (folderIds.Contains(id))
                {
                    result.Add(row.Item with { Entry = row.Item.Entry with { Parent = id } });
                    continue;
                }
                diagnostics?.Add("父节点无法作为目录，已放到根目录");
            }
            // mRemoteNG omits the root node, and an export can start at any folder or individual connection.
            result.Add(row.Item);
        }
        return result;
    }

    private static string[]? ReadFields(TextFieldParser csv)
    {
        try { return csv.ReadFields(); }
        catch (MalformedLineException error)
        {
            throw new InvalidDataException($"CSV 第 {error.LineNumber} 行无法解析。请检查引号或重新导出该文件。");
        }
    }

    private static bool IsTrue(string? value) => ParseBoolean(value) == true;
    private static bool? ParseBoolean(string? value) => bool.TryParse(value, out var result) ? result : null;
}
