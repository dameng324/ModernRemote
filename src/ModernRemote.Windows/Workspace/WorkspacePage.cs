using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly Window _window;
    private readonly bool _preview;
    private readonly ConnectionStore _store;
    private readonly ICredentials _credentials;
    private readonly State<int> _revision = new(0);
    private readonly List<OpenSession> _sessions = [];
    private readonly HashSet<Guid> _collapsed = [];
    private WorkspaceData _data;
    private Guid? _selected;
    private Guid? _active;
    private ConnectionDraft? _draft;
    private string _search = "";
    private string _quick = "";
    private bool _quickSsh;
    private bool _quickDialog;
    private bool _full;
    private WindowState _beforeFullScreen;
    private bool _closed;
    private string _notice = "";
    private string? _fileAction;
    private string _filePath = "";
    private string? _revealed;
    private DateTimeOffset _hidePassword;
    private string _putty;
    private bool _settings;

    internal WorkspacePage(Window window, bool preview)
    {
        _window = window;
        _preview = preview;
        _store = new(Environment.GetEnvironmentVariable("MODERNREMOTE_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernRemote"));
        _credentials = new WindowsCredentials(() => Owner);
        _putty = "";
        if (preview)
        {
            var group = new ConnectionEntry(Guid.NewGuid(), null, true, "开发环境");
            _data = new([group,
                new(Guid.NewGuid(), group.Id, false, "Windows 工作站") { Protocol = "RDP", Host = "desktop.example.test" },
                new(Guid.NewGuid(), group.Id, false, "部署服务器") { Protocol = "SSH", Host = "ssh.example.test", User = "deploy" }]);
            return;
        }

        try
        {
            _data = _store.Load(out var recovered);
            if (recovered)
                _notice = "已从上一份本地备份加载。下次保存时会保留损坏的原文件。";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _data = new([]);
            var recovery = Path.Combine(Path.GetTempPath(), $"ModernRemote-recovery-{Guid.NewGuid():N}");
            _notice = $"连接文件读取失败。{e.Message} 本次修改会保存到 {recovery}。";
            _store = new(recovery);
        }
        _putty = Environment.GetEnvironmentVariable("MODERNREMOTE_PUTTYNG") ?? _data.PuttyPath ?? "";
    }

    private nint Owner => _window.TryGetPlatformHandle()?.Handle ?? 0;
    private OpenSession? Active => _sessions.FirstOrDefault(session => session.Id == _active);
    private bool DialogOpen => _draft is not null || _fileAction is not null || _settings || _quickDialog;
    private void Refresh() => _revision.Value++;
    internal void WindowChanged() => Refresh();

    private void Perform(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or IOException or InvalidDataException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Xml.XmlException)
        {
            _notice = e.Message;
        }
        Refresh();
    }

    private void Commit(WorkspaceData data)
    {
        if (_preview)
            EntryLookup.Validate(data.Entries);
        else
            _store.Save(data);
        _data = data;
    }

    private void Add(bool folder)
    {
        var selected = _data.Entries.Find(entry => entry.Id == _selected);
        _draft = new(new(Guid.NewGuid(), selected?.Folder == true ? selected.Id : selected?.Parent, folder, ""));
        _notice = "";
    }

    private void Select(ConnectionEntry entry)
    {
        _selected = entry.Id;
        if (entry.Folder && !_collapsed.Add(entry.Id))
            _collapsed.Remove(entry.Id);
    }

    private void Edit(ConnectionEntry entry)
    {
        _selected = entry.Id;
        _draft = new(entry);
        _revealed = null;
        _notice = "";
    }

    private void ChooseParent(ConnectionDraft draft, Guid? id)
    {
        draft.Parent = id;
        draft.ChoosingParent = false;
        _revealed = null;
    }

    private void CloseDialog()
    {
        _draft = null;
        _fileAction = null;
        _settings = false;
        _quickDialog = false;
        _revealed = null;
    }

    private void SaveDraft()
    {
        var draft = _draft!;
        var entry = draft.Create();
        var entries = _data.Entries.ToList();
        var index = entries.FindIndex(item => item.Id == entry.Id);
        Guid? created = null;
        if (draft.Password.Length > 0 && !_preview)
        {
            created = Guid.NewGuid();
            _credentials.Save(created.Value, draft.Password);
            entry = entry with { Credential = created, RequiresPassword = false, IgnoreInheritedPassword = false };
        }
        if (index >= 0) entries[index] = entry;
        else entries.Add(entry);
        try { Commit(_data with { Entries = entries }); }
        catch
        {
            if (created is { } id)
                TryDeleteUnusedCredential(id);
            throw;
        }
        var cleaned = _preview || draft.Entry.Credential is not { } old || old == entry.Credential || TryDeleteUnusedCredential(old);
        foreach (var folder in _data.Entries.Lineage(entry).Skip(1))
            _collapsed.Remove(folder.Id);
        _selected = entry.Id;
        CloseDialog();
        _notice = cleaned ? "已保存连接。" : "已保存连接。无法清理原凭据，请检查 Windows 凭据管理器。";
    }

    private void DeleteDraft()
    {
        var entry = _draft!.Entry;
        if (_data.Entries.Exists(item => item.Parent == entry.Id))
            throw new InvalidOperationException("请先移走目录中的连接。");
        Commit(_data with { Entries = _data.Entries.Where(item => item.Id != entry.Id).ToList() });
        var cleaned = _preview || entry.Credential is not { } credential || TryDeleteUnusedCredential(credential);
        _selected = null;
        CloseDialog();
        _notice = cleaned ? "已删除。" : "已删除连接。无法清理原凭据，请检查 Windows 凭据管理器。";
    }

    private bool TryDeleteUnusedCredential(Guid id)
    {
        if (_data.Entries.Exists(entry => entry.Credential == id))
            return true;
        try { _credentials.Delete(id); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private async Task RevealAsync(bool copy)
    {
        var draft = _draft;
        if (draft is null)
            return;
        var id = ConnectionStore.Resolve(draft.Preview(), _data.Entries).Credential;
        if (id is null || _preview)
            return;
        _revealed = null;
        Refresh();
        try
        {
            var verified = await _credentials.VerifyAsync(copy ? "复制远程连接密码" : "查看远程连接密码");
            OnUi(() =>
            {
                if (_closed || _draft != draft || ConnectionStore.Resolve(draft.Preview(), _data.Entries).Credential != id)
                    return;
                Perform(() =>
                {
                    if (!verified)
                    {
                        _notice = "Windows Hello 未确认身份。";
                        return;
                    }
                    var value = _credentials.Read(id.Value) ?? throw new InvalidOperationException("凭据已不存在，请重新输入密码。");
                    if (copy)
                        _credentials.Copy(value);
                    else
                    {
                        _revealed = value;
                        _hidePassword = DateTimeOffset.UtcNow.AddSeconds(15);
                    }
                    _notice = copy ? "密码已复制。" : "密码将在 15 秒后隐藏。";
                });
            });
        }
        catch (Exception)
        {
            OnUi(() =>
            {
                if (!_closed && _draft == draft)
                {
                    _notice = "无法完成 Windows Hello 验证。";
                    Refresh();
                }
            });
        }
    }

    private void OnUi(Action action)
    {
        if (__NeedsStateMarshal(out var dispatcher) && dispatcher is not null)
            dispatcher.Post(action);
        else
            action();
    }

    private async Task ChooseFileAsync()
    {
        var action = _fileAction;
        var storage = _window.Platform.Files;
        if (action is null || !storage.IsSupported)
            return;
        try
        {
            var import = action == "导入";
            var fileType = new FilePickerFileType(import ? "连接文件" : "ModernRemote 连接文件");
            foreach (var pattern in import ? new[] { "*.xml", "*.csv", "*.json" } : new[] { "*.json" })
                fileType.Patterns.Add(pattern);
            var options = new FilePickerOptions { Title = action + "连接", SuggestedFileName = import ? null : "connections.json" };
            options.FileTypes.Add(fileType);
            var file = import ? await storage.OpenFileAsync(options) : await storage.SaveFileAsync(options);
            OnUi(() =>
            {
                if (!_closed && _fileAction == action && file is { Path.Length: > 0 })
                {
                    _filePath = file.Path;
                    Refresh();
                }
            });
        }
        catch (Exception)
        {
            OnUi(() => { _notice = "无法打开文件选择器。请直接输入文件路径。"; Refresh(); });
        }
    }

    private void RunFileAction()
    {
        if (_fileAction == "导入")
        {
            var path = _filePath.Trim();
            var ids = _data.Entries.Select(item => item.Id);
            if (string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            {
                ImportCsv(path, ids);
                CloseDialog();
                return;
            }
            var imported = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
                ? ConnectionImport.ReadModern(path, ids) : ConnectionImport.Read(path, ids);
            Commit(_data with { Entries = [.. _data.Entries, .. imported] });
            _notice = ImportStatus(imported, 0);
        }
        else
        {
            ConnectionStore.Write(_filePath.Trim(), _data);
            _notice = "已导出连接配置。";
        }
        CloseDialog();
    }

    private void ImportCsv(string path, IEnumerable<Guid> ids)
    {
        List<CsvConnection> imported;
        try { imported = ConnectionCsv.Read(path, ids); }
        catch (Microsoft.VisualBasic.FileIO.MalformedLineException)
        {
            throw new InvalidDataException("CSV 中有无法读取的行。请从 mRemoteNG 重新导出。");
        }
        var stored = new List<Guid>();
        var items = new List<ConnectionEntry>();
        try
        {
            foreach (var row in imported)
            {
                if (row.Password is null)
                {
                    items.Add(row.Entry);
                    continue;
                }
                if (_preview)
                {
                    items.Add(row.Entry with { RequiresPassword = true });
                    continue;
                }
                var id = Guid.NewGuid();
                try { _credentials.Save(id, row.Password); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException)
                {
                    items.Add(row.Entry with { RequiresPassword = true });
                    continue;
                }
                stored.Add(id);
                items.Add(row.Entry with { Credential = id });
            }
            Commit(_data with { Entries = [.. _data.Entries, .. items] });
        }
        catch
        {
            foreach (var id in stored)
                TryDeleteUnusedCredential(id);
            throw;
        }
        _notice = ImportStatus(items, stored.Count);
    }

    private string ImportStatus(IReadOnlyList<ConnectionEntry> entries, int migratedPasswords)
    {
        var status = $"导入 {entries.Count} 项。";
        if (migratedPasswords != 0)
            status += $"已迁移 {migratedPasswords} 个密码。";
        var missingPasswords = entries.Count(item => item.RequiresPassword);
        if (missingPasswords != 0)
            status += $"{missingPasswords} 项需要重新输入密码。";
        var unsupported = entries.Count(item => !item.Folder && !ConnectionTarget.Supports(ConnectionStore.Resolve(item, _data.Entries).Protocol));
        if (unsupported != 0)
            status += $"已保留 {unsupported} 项其他协议的配置。";
        return status;
    }

    private void QuickConnect()
    {
        var protocol = _quickSsh ? "SSH" : "RDP";
        if (!Uri.TryCreate($"{protocol.ToLowerInvariant()}://{_quick.Trim()}", UriKind.Absolute, out var endpoint)
            || endpoint.Host.Length == 0 || endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0
            || endpoint.UserInfo.Contains(':'))
            throw new ArgumentException("请输入主机名或地址，可以附加端口。IPv6 地址请使用方括号。");
        Connect(new(endpoint.Host, protocol, endpoint.DnsSafeHost,
            endpoint.Port > 0 ? endpoint.Port : ConnectionTarget.DefaultPort(protocol), Uri.UnescapeDataString(endpoint.UserInfo)));
        _quick = "";
        CloseDialog();
    }

    private void Connect(ConnectionTarget target, Guid? entryId = null)
    {
        var session = CreateSession(target);
        var tab = new OpenSession(Guid.NewGuid(), session, entryId);
        _sessions.Add(tab);
        _active = tab.Id;
        _notice = "";
    }

    private RemoteSession CreateSession(ConnectionTarget target)
    {
        if (!ConnectionTarget.Supports(target.Protocol))
            throw new ArgumentException($"当前版本尚未接入 {target.Protocol}。");
        if (target.Host.Length == 0 || target.Host.StartsWith('-') || target.Host.Any(char.IsWhiteSpace))
            throw new ArgumentException("请输入有效的主机地址。");
        if (_preview)
        {
            var preview = new PreviewSession(target);
            preview.Tick();
            return preview;
        }
        string? password = null;
        if (target.Credential is { } id)
            password = _credentials.Read(id) ?? throw new InvalidOperationException("保存的凭据已不存在，请在连接属性中重新输入密码。");
        if (password is null && target.RequiresPassword)
            throw new InvalidOperationException("请在连接属性中重新输入密码。");
        return target.Protocol == "SSH" ? new SshSession(Owner, target, password, ResolvePutty()) : new RdpSession(Owner, target, password);
    }

    private string ResolvePutty()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "PuTTYNG.exe");
        var path = _putty.Length != 0 ? _putty : local;
        return File.Exists(path) ? Path.GetFullPath(path) : throw new FileNotFoundException("请在设置中指定 PuTTYNG.exe，或将它放在 ModernRemote.exe 同目录。");
    }

    private void CloseTab(OpenSession tab)
    {
        var index = _sessions.IndexOf(tab);
        if (index < 0)
            return;
        _sessions.RemoveAt(index);
        if (_active == tab.Id)
            _active = _sessions.Count == 0 ? null : _sessions[Math.Min(index, _sessions.Count - 1)].Id;
        tab.Session.Dispose();
        if (_sessions.Count == 0 && _full)
            ToggleFullScreen();
    }

    internal void Tick()
    {
        if (_closed)
            return;
        var changed = false;
        foreach (var tab in _sessions.ToArray())
        {
            var session = tab.Session;
            var old = (session.Phase, session.Handle);
            session.Tick();
            changed |= old != (session.Phase, session.Handle);
        }
        if (_revealed is not null && DateTimeOffset.UtcNow >= _hidePassword)
        {
            _revealed = null;
            changed = true;
        }
        if (changed)
            Refresh();
    }

    internal void Shutdown()
    {
        _closed = true;
        foreach (var tab in _sessions)
            tab.Session.Dispose();
        _sessions.Clear();
        CloseDialog();
    }

    private sealed record OpenSession(Guid Id, RemoteSession Session, Guid? EntryId);

    private enum PasswordChoice { Original, Inherit, Ignore }

    private sealed class ConnectionDraft(ConnectionEntry entry)
    {
        internal ConnectionEntry Entry { get; } = entry;
        internal Guid? Parent = entry.Parent;
        internal string Name = entry.Name, Port = entry.Port?.ToString() ?? "", Password = "";
        internal string? Protocol = entry.Protocol, Host = entry.Host, User = entry.User, Domain = entry.Domain,
            Gateway = entry.Gateway, SshHostKey = entry.SshHostKey;
        internal bool? Clipboard = entry.RedirectClipboard, Drives = entry.RedirectDrives;
        internal bool Advanced, ChoosingParent;
        internal PasswordChoice PasswordSource;

        internal ConnectionEntry Create()
        {
            if (string.IsNullOrWhiteSpace(Name))
                throw new ArgumentException("请输入名称。");
            if (Port.Length != 0 && ParsePort() is null)
                throw new ArgumentException("端口必须为 1 到 65535。");
            return Preview();
        }

        internal ConnectionEntry Preview() => Entry with
            {
                Name = Name.Trim(), Parent = Parent, Protocol = Protocol, Host = Host?.Trim(), Port = ParsePort(),
                User = User?.Trim(), Domain = Domain?.Trim(), Gateway = Gateway?.Trim(), SshHostKey = SshHostKey?.Trim(), RedirectClipboard = Clipboard,
                RedirectDrives = Drives, Credential = PasswordSource == PasswordChoice.Original ? Entry.Credential : null,
                RequiresPassword = PasswordSource == PasswordChoice.Original && Entry.RequiresPassword,
                IgnoreInheritedPassword = PasswordSource == PasswordChoice.Ignore || PasswordSource == PasswordChoice.Original && Entry.IgnoreInheritedPassword,
            };

        private int? ParsePort() => int.TryParse(Port, out var number) && number is > 0 and <= 65535 ? number : null;
    }
}
