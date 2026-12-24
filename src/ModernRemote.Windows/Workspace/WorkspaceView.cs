using AwAUI.Controls;
using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

internal sealed partial class WorkspacePage
{
    private string Background => _data.Dark ? "#11161e" : "#f5f7fa";
    private string SidebarColor => _data.Dark ? "#171e28" : "#ffffff";
    private string Surface => _data.Dark ? "#1b2430" : "#edf2f7";
    private string Border => _data.Dark ? "#2b3948" : "#d7e0e9";
    private string Ink => _data.Dark ? "#e3ebf3" : "#182738";
    private string Muted => _data.Dark ? "#9aaebf" : "#4d6374";
    private string Accent => _data.Dark ? "#71ded1" : "#07695f";

    protected override Node Build()
    {
        _ = _revision.Value;
        var layers = new List<Node>
        {
            new Div
            {
                Style = $"height: 100%; width: 100%; display: flex; flex-direction: column; background: {Background}; color: {Ink};",
                Children =
                [
                    TitleBar(),
                    new Div
                    {
                        Style = "display: flex; flex-direction: row; flex: 1; min-height: 0; min-width: 0;",
                        Children = _full ? [ConsoleView()] : [Sidebar(), ConsoleView()],
                    },
                    Footer(),
                ],
            },
        };
        if (DialogOpen)
            layers.Add(Dialog());
        return new Div { Class = _data.Dark ? "workspace-dark" : "workspace-light", Style = "height: 100%; width: 100%; position: relative;", Children = [.. layers] };
    }

    private Node TitleBar() => new Div
    {
        Class = "window-titlebar",
        Attributes = { ["data-window-region"] = "caption" },
        Style = $"height: {CaptionHeight}px; flex-shrink: 0; display: flex; align-items: center; padding-left: 12px; gap: 8px; background: {Background}; border-bottom: 1px solid {Border};",
        Children =
        [
            new Div { Style = $"width: 23px; height: 22px; border-radius: 5px; color: {Accent}; background: {Surface}; display: flex; align-items: center; justify-content: center; font-size: 12px; font-weight: 700;", Children = [new Text(">_")] },
            new Text("ModernRemote") { Style = "font-size: 12px; font-weight: 650;" },
            new Div { Style = "flex: 1;" },
            new Div
            {
                Style = $"height: 100%; width: {CaptionButtonsWidth}px; display: flex; flex-shrink: 0;",
                Children =
                [
                    CaptionButton("−", "最小化", "minimize", () => _window.Minimize()),
                    CaptionButton(_window.IsMaximized ? "❐" : "□", _window.IsMaximized ? "还原" : "最大化", "maximize", () => _window.ToggleMaximize()),
                    CaptionButton("×", "关闭窗口", "close", _window.Close),
                ],
            },
        ],
    };

    private Node CaptionButton(string glyph, string label, string region, Action action) => new AwAUI.UI.Button
    {
        Class = $"caption-button caption-{region} window-{region}", AriaLabel = label, OnClick = _ => action(),
        Attributes = { ["data-window-region"] = region },
        Style = "width: 46px; height: 34px; padding: 0; border: 0; border-radius: 0; font-size: 16px;",
        Children = [new Text(glyph)],
    };

    private Node Sidebar()
    {
        var rows = new List<Node>();
        foreach (var entry in _data.Entries.Where(entry => entry.Parent is null || _data.Entries.FindFolder(entry.Parent.Value) is null))
            AddTree(rows, entry, 0, new());
        if (rows.Count == 0)
            rows.Add(new Text(_search.Length == 0 ? "暂无保存的连接" : "没有匹配的连接") { Style = $"padding: 10px; color: {Muted};" });
        return new Div
        {
            Class = "connection-sidebar",
            Style = $"width: {_data.SidebarWidth}px; flex-shrink: 0; min-height: 0; background: {SidebarColor}; border-right: 1px solid {Border}; display: flex; flex-direction: column;",
            Children =
            [
                new Div
                {
                    Style = "display: flex; flex-direction: column; gap: 10px; padding: 14px 12px 6px;",
                    Children =
                    [
                        new Div { Style = "display: flex; align-items: center; justify-content: space-between; gap: 6px;", Children =
                            [new Text("连接") { Style = "font-size: 15px; font-weight: 700;" }, Button("新建目录", () => Add(true), "add-folder"), Button("新建连接", () => Add(false), "add-connection", accent: true)] },
                        Field(_search, value => { _search = value; Refresh(); }, "搜索连接或主机", "connection-search"),
                    ],
                },
                new Div { Class = "connection-tree", Style = "flex: 1; min-height: 0; overflow: auto; padding: 4px 9px;", Children = [.. rows] },
                new Div
                {
                    Style = $"padding: 10px 12px; border-top: 1px solid {Border}; display: flex; gap: 6px; align-items: center;",
                    Children =
                    [
                        Button("导入", () => { _fileAction = "导入"; _filePath = ""; }, "import-connections"),
                        Button("导出", () => { _fileAction = "导出"; _filePath = ""; }, "export-connections"),
                        new Div { Style = "flex: 1;" },
                        Button(_data.Dark ? "浅色" : "深色", () => Commit(_data with { Dark = !_data.Dark }), "toggle-theme"),
                        Button("设置", () => _settings = true, "workspace-settings"),
                    ],
                },
            ],
        };
    }

    private void ChangeWidth(int delta) => Commit(_data with { SidebarWidth = Math.Clamp(_data.SidebarWidth + delta, 230, 390) });

    private bool Matches(ConnectionEntry entry, int depth) => _search.Length == 0
        || entry.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
        || (entry.Host?.Contains(_search, StringComparison.OrdinalIgnoreCase) ?? false)
        || (entry.Folder && depth < 128 && _data.Entries.Any(child => child.Parent == entry.Id && Matches(child, depth + 1)));

    private void AddTree(List<Node> rows, ConnectionEntry entry, int depth, HashSet<Guid> branch)
    {
        if (depth >= 128 || !branch.Add(entry.Id) || !Matches(entry, depth))
            return;
        var selected = _selected == entry.Id;
        var closed = _collapsed.Contains(entry.Id) && _search.Length == 0;
        var tag = entry.Folder ? (closed ? "›" : "⌄") : (entry.Protocol == "SSH" ? ">_" : "▣");
        rows.Add(new Div
        {
            Key = entry.Id.ToString(),
            Class = entry.Folder ? "tree-folder" : "tree-connection",
            Style = $"margin: 2px 0; padding: 2px 0 2px {Math.Min(depth, 8) * 13}px; border-radius: 5px; display: flex; align-items: center; gap: 4px; background: {(selected ? Surface : "transparent")};",
            Children =
            [
                Button($"{tag}  {entry.Name}", () => Select(entry), "tree-select", style: "flex: 1; min-width: 0; justify-content: flex-start;"),
                Button("编辑", () => Edit(entry), "tree-edit"),
                .. entry.Folder ? Array.Empty<Node>() : new[] { Button("打开", () => Connect(ConnectionStore.Resolve(entry, _data.Entries)), "tree-open") },
            ],
        });
        if (entry.Folder && !closed)
            foreach (var child in _data.Entries.Where(child => child.Parent == entry.Id))
                AddTree(rows, child, depth + 1, branch);
        branch.Remove(entry.Id);
    }

    private Node ConsoleView()
    {
        var active = Active;
        var selected = _data.Entries.Find(entry => entry.Id == _selected);
        var tabs = new List<Node>();
        foreach (var tab in _sessions)
        {
            var chosen = tab.Id == _active;
            tabs.Add(new Div
            {
                Key = tab.Id.ToString(),
                Style = $"display: flex; align-items: center; height: 38px; border-radius: 6px 6px 0 0; padding-right: 3px; background: {(chosen ? Surface : "transparent")}; border-bottom: 2px solid {(chosen ? Accent : "transparent")};",
                Children =
                [
                    Button($"{tab.Session.Target.Protocol} · {tab.Session.Target.Name}", () => { _active = tab.Id; _revealed = null; }, "session-tab"),
                    Button("×", () => CloseTab(tab), "close-session"),
                ],
            });
        }
        var nativeViews = new List<Node>();
        foreach (var tab in _sessions.Where(tab => tab.Session.Handle != 0))
            nativeViews.Add(new NativeViewHost(new NativeViewHandle(tab.Session.Handle))
            {
                Key = $"{tab.Id:N}-{tab.Session.Handle}",
                Style = "position: absolute; left: 0; top: 0; width: 100%; height: 100%;",
                SuppressNativeView = active?.Id != tab.Id || DialogOpen,
            });
        if (active?.Session.Handle is null or 0)
            nativeViews.Add(EmptyView(active, selected));
        if (tabs.Count == 0)
            tabs.Add(new Text("会话") { Style = $"padding: 10px 5px; color: {Muted}; font-size: 13px;" });
        tabs.Add(new Div { Style = "flex: 1;" });
        tabs.Add(Button("＋ 临时连接", () => { _quickDialog = true; _notice = ""; }, "open-quick-connect", style: "margin-bottom: 6px;"));
        return new Div
        {
            Style = "flex: 1; min-width: 0; min-height: 0; display: flex; flex-direction: column;",
            Children =
            [
                new Div
                {
                    Style = $"height: 46px; flex-shrink: 0; display: flex; align-items: flex-end; gap: 5px; padding: 0 10px; border-bottom: 1px solid {Border}; overflow: auto;",
                    Children = [.. tabs],
                },
                .. active is null ? Array.Empty<Node>() : new[] { SessionToolbar(active) },
                new Div { Class = "session-surface", Style = "flex: 1; min-height: 0; position: relative; margin: 10px;", Children = [.. nativeViews] },
            ],
        };
    }

    private Node SessionToolbar(OpenSession tab) => new Div
    {
        Style = $"height: 42px; flex-shrink: 0; padding: 0 11px; display: flex; gap: 7px; align-items: center; border-bottom: 1px solid {Border};",
        Children =
        [
            new Text($"{tab.Session.Target.Host}:{tab.Session.Target.Port}") { Style = $"font-size: 12px; color: {Muted};" },
            new Div { Style = "flex: 1;" },
            Button("焦点", tab.Session.Focus, "focus-session"),
            Button("重连", () =>
            {
                var replacement = CreateSession(tab.Session.Target, null);
                var index = _sessions.IndexOf(tab);
                tab.Session.Dispose();
                _sessions[index] = new(tab.Id, replacement);
                if (_preview) replacement.Tick();
            }, "reconnect-session"),
            Button(_full ? "退出全屏" : "全屏", ToggleFullScreen, "fullscreen-session"),
        ],
    };

    private Node EmptyView(OpenSession? active, ConnectionEntry? selected)
    {
        var info = active?.Session.Message ?? (active is not null ? $"{Status(active.Session.Phase)} · {active.Session.Target.Protocol}"
            : selected is { Folder: false } ? ConnectionStore.Resolve(selected, _data.Entries).Host : "从左侧选择连接，或打开临时连接。");
        return new Div
        {
            Class = "session-placeholder",
            Style = $"width: 100%; height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 12px; border: 1px solid {Border}; border-radius: 8px;",
            Children =
            [
                new Div { Style = $"width: 52px; height: 44px; display: flex; align-items: center; justify-content: center; border: 1px solid {Border}; border-radius: 10px; background: {Surface}; color: {Accent}; font-size: 20px;", Children = [new Text(">_")] },
                new Text(active?.Session.Target.Name ?? selected?.Name ?? "打开远程连接") { Style = "font-size: 22px; font-weight: 600;" },
                new Text(info) { Style = $"color: {Muted}; font-size: 13px;" },
                .. active is null && selected is { Folder: false }
                    ? new[] { Button("打开连接", () => Connect(ConnectionStore.Resolve(selected, _data.Entries)), "open-selected", accent: true) }
                    : Array.Empty<Node>(),
            ],
        };
    }

    private Node Footer() => new Div
    {
        Class = "workspace-status",
        Style = $"height: 26px; flex-shrink: 0; padding: 0 12px; display: flex; align-items: center; justify-content: space-between; border-top: 1px solid {Border}; color: {Muted}; background: {SidebarColor}; font-size: 11px;",
        Children = [new Text(_notice.Length == 0 ? $"{_data.Entries.Count(entry => !entry.Folder)} 个已保存连接" : _notice), new Text($"{_sessions.Count} 个会话")],
    };

    private Node Dialog()
    {
        var content = new List<Node>();
        if (_draft is { } draft)
            Editor(content, draft);
        else if (_fileAction is { } fileAction)
        {
            content.Add(Title(fileAction == "导入" ? "导入连接" : "导出连接"));
            content.Add(Field(_filePath, value => _filePath = value, fileAction == "导入" ? "选择 XML、CSV 或 JSON 连接文件" : "JSON 文件的完整路径", "connection-file-path"));
            content.Add(Actions(Button("浏览", () => _ = ChooseFileAsync(), "browse-connection-file"), Button("取消", CloseDialog, "cancel-dialog"), Button(fileAction, RunFileAction, "confirm-file-action", accent: true)));
        }
        else if (_quickDialog)
        {
            content.Add(Title("临时连接"));
            content.Add(Actions(Button(_quickSsh ? "SSH ▾" : "RDP ▾", () => _quickSsh = !_quickSsh, "quick-protocol"),
                Field(_quick, value => _quick = value, "主机地址，可附加端口", "quick-host", style: "flex: 1;", submit: QuickConnect)));
            content.Add(Actions(Button("取消", CloseDialog, "cancel-dialog"), Button("连接", QuickConnect, "quick-connect", accent: true)));
        }
        else
        {
            content.Add(Title("设置"));
            content.Add(Label("PuTTYNG 路径"));
            content.Add(Field(_putty, value => _putty = value, "留空时使用程序目录下的 PuTTYNG.exe", "putty-path"));
            content.Add(Actions(Label("连接侧栏宽度"), Button("−", () => ChangeWidth(-20), "narrow-sidebar"),
                new Text($"{_data.SidebarWidth} px"), Button("＋", () => ChangeWidth(20), "widen-sidebar")));
            content.Add(Actions(Button("完成", () => { Commit(_data with { PuttyPath = _putty.Trim() }); CloseDialog(); }, "close-settings", accent: true)));
        }
        if (_notice.Length != 0)
            content.Add(new Text(_notice) { Style = $"font-size: 12px; color: {Muted};" });
        return new Div
        {
            Class = "dialog-backdrop",
            Style = "position: absolute; left: 0; top: 0; right: 0; bottom: 0; background: #080b10a8; display: flex; align-items: center; justify-content: center; padding: 14px;",
            Children = [new Div { Class = "workspace-dialog", Style = $"width: 490px; max-width: 100%; max-height: 100%; overflow: auto; padding: 20px; background: {SidebarColor}; border: 1px solid {Border}; border-radius: 11px; color: {Ink}; display: flex; flex-direction: column; gap: 9px;", Children = [.. content] }],
        };
    }

    private void Editor(List<Node> content, ConnectionDraft draft)
    {
        var known = _data.Entries.Any(entry => entry.Id == draft.Entry.Id);
        content.Add(Title(draft.Entry.Folder ? (known ? "目录属性" : "新建目录") : (known ? "连接属性" : "新建连接")));
        content.Add(Labeled("名称", Field(draft.Name, value => draft.Name = value, "显示名称", "editor-name")));
        if (!draft.Entry.Folder || draft.Advanced)
        {
            var source = ConnectionStore.Resolve(draft.Entry with { Protocol = null, Host = null, Port = null, User = null, Domain = null, Gateway = null }, _data.Entries);
            content.Add(Actions(new Text("协议"), Button(draft.Protocol.Length == 0 ? $"继承 · {source.Protocol}" : draft.Protocol,
                () => draft.Protocol = draft.Protocol switch { "RDP" => "SSH", "SSH" => "", _ => "RDP" }, "editor-protocol")));
            content.Add(Labeled("主机", Field(draft.Host, value => draft.Host = value, Inherited(source.Host, "主机名或地址"), "editor-host")));
            content.Add(Actions(
                Labeled("端口", Field(draft.Port, value => draft.Port = value, $"继承 · {source.Port}", "editor-port")),
                Labeled("用户名", Field(draft.User, value => draft.User = value, Inherited(source.User, "用户名"), "editor-user"))));
            content.Add(Labeled("保存的密码", Field(draft.Password, value => draft.Password = value, "输入新密码可保存到 Windows 凭据管理器", "editor-password", password: true)));
            var hasCredential = ConnectionStore.Resolve(draft.Entry, _data.Entries).Credential.HasValue;
            if (hasCredential)
                content.Add(Actions(Button("查看", () => _ = RevealAsync(false), "show-password"), Button("复制", () => _ = RevealAsync(true), "copy-password"),
                    Button(draft.RemoveCredential ? "恢复引用" : "移除密码", () => draft.RemoveCredential = !draft.RemoveCredential, "remove-password")));
            if (_revealed is not null)
                content.Add(new Text(_revealed) { Style = $"color: {Accent};" });
        }
        content.Add(Button(draft.Advanced ? "收起高级选项" : "高级选项", () => draft.Advanced = !draft.Advanced, "advanced-options"));
        if (draft.Advanced)
        {
            content.Add(Actions(
                Labeled("域", Field(draft.Domain, value => draft.Domain = value, "继承", "editor-domain")),
                Labeled("RD Gateway", Field(draft.Gateway, value => draft.Gateway = value, "继承", "editor-gateway"))));
            content.Add(Actions(Button($"剪贴板 · {Flag(draft.Clipboard)}", () => draft.Clipboard = Next(draft.Clipboard), "editor-clipboard"),
                Button($"驱动器 · {Flag(draft.Drives)}", () => draft.Drives = Next(draft.Drives), "editor-drives")));
            content.Add(Labeled("SSH 主机密钥指纹", Field(draft.SshHostKey, value => draft.SshHostKey = value, "可选 · SHA256 指纹", "editor-ssh-host-key")));
        }
        var buttons = new List<Node> { Button("取消", CloseDialog, "cancel-dialog"), Button("保存", SaveDraft, "save-connection", accent: true) };
        if (known)
            buttons.Insert(0, Button("删除", DeleteDraft, "delete-connection"));
        content.Add(Actions(buttons.ToArray()));
    }

    private void ToggleFullScreen()
    {
        _full = !_full;
        _window.WindowState = _full ? WindowState.FullScreen : WindowState.Normal;
    }

    private static string Inherited(string value, string fallback) => value.Length == 0 ? fallback : $"继承 · {value}";
    private static string Flag(bool? value) => value switch { true => "开启", false => "关闭", _ => "继承" };
    private static bool? Next(bool? value) => value switch { true => false, false => null, _ => true };
    private static string Status(SessionPhase phase) => phase switch
    {
        SessionPhase.Connected => "已连接", SessionPhase.Terminal => "终端已打开", SessionPhase.Closed => "已关闭",
        SessionPhase.Failed => "连接失败", _ => "正在连接",
    };

    private Node Title(string text) => new Text(text) { Style = "font-size: 19px; font-weight: 700;" };
    private Node Label(string text) => new Text(text) { Style = $"color: {Muted}; font-size: 12px;" };
    private Node Labeled(string label, Node field) => new Div { Style = "display: flex; flex: 1; min-width: 0; flex-direction: column; gap: 4px;", Children = [Label(label), field] };
    private static Node Actions(params Node[] actions) => new Div { Style = "display: flex; flex-wrap: wrap; align-items: center; gap: 7px;", Children = [.. actions] };
    private Node Button(string text, Action action, string selector, bool accent = false, string style = "") => new AwAUI.Controls.Button
    {
        Class = selector,
        OnClick = _ => Perform(action),
        Style = $"height: 29px; min-width: 26px; padding: 0 8px; border-radius: 5px; font-size: 12px; border: 1px solid {(accent ? Accent : Border)}; background: {(accent ? Accent : Surface)}; color: {(accent ? (_data.Dark ? "#142b2a" : "#ffffff") : Ink)}; {style}",
        Children = [new Text(text)],
    };
    private Node Field(string value, Action<string> changed, string placeholder, string selector, bool password = false, string style = "", Action? submit = null) => new AwAUI.UI.Input
    {
        Class = selector, Value = value, OnInput = e => changed(e.Value), Placeholder = placeholder, InputType = password ? "password" : "text",
        AriaLabel = placeholder, OnSubmit = submit is null ? null : _ => Perform(submit),
        Style = $"height: 32px; min-width: 0; padding: 0 8px; border-radius: 5px; border: 1px solid {Border}; color: {Ink}; background: {Background}; font-size: 13px; {style}",
    };
}
