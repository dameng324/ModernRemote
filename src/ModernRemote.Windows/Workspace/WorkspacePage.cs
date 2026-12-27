using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private static readonly string InvalidRdpIdleMinutes = $"RDP 空闲断开时间须为 0 至 {RdpIdleTimeout.MaxMinutes} 分钟，0 表示关闭。";
    private const string InvalidRdpDriveLetters = "请输入要重定向的盘符，例如 D:、E:。";
    private readonly Window _window;
    private readonly bool _preview;
    private readonly ConnectionStore _store;
    private readonly ICredentials _credentials;
    private readonly State<int> _revision = new(0);
    private readonly List<OpenSession> _sessions = [];
    private WorkspaceData _data;
    private Guid? _selected;
    private Guid? _active;
    private ConnectionEntry? _deletion;
    private ConnectionDraft? _draft;
    private string _search = "";
    private string _quick = "";
    private string _quickTerminal = "";
    private string _quickDirectory = "";
    private string _quickProtocol = "RDP";
    private RdpPasswordPrompt? _rdpPrompt;
    private bool _launchImportedTerminal;
    private (string Name, string Detail)? _connectionFailure;
    private bool _quickDialog;
    private bool _full;
    private WindowState _beforeFullScreen;
    private bool _closed;
    private string _notice = "";
    private string? _fileAction;
    private string _importSource = "mremoteng";
    private string _filePath = "";
    private bool _plaintextExport;
    private CancellationTokenSource? _exportVerification;
    private ImportResult? _importResult;
    private bool _settings;

    internal WorkspacePage(Window window, bool preview)
    {
        _window = window;
        _preview = preview;
        _store = new(DataDirectory,
            independent: true, upgrade: TerminalMigration.Upgrade);
        _credentials = preview ? new PreviewCredentials() : new WindowsCredentials(() => Owner);
        if (preview)
        {
            var group = new ConnectionEntry(Guid.NewGuid(), null, true, "开发环境");
            _data = new([group,
                new(Guid.NewGuid(), group.Id, false, "Windows 工作站") { Protocol = "RDP", Host = "desktop.example.test" },
                new(Guid.NewGuid(), group.Id, false, "部署服务器") { Protocol = ConnectionTarget.TerminalProtocol, TerminalCommand = "ssh deploy@ssh.example.test" }]) { IndependentConnections = true };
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
            _data = new([]) { IndependentConnections = true };
            var recovery = Path.Combine(Path.GetTempPath(), $"ModernRemote-recovery-{Guid.NewGuid():N}");
            _notice = $"连接文件读取失败。{e.Message} 本次修改会保存到 {recovery}。";
            _store = new(recovery, independent: true);
        }
    }

    internal static string DataDirectory => Environment.GetEnvironmentVariable("MODERNREMOTE_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernRemote");

    internal WindowState? StateBeforeFullscreen => _full ? _beforeFullScreen : null;

    private nint Owner => _window.TryGetPlatformHandle()?.Handle ?? 0;
    private OpenSession? Active => _sessions.FirstOrDefault(session => session.Id == _active);
    private bool DialogOpen => _connectionFailure is not null || _rdpPrompt is not null || _draft is not null || _deletion is not null || _fileAction is not null || _importResult is not null || _settings || _quickDialog;
    internal bool SessionAuthenticationPending => _sessions.Any(tab => tab.Session.AuthenticationPending);
    private void Refresh() => _revision.Value++;
    internal void WindowChanged()
    {
        if (_window.WindowState == WindowState.Minimized)
            ConcealPassword();
        Refresh();
    }

    private void Perform(Action action)
    {
        try { action(); }
        catch (Exception e) when (IsWorkspaceError(e))
        {
            _notice = e.Message;
        }
        Refresh();
    }

    private static bool IsWorkspaceError(Exception error) => error is ArgumentException or FormatException or InvalidOperationException or IOException
        or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
        or System.Text.Json.JsonException or System.Xml.XmlException;

    private bool AttemptConnection(string name, Action action)
    {
        try { action(); return true; }
        catch (Exception error) when (IsWorkspaceError(error))
        {
            _notice = "";
            _connectionFailure = (name, error.Message);
            return false;
        }
    }

    private void DismissConnectionFailure()
    {
        _connectionFailure = null;
        if (!DialogOpen)
            ResetDialogPosition();
    }

    private void Commit(WorkspaceData data)
    {
        if (_preview)
            EntryLookup.Validate(data.Entries);
        else
            _store.Save(data, _data);
        _data = data;
    }

    private void Add(bool folder, Guid? parent = null)
    {
        ResetPasswordAccess();
        _draft = new(new(Guid.NewGuid(), parent, folder, ""));
        _notice = "";
    }

    private void Duplicate(Guid id)
    {
        ConnectionEntry copy;
        if (_preview)
        {
            var entries = _data.Entries.ToList();
            copy = EntryLookup.Duplicate(entries, id);
            Commit(_data with { Entries = entries });
        }
        else
        {
            (_data, copy) = _store.Duplicate(id);
        }
        SelectTreeItem(copy.Id);
        _notice = copy.Folder ? "已复制目录及其连接。" : "已复制连接。";
    }

    private void Select(ConnectionEntry entry)
    {
        SelectTreeItem(entry.Id);
        if (!entry.Folder || _search.Length != 0)
            return;

        var collapsed = !entry.Collapsed;
        if (!_preview)
        {
            _data = _store.SetFolderCollapsed(entry.Id, collapsed);
            return;
        }
        _data = _data with { Entries = _data.Entries.Select(item => item.Id == entry.Id ? item with { Collapsed = collapsed } : item).ToList() };
    }

    private void Edit(ConnectionEntry entry)
    {
        SelectTreeItem(entry.Id);
        _draft = new(entry);
        ResetPasswordAccess();
        _notice = "";
    }

    private void CloseDialog()
    {
        ResetDialogPosition();
        if (_rdpPrompt is { } login)
            login.Password = "";
        _rdpPrompt = null;
        _draft = null;
        _launchImportedTerminal = false;
        _deletion = null;
        _fileAction = null;
        if (_exportVerification is not null && _notice == VerificationPending)
            _notice = "";
        _exportVerification?.Cancel();
        _plaintextExport = false;
        _importResult = null;
        _settings = false;
        _quickDialog = false;
        ResetPasswordAccess();
    }

    private void SaveDraft()
    {
        var draft = _draft!;
        var entry = draft.Create();
        var launch = _launchImportedTerminal;
        if (launch)
            entry = entry with { TerminalReview = null };
        var entries = _data.Entries.ToList();
        var index = entries.FindIndex(item => item.Id == entry.Id);
        if (draft.RememberPassword && draft.Password.Length == 0)
            throw new ArgumentException("请输入要记住的新密码，或取消勾选。");
        if (draft.RememberGatewayPassword && draft.GatewayPassword.Length == 0)
            throw new ArgumentException("请输入要记住的网关密码，或取消勾选。");
        var created = new List<Guid>(2);
        Guid SavePassword(string password)
        {
            var id = Guid.NewGuid();
            created.Add(id);
            _credentials.Save(id, password);
            return id;
        }
        try
        {
            if (draft.RememberPassword)
                entry = entry with { Credential = SavePassword(draft.Password), RequiresPassword = false, IgnoreInheritedPassword = false };
            if (draft.RememberGatewayPassword)
                entry = entry with { GatewayCredential = SavePassword(draft.GatewayPassword), GatewayRequiresPassword = false, IgnoreInheritedGatewayPassword = false };
            if (index >= 0) entries[index] = entry;
            else entries.Add(entry);
            ExpandAncestors(entries, entry);
            Commit(_data with { Entries = entries });
        }
        catch
        {
            foreach (var id in created)
                TryDeleteUnusedCredential(id);
            throw;
        }
        var cleaned = TryDeleteUnusedCredentials(draft.Entry);
        SelectTreeItem(entry.Id);
        CloseDialog();
        _notice = cleaned ? "已保存连接。" : "已保存连接。无法清理原凭据，请检查 Windows 凭据管理器。";
        if (launch)
            Open(entry);
    }

    private static void ExpandAncestors(List<ConnectionEntry> entries, ConnectionEntry entry)
    {
        var collapsed = entries.Lineage(entry).Skip(1).Where(folder => folder.Collapsed).Select(folder => folder.Id).ToHashSet();
        if (collapsed.Count != 0)
            for (var i = 0; i < entries.Count; i++)
                if (collapsed.Contains(entries[i].Id))
                    entries[i] = entries[i] with { Collapsed = false };
    }

    private void RequestDelete(ConnectionEntry entry)
    {
        ResetPasswordAccess();
        _notice = "";
        _deletion = entry;
    }

    private void CancelDelete()
    {
        if (_draft is null)
            ResetDialogPosition();
        _deletion = null;
        _notice = "";
    }

    private void Delete(ConnectionEntry entry)
    {
        if (_data.Entries.Exists(item => item.Parent == entry.Id))
            throw new InvalidOperationException("请先移走目录中的连接或子目录。");
        Commit(_data with { Entries = _data.Entries.Where(item => item.Id != entry.Id).ToList() });
        var cleaned = TryDeleteUnusedCredentials(entry);
        _treeSelection.Remove(entry.Id);
        if (_selected == entry.Id)
            SelectTreeItem(_treeSelection.Count == 0 ? entry.Parent : _treeSelection.First());
        CloseDialog();
        _notice = cleaned ? "已删除。" : "已删除连接。无法清理原凭据，请检查 Windows 凭据管理器。";
    }

    private bool TryDeleteUnusedCredentials(ConnectionEntry entry)
    {
        var hostCleaned = entry.Credential is not { } host || TryDeleteUnusedCredential(host);
        var gatewayCleaned = entry.GatewayCredential is not { } gateway || gateway == entry.Credential || TryDeleteUnusedCredential(gateway);
        return hostCleaned && gatewayCleaned;
    }

    private bool TryDeleteUnusedCredential(Guid id)
    {
        if (_data.Entries.Exists(entry => entry.Credential == id || entry.GatewayCredential == id))
            return true;
        try { _credentials.Delete(id); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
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
            var source = _importSource;
            foreach (var pattern in import && source == "mremoteng" ? new[] { "*.xml", "*.csv" } : new[] { "*.json" })
                fileType.Patterns.Add(pattern);
            var options = new FilePickerOptions { Title = action + "连接", SuggestedFileName = import ? null : _plaintextExport ? "connections-with-passwords.json" : "connections.json" };
            options.FileTypes.Add(fileType);
            var file = import ? await storage.OpenFileAsync(options) : await storage.SaveFileAsync(options);
            OnUi(() =>
            {
                if (!_closed && _fileAction == action && (!import || _importSource == source) && file is { Path.Length: > 0 })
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
            if (_importSource == "terminal")
                ImportWindowsTerminal(_filePath.Trim());
            else
                ImportConnections(_filePath.Trim());
            return;
        }
        _store.Export(_filePath.Trim(), _data);
        _notice = "已导出连接配置。";
        CloseDialog();
    }

    private void ConfirmFileAction()
    {
        if (_exportVerification is not null)
            return;
        if (_fileAction == "导出" && _plaintextExport)
            _ = ExportPasswordsAsync();
        else
            Perform(RunFileAction);
    }

    private void TogglePlaintextExport()
    {
        _plaintextExport = !_plaintextExport;
        _notice = "";
    }

    private async Task ExportPasswordsAsync()
    {
        string? path = null;
        Perform(() => path = _store.ExportDestination(_filePath.Trim()));
        if (path is null)
            return;
        var request = new CancellationTokenSource();
        _exportVerification = request;
        _notice = HasRecentCredentialVerification ? "" : VerificationPending;
        Refresh();
        var (result, failure, fresh) = await RequestCredentialVerification("导出连接及明文密码", request.Token).ConfigureAwait(false);

        OnUi(() =>
        {
            var canceled = request.IsCancellationRequested;
            _exportVerification = null;
            request.Dispose();
            if (_closed)
                return;
            Perform(() =>
            {
                if (canceled || _fileAction != "导出" || !_plaintextExport)
                    return;
                if (result != CredentialVerification.Verified)
                {
                    _notice = failure ?? VerificationMessage(result);
                    return;
                }
                if (_window.WindowState == WindowState.Minimized)
                {
                    _notice = "请还原窗口，再操作一次。";
                    return;
                }
                RememberCredentialVerification(fresh);
                _store.ExportWithPasswords(path, _data, _credentials.Read);
                CloseDialog();
                _notice = "已导出连接及明文密码。";
            });
        });
    }

    private void ImportConnections(string path)
    {
        var ids = _data.Entries.Select(item => item.Id);
        var diagnostics = new ImportDiagnostics();
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (_importSource == "modernremote" && extension != ".json" || _importSource == "mremoteng" && extension is not (".xml" or ".csv"))
            throw new InvalidDataException("请选择与导入来源匹配的文件。");
        int migratedPasswords = 0;
        List<ConnectionEntry> entries;
        if (extension is ".csv" or ".json")
        {
            var independent = false;
            var imported = extension == ".csv" ? ConnectionCsv.Read(path, ids, diagnostics) : ConnectionImport.ReadModernWithPasswords(path, ids, out independent);
            (entries, migratedPasswords) = ImportSavedConnections(imported, independent);
        }
        else
        {
            entries = extension switch
            {
                ".xml" => ConnectionStore.Materialize(ConnectionImport.Read(path, ids, diagnostics)).Select(TerminalMigration.ReviewImport).ToList(),
                _ => throw new InvalidDataException("请选择 XML、CSV 或 JSON 连接文件。"),
            };
            Commit(_data with { Entries = [.. _data.Entries, .. entries] });
        }

        CloseDialog();
        var result = DescribeImport(entries, diagnostics, migratedPasswords);
        _notice = result.Summary;
        if (result.Details.Count != 0)
            _importResult = result;
    }

    private void ImportWindowsTerminal(string path)
    {
        var diagnostics = new ImportDiagnostics();
        var folder = new ConnectionEntry(Guid.NewGuid(), null, true, "Windows Terminal");
        for (var suffix = 2; _data.Entries.Exists(entry => entry.Parent is null && entry.Name.Equals(folder.Name, StringComparison.OrdinalIgnoreCase)); suffix++)
            folder = folder with { Name = $"Windows Terminal ({suffix})" };
        var entries = WindowsTerminalImport.Read(path, folder.Id, diagnostics);
        var details = diagnostics.Messages.ToList();
        if (entries.Count > 0)
        {
            Commit(_data with { Entries = [.. _data.Entries, folder, .. entries] });
            details.Insert(0, $"已放入「{folder.Name}」。这些连接首次启动时需要确认。");
        }
        else if (details.Count == 0)
            details.Add("文件中没有可导入的终端配置。");
        CloseDialog();
        _importResult = new($"导入 {entries.Count} 个终端配置。", details);
    }

    private (List<ConnectionEntry> Entries, int MigratedPasswords) ImportSavedConnections(List<ImportedConnection> imported, bool independent)
    {
        var stored = new List<Guid>();
        var items = new List<ConnectionEntry>();
        Guid? SaveImportedPassword(string password)
        {
            var id = Guid.NewGuid();
            try { _credentials.Save(id, password); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or ArgumentException) { return null; }
            stored.Add(id);
            return id;
        }
        try
        {
            foreach (var row in imported)
            {
                var entry = row.Entry;
                if (row.Password is { } password)
                {
                    var id = SaveImportedPassword(password);
                    entry = entry with { Credential = id, RequiresPassword = id is null };
                }
                if (row.GatewayPassword is { } gatewayPassword)
                {
                    var id = SaveImportedPassword(gatewayPassword);
                    entry = entry with { GatewayCredential = id, GatewayRequiresPassword = id is null };
                }
                items.Add(entry);
            }
            if (!independent)
                items = ConnectionStore.Materialize(items);
            items = items.Select(TerminalMigration.ReviewImport).ToList();
            Commit(_data with { Entries = [.. _data.Entries, .. items] });
        }
        catch
        {
            foreach (var id in stored)
                TryDeleteUnusedCredential(id);
            throw;
        }
        return (items, stored.Count);
    }

    private static ImportResult DescribeImport(IReadOnlyList<ConnectionEntry> entries, ImportDiagnostics diagnostics, int migratedPasswords)
    {
        var summary = $"导入 {entries.Count} 项。";
        if (migratedPasswords != 0)
            summary += $"已迁移 {migratedPasswords} 个密码。";
        var connections = entries.Where(entry => !entry.Folder).Select(ConnectionStore.ResolveDirect).ToList();
        var details = new List<string>();
        var needsPassword = connections.Where(target => target.RequiresPassword && target.Protocol == "RDP").ToList();
        if (needsPassword.Count != 0)
        {
            var names = string.Join("、", needsPassword.Take(4).Select(target => target.Name));
            if (needsPassword.Count > 4)
                names += "等";
            details.Add($"{needsPassword.Count} 个连接需要重新输入密码 · {names}");
        }
        var needsGatewayPassword = connections.Count(target => target.Protocol == "RDP" && target.GatewayMode != RdpGatewayMode.Never
            && target.GatewayAuthentication == RdpGatewayAuthentication.Separate && target.GatewayRequiresPassword);
        if (needsGatewayPassword != 0)
            details.Add($"{needsGatewayPassword} 个连接需要重新输入 RD Gateway 密码。");
        var firstLaunch = connections.Count(target => target.TerminalReview == TerminalMigration.Imported);
        if (firstLaunch > 0)
            details.Add($"{firstLaunch} 个终端连接首次启动时需要确认。");
        var reviews = connections.Where(target => target.IsTerminal && target.TerminalReview != TerminalMigration.Imported
            && (target.TerminalReview is not null || string.IsNullOrWhiteSpace(target.TerminalCommand))).ToList();
        foreach (var target in reviews.Take(8))
            details.Add($"{target.Name} · {TerminalMigration.ReviewMessage(target) ?? "请输入有效的终端启动命令。"}");
        if (reviews.Count > 8)
            details.Add($"另有 {reviews.Count - 8} 个终端配置待核对。");
        var legacyPasswords = connections.Count(target => target.IsTerminal && (target.Credential.HasValue || target.RequiresPassword));
        if (legacyPasswords > 0)
            details.Add($"{legacyPasswords} 个终端原有密码，请使用 SSH 密钥或在终端登录时输入密码。");
        var unsupported = connections.Where(target => !ConnectionTarget.Supports(target.Protocol)).ToList();
        if (unsupported.Count != 0)
        {
            var protocols = string.Join("、", unsupported.Select(target => target.Protocol).Distinct(StringComparer.Ordinal).Take(6));
            details.Add($"{unsupported.Count} 个连接需继续用 mRemoteNG 打开 · {protocols}");
        }
        details.AddRange(diagnostics.Messages);
        return new(summary, details);
    }

    private sealed record ImportResult(string Summary, List<string> Details);

    private void QuickConnect()
    {
        if (_quickProtocol == ConnectionTarget.TerminalProtocol)
        {
            var launch = TerminalLaunch.Parse(_quickTerminal, _quickDirectory);
            Connect(new(Path.GetFileNameWithoutExtension(launch.Program), ConnectionTarget.TerminalProtocol, "", 0)
            {
                TerminalCommand = _quickTerminal,
                TerminalWorkingDirectory = _quickDirectory,
            });
            _quickTerminal = _quickDirectory = "";
            CloseDialog();
            return;
        }
        if (!Uri.TryCreate($"remote://{_quick.Trim()}", UriKind.Absolute, out var endpoint)
            || endpoint.Host.Length == 0 || endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0
            || endpoint.UserInfo.Contains(':'))
            throw new ArgumentException("请输入主机名或地址，可以附加端口。IPv6 地址请使用方括号。");
        Connect(new(endpoint.Host, _quickProtocol, endpoint.DnsSafeHost,
            endpoint.Port > 0 ? endpoint.Port : ConnectionTarget.DefaultPort(_quickProtocol), Uri.UnescapeDataString(endpoint.UserInfo)));
        _quick = "";
        CloseDialog();
    }

    private void Connect(ConnectionTarget target, Guid? entryId = null) => AttemptConnection(target.Name, () =>
    {
        if (entryId is { } saved && _sessions.Find(tab => tab.EntryId == saved) is { } existing)
        {
            ActivateTab(existing);
            _notice = "";
            return;
        }
        if (PromptForRdpPassword(target, entryId, null, out var password))
            return;
        StartSession(target, entryId, password, null);
    });

    private void StartSession(ConnectionTarget target, Guid? entryId, string? password, OpenSession? replace)
    {
        var session = CreateSession(target, password);
        if (replace is not null)
        {
            var index = _sessions.IndexOf(replace);
            if (index < 0) { session.Dispose(); return; }
            var reopened = replace with { Session = session };
            _sessions[index] = reopened;
            if (session is TerminalSession)
                _sessionAfterMenu = (reopened, session.Focus);
            replace.Session.Dispose();
            EnterRequestedFullscreen(target);
            _notice = "";
            return;
        }
        var tab = new OpenSession(Guid.NewGuid(), session, entryId);
        _sessions.Add(tab);
        _active = tab.Id;
        if (session is TerminalSession)
            _sessionAfterMenu = (tab, session.Focus);
        EnterRequestedFullscreen(target);
        _notice = "";
    }

    private RemoteSession CreateSession(ConnectionTarget target, string? password)
    {
        if (!ConnectionTarget.Supports(target.Protocol))
            throw new ArgumentException($"当前版本尚未接入 {target.Protocol}。");
        if (target.IsTerminal)
        {
            if (TerminalMigration.ReviewMessage(target) is { } review)
                throw new InvalidOperationException(review);
            var launch = TerminalLaunch.Parse(target.TerminalCommand, target.TerminalWorkingDirectory);
            if (!string.IsNullOrWhiteSpace(target.SshHostKey))
            {
                if (!IsOpenSsh(launch))
                    throw new ArgumentException("核对旧主机指纹的终端连接需要使用 ssh 命令。");
                launch = launch with { Arguments = $"-o StrictHostKeyChecking=yes {launch.Arguments}" };
            }
            var session = new TerminalSession(target, launch, _preview);
            session.SetTheme(_data.Dark);
            session.StateChanged += Refresh;
            return session;
        }
        ValidateRdpEndpoint(target);
        if (_preview)
        {
            var preview = new PreviewSession(target);
            preview.Tick();
            return preview;
        }
        string? gatewayPassword = null;
        if (target.GatewayMode != RdpGatewayMode.Never && target.GatewayAuthentication == RdpGatewayAuthentication.Separate)
        {
            if (target.GatewayCredential is { } gatewayId)
                gatewayPassword = _credentials.Read(gatewayId);
            if (target.GatewayMode == RdpGatewayMode.Always && gatewayPassword is null
                && (target.GatewayRequiresPassword || target.GatewayCredential.HasValue))
                throw new InvalidOperationException("请在连接属性中重新输入 RD Gateway 密码。");
        }
        return new RdpSession(Owner, target, password, gatewayPassword);
    }

    private static void ValidateRdpEndpoint(ConnectionTarget target)
    {
        if (target.Host.Length == 0 || target.Host.StartsWith('-') || target.Host.Any(char.IsWhiteSpace))
            throw new ArgumentException("请输入有效的主机地址。");
        if (target.GatewayMode != RdpGatewayMode.Never && target.Gateway.Length == 0)
            throw new ArgumentException("已启用 RD Gateway，请在连接属性中填写网关地址。");
    }

    private static bool IsOpenSsh(TerminalLaunch launch)
        => Path.GetFileNameWithoutExtension(launch.Program).Equals("ssh", StringComparison.OrdinalIgnoreCase);

    private void CloseTab(OpenSession tab)
    {
        EnsureSessionCanChange(tab);
        var index = _sessions.IndexOf(tab);
        if (index < 0)
            return;
        if (_sessionMenu == tab.Id)
            _sessionMenu = null;
        _sessions.RemoveAt(index);
        if (_active == tab.Id)
        {
            if (_sessions.Count == 0)
                _active = null;
            else
                ActivateTab(_sessions[Math.Min(index, _sessions.Count - 1)]);
        }
        tab.Session.Dispose();
        if (_sessions.Count == 0 && _full)
            ToggleFullScreen();
    }

    private static void EnsureSessionCanChange(OpenSession tab)
    {
        if (tab.Session.AuthenticationPending)
            throw new InvalidOperationException("请先完成或取消 Windows 的远程桌面验证。");
    }

    internal void ShowDeferredClose()
    {
        _notice = "关闭将在 Windows 的远程桌面验证结束后继续。";
        Refresh();
    }

    internal void Tick()
    {
        if (_closed)
            return;
        SyncSessionMenuExclusion(Root);
        CompleteSessionMenuAction();
        var changed = false;
        foreach (var tab in _sessions.ToArray())
        {
            var session = tab.Session;
            var old = (session.Phase, session.Handle);
            session.Tick();
            changed |= old != (session.Phase, session.Handle);
        }
        if (!DialogOpen && _sessions.Find(tab => tab.Session.Phase == SessionPhase.Failed && !tab.Session.FailureReported) is { } failed)
        {
            failed.Session.FailureReported = true;
            _connectionFailure = (failed.Session.Target.Name, failed.Session.Message ?? "请检查连接配置和网络后重试。");
            changed = true;
        }
        if (changed)
            Refresh();
        AdvanceStartupConnections();
    }

    internal void Shutdown()
    {
        _closed = true;
        _updateLifetime.Cancel();
        foreach (var tab in _sessions)
            tab.Session.Dispose();
        _sessions.Clear();
        CloseDialog();
    }

    private sealed record OpenSession(Guid Id, RemoteSession Session, Guid? EntryId);

    private enum PasswordChoice { Original, Remove }

    private sealed class ConnectionDraft(ConnectionEntry entry)
    {
        internal ConnectionEntry Entry { get; } = entry;
        internal Guid? Parent => Entry.Parent;
        internal string Name = entry.Name, Port = entry.Port?.ToString() ?? "", Password = "";
        internal string? Description = entry.Description;
        internal ConnectionTag[] Tags = entry.Tags ?? [];
        internal bool OpenOnStartup = entry.OpenOnStartup;
        internal string? Icon = entry.Icon;
        internal bool CustomIcon = entry.Icon is { Length: > 0 } && !ConnectionIcons.IsPreset(entry.Icon);
        internal bool IconPickerOpen;
        internal bool LoadCustomIcon = entry.LoadCustomIcon;
        internal string? Protocol = entry.Protocol, Host = entry.Host, User = entry.User, Domain = entry.Domain,
            Gateway = entry.Gateway, SshHostKey = entry.SshHostKey, GatewayUser = entry.GatewayUser, GatewayDomain = entry.GatewayDomain;
        internal string? TerminalCommand = entry.TerminalCommand, TerminalWorkingDirectory = entry.TerminalWorkingDirectory;
        internal bool TerminalHostConfirmed;
        internal string? RdpLoadBalanceInfo = entry.RdpLoadBalanceInfo;
        internal RdpServerAuthentication? ServerAuthentication = entry.RdpServerAuthentication;
        internal RdpDisplayMode? DisplayMode = entry.RdpDisplay?.Mode;
        internal RdpAudioPlayback? AudioPlayback = entry.RdpAudioPlayback;
        internal RdpAudioQuality? AudioQuality = entry.RdpAudioQuality;
        internal string? IdleMinutes = entry.RdpIdleMinutes?.ToString();
        internal bool? AlertOnIdle = entry.RdpAlertOnIdle;
        internal RdpPerformance Performance = entry.RdpPerformance;
        internal string DisplaySize = entry.RdpDisplay is { Mode: RdpDisplayMode.Fixed } size ? $"{size.Width}×{size.Height}" : "1280×800";
        internal bool? AutomaticResize = entry.RdpAutomaticResize, AdminSession = entry.RdpAdminSession;
        internal RdpGatewayMode? GatewayMode = entry.GatewayMode;
        internal RdpGatewayAuthentication? GatewayAuthentication = entry.GatewayAuthentication;
        internal bool? Clipboard = entry.RedirectClipboard, Drives = entry.RedirectDrives, Printers = entry.RedirectPrinters,
            Ports = entry.RedirectPorts, SmartCards = entry.RedirectSmartCards, Keys = entry.RedirectKeys;
        internal string? DriveLetters = entry.RedirectDriveLetters;
        internal bool Advanced;
        internal string RdpSection = "display";
        internal bool RememberPassword;
        internal PasswordChoice PasswordSource;
        internal string GatewayPassword = "";
        internal bool RememberGatewayPassword;
        internal PasswordChoice GatewayPasswordSource;

        internal void ChooseIcon(string? preset)
        {
            if (preset == WorkspaceIconPicker.CustomOption)
            {
                if (!CustomIcon)
                    Icon = "";
                CustomIcon = true;
                return;
            }
            CustomIcon = false;
            Icon = preset;
            LoadCustomIcon = false;
        }

        internal ConnectionEntry Create()
        {
            if (string.IsNullOrWhiteSpace(Name))
                throw new ArgumentException("请输入名称。");
            if (Port.Length != 0 && ParsePort() is null)
                throw new ArgumentException("端口必须为 1 到 65535。");
            if (DisplayMode == RdpDisplayMode.Fixed && RdpDisplay.FixedSize(DisplaySize) is null)
            {
                Advanced = true;
                RdpSection = "display";
                throw new ArgumentException("请输入有效的宽和高，如 1280×800。每边支持 200 至 8192 像素。");
            }
            if (IdleMinutes is not null && RdpIdleTimeout.Parse(IdleMinutes) is null)
            {
                Advanced = true;
                RdpSection = "connection";
                throw new ArgumentException(InvalidRdpIdleMinutes);
            }
            var entry = Preview();
            if (!entry.Folder && entry.Protocol == ConnectionTarget.TerminalProtocol)
            {
                var launch = TerminalLaunch.Parse(entry.TerminalCommand, entry.TerminalWorkingDirectory);
                if (!string.IsNullOrWhiteSpace(entry.SshHostKey))
                {
                    if (!IsOpenSsh(launch))
                        throw new ArgumentException("核对旧主机指纹的终端连接需要使用 ssh 命令。");
                    if ((Entry.TerminalReview is not null || entry.TerminalCommand != Entry.TerminalCommand) && !TerminalHostConfirmed)
                        throw new ArgumentException("请核对并确认旧 SSH 主机指纹。");
                }
                if (Entry.TerminalReview != TerminalMigration.Imported)
                    entry = entry with { TerminalReview = null };
            }
            if (entry.RdpLoadBalanceInfo is { } token && !RdpRoutingToken.IsValid(token))
            {
                Advanced = true;
                RdpSection = "connection";
                throw new ArgumentException($"请输入单行 RDP 负载均衡令牌，最多 {RdpRoutingToken.MaxBytes} 个 UTF-8 字节。");
            }
            if (DriveLetters is not null && entry.RedirectDriveLetters is null)
            {
                Advanced = true;
                RdpSection = "devices";
                throw new ArgumentException(InvalidRdpDriveLetters);
            }
            if (entry.LoadCustomIcon && entry.Icon is { } custom && !ConnectionIcons.IsCustomLocation(custom))
                throw new ArgumentException("请输入本地图片的完整路径或 HTTP / HTTPS 图片地址。");
            return entry;
        }

        internal ConnectionEntry Preview() => Entry with
            {
                Name = Name.Trim(), Parent = Parent, Protocol = Protocol, Host = Host?.Trim(), Port = ParsePort(),
                Description = Description, Tags = Tags.Length > 0 ? Tags : null, OpenOnStartup = OpenOnStartup,
                Icon = Entry.Folder || string.IsNullOrWhiteSpace(Icon) ? null : Icon.Trim(),
                LoadCustomIcon = !Entry.Folder && LoadCustomIcon && !string.IsNullOrWhiteSpace(Icon) && !ConnectionIcons.IsPreset(Icon),
                User = User?.Trim(), Domain = Domain?.Trim(), Gateway = Gateway?.Trim(), GatewayMode = GatewayMode,
                RdpDisplay = DisplayMode switch
                {
                    null => null,
                    RdpDisplayMode.Fixed => RdpDisplay.FixedSize(DisplaySize),
                    { } mode => new(mode),
                },
                RdpAutomaticResize = AutomaticResize, RdpAdminSession = AdminSession,
                RdpLoadBalanceInfo = RdpLoadBalanceInfo is { } token ? RdpRoutingToken.WithoutTerminator(token) : null,
                RdpServerAuthentication = ServerAuthentication,
                RdpAudioPlayback = AudioPlayback,
                RdpAudioQuality = AudioQuality,
                RdpIdleMinutes = RdpIdleTimeout.Parse(IdleMinutes),
                RdpAlertOnIdle = AlertOnIdle,
                RdpPerformance = Performance,
                GatewayAuthentication = GatewayAuthentication, GatewayUser = GatewayUser?.Trim(), GatewayDomain = GatewayDomain?.Trim(),
                GatewayCredential = GatewayPasswordSource == PasswordChoice.Original ? Entry.GatewayCredential : null,
                GatewayRequiresPassword = GatewayPasswordSource == PasswordChoice.Original && Entry.GatewayRequiresPassword,
                IgnoreInheritedGatewayPassword = false,
                SshHostKey = SshHostKey?.Trim(), TerminalCommand = TerminalCommand?.Trim(), TerminalWorkingDirectory = TerminalWorkingDirectory?.Trim(),
                RedirectClipboard = Clipboard, RedirectDrives = Drives,
                RedirectDriveLetters = DriveLetters is { } letters ? RdpDriveSelection.Normalize(letters) : null,
                RedirectPrinters = Printers, RedirectPorts = Ports, RedirectSmartCards = SmartCards,
                RedirectKeys = Keys,
                Credential = PasswordSource == PasswordChoice.Original ? Entry.Credential : null,
                RequiresPassword = PasswordSource == PasswordChoice.Original && Entry.RequiresPassword,
                IgnoreInheritedPassword = false,
            };

        private int? ParsePort() => int.TryParse(Port, out var number) && number is > 0 and <= 65535 ? number : null;
    }
}
