using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using AwAUI.Icons.Lucide;
using AwAUI.Svg;
using ModernRemote.Sessions;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private static readonly KeyGesture OpenQuickGesture = KeyGesture.Parse("Mod+T");
    private static readonly KeyGesture PreviousSessionGesture = KeyGesture.Parse("Mod+PageUp");
    private static readonly KeyGesture NextSessionGesture = KeyGesture.Parse("Mod+PageDown");
    private static readonly KeyGesture DuplicateConnectionGesture = KeyGesture.Parse("Mod+D");
    private readonly Ref<Element> _sessionTabs = new();
    private Guid? _treeMenu;
    private Guid? _sessionMenu;
    private (OpenSession Tab, Action Action)? _sessionAfterMenu;
    private (Guid? Active, float ViewportWidth, float ContentWidth) _tabLayout;

    protected override void OnMount()
    {
        if (Root is { } root)
        {
            root.LayoutCompleted += RevealActiveSessionTab;
            root.FocusManager.FocusChanged += OnWorkspaceFocusChanged;
        }
    }

    protected override void OnUnmount()
    {
        if (Root is { } root)
        {
            root.LayoutCompleted -= RevealActiveSessionTab;
            root.FocusManager.FocusChanged -= OnWorkspaceFocusChanged;
        }
    }

    private void OnWorkspaceFocusChanged(FocusChangedEventArgs args)
    {
        // Closing a tab menu can restore focus to its trigger after the explicit RDP focus action.
        if (args.Origin != FocusOrigin.Programmatic || args.NewFocus is InputElement)
            ReclaimLocalKeyboardFocus(args.NewFocus);
    }

    private void ReclaimLocalKeyboardFocus(Element? target)
    {
        if (target is null or NativeViewHostElement)
            return;

        foreach (var tab in _sessions)
        {
            if (tab.Session is WindowsSession native && native.ReturnKeyboardFocusToOwner())
                return;
        }
    }

    private string SidebarWidthStyle => $"width: {_data.SidebarWidth}px";
    private static Node CreateMenuIcon => new AwAUI.UI.Svg(LucideIcons.Plus) { Class = "h-4 w-4" };
    private static Node MoreMenuIcon => new AwAUI.UI.Svg(LucideIcons.Ellipsis) { Class = "h-4 w-4" };
    private ConnectionEntry? SelectedEntry => _data.Entries.Find(entry => entry.Id == _selected);
    private string PlaceholderTitle => Active?.Session.Target.Name ?? SelectedEntry?.Name ?? "打开远程连接";
    private string PlaceholderDetails => Active is { } active
        ? active.Session.Message ?? $"{Status(active.Session.Phase)} · {active.Session.Target.Protocol}"
        : SelectedEntry is { Folder: false } selected ? ConnectionStore.ResolveDirect(selected).Host
        : "从左侧选择连接，或打开临时连接。";
    private string WorkspaceNotice => _notice.Length == 0 || _draft is not null
        ? _treeSelection.Count > 1 ? $"已选 {_treeSelection.Count} 项" : $"{_data.Entries.Count(entry => !entry.Folder)} 个已保存连接"
        : _notice;
    private string? IdleDisconnectNotice => _sessions.FindLast(tab => tab.Session.Phase == SessionPhase.IdleTimeout
        && tab.Session.Target.RdpAlertOnIdle) is { } idle ? $"空闲断开 · {idle.Session.Target.Name}" : null;

    private IReadOnlyList<TreeRow> GetVisibleRows()
    {
        var rows = new List<TreeRow>();
        var children = _data.Entries.ToLookup(entry => entry.Parent);
        var matches = new Dictionary<Guid, bool>();

        bool Matches(ConnectionEntry entry)
        {
            if (!matches.TryGetValue(entry.Id, out var found))
            {
                found = _search.Length == 0 || entry.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
                    || entry.Host?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true
                    || entry.TerminalCommand?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true
                    || entry.Description?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true
                    || entry.UserField?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true
                    || (!entry.Folder && entry.Tags?.Any(tag => tag.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)) == true)
                    || (entry.Folder && children[entry.Id].Any(Matches));
                matches.Add(entry.Id, found);
            }
            return found;
        }

        void AddRow(ConnectionEntry entry, int depth)
        {
            if (!Matches(entry))
                return;
            var protocol = entry.Protocol ?? "RDP";
            var closed = entry.Collapsed && _search.Length == 0;
            var terminal = protocol == ConnectionTarget.TerminalProtocol;
            var chevron = entry.Folder && children[entry.Id].Any() ? closed ? LucideIcons.ChevronRight : LucideIcons.ChevronDown : null;
            var icon = ConnectionIcons.Preset(entry.Icon, entry.Folder, terminal);
            var custom = !entry.Folder && entry.LoadCustomIcon && entry.Icon is { } location && ConnectionIcons.IsCustomLocation(location)
                ? ConnectionIcons.External(location, terminal, _data.Dark) : null;
            rows.Add(new(entry, depth, chevron, icon, custom, entry.Folder ? null : GetProtocolBadge(protocol, entry.TerminalCommand), _treeSelection.Contains(entry.Id),
                entry.Folder && _search.Length == 0 ? (closed ? "false" : "true") : null));
            if (entry.Folder && !closed)
                foreach (var child in children[entry.Id])
                    AddRow(child, depth + 1);
        }

        foreach (var root in children[null])
            AddRow(root, 0);
        return rows;
    }

    private string TreeMenuItemClass(string action) => $"tree-menu-item {action}{(_data.Dark ? " tree-menu-dark" : "")}";

    private static bool OpensMenu(KeyEvent key) => key.Key == "ContextMenu" || (key.Key == "F10" && key.Modifiers == KeyModifiers.Shift);

    private void SetTreeMenu(Guid id, bool open)
    {
        if (open)
        {
            _treeMenu = id;
            if (_treeSelection.Contains(id))
                _selected = id;
            else
                SelectTreeItem(id);
        }
        else if (_treeMenu == id)
            _treeMenu = null;
        Refresh();
    }

    private void OnTreePointerDown(ConnectionEntry entry, PointerEvent pointer)
    {
        if (pointer.Button == PointerButtons.Right && !pointer.DefaultPrevented)
        {
            pointer.PreventDefault();
            SetTreeMenu(entry.Id, true);
        }
    }

    private void OnTreeClick(ConnectionEntry entry, PointerEvent click)
    {
        if (click.Modifiers.HasFlag(KeyModifiers.Control) || click.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            Perform(() => ExtendTreeSelection(entry.Id, click.Modifiers));
            return;
        }
        if (entry.Folder && click.ClickCount > 1)
            return;
        Perform(() =>
        {
            Select(entry);
            if (!entry.Folder && click.ClickCount == 2)
                Open(entry);
        });
    }

    private void OnTreeKey(ConnectionEntry entry, KeyEvent key)
    {
        if (key.DefaultPrevented || key.IsComposing)
            return;
        if (key.PhysicalKey == PhysicalKey.F2 && key.Modifiers == KeyModifiers.None)
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                Perform(() => StartTreeRename(entry));
            return;
        }
        if (OpensMenu(key))
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                SetTreeMenu(entry.Id, true);
            return;
        }
        if (key.Matches(DuplicateConnectionGesture))
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                Perform(() => Duplicate(entry.Id));
            return;
        }
        if (key.PhysicalKey == PhysicalKey.Space && key.Modifiers is KeyModifiers.Control or KeyModifiers.Shift)
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                Perform(() => ExtendTreeSelection(entry.Id, key.Modifiers));
            return;
        }
        if (entry.Folder || key.Modifiers != KeyModifiers.None || key.PhysicalKey is not (PhysicalKey.Enter or PhysicalKey.NumpadEnter))
            return;
        key.PreventDefault();
        if (!key.IsRepeat)
            Perform(() =>
            {
                Select(entry);
                Open(entry);
            });
    }

    private void Open(ConnectionEntry entry)
    {
        var target = ConnectionStore.ResolveDirect(entry);
        if (target.IsTerminal && target.TerminalReview == TerminalMigration.Imported && !_sessions.Exists(tab => tab.EntryId == entry.Id))
        {
            Edit(entry);
            _launchImportedTerminal = true;
            return;
        }
        Connect(target, entry.Id);
    }
    private static string NativeSessionKey(OpenSession tab) => $"{tab.Id:N}-{tab.Session.Handle}";

    private void ActivateTab(OpenSession tab)
    {
        if (_active != tab.Id && tab.Session is TerminalSession)
            _sessionAfterMenu = (tab, tab.Session.Focus);
        _active = tab.Id;
        _tabLayout = default;
        ResetPasswordAccess();
    }

    private void SetSessionMenu(Guid id, bool open)
    {
        if (open)
            _sessionMenu = id;
        else if (_sessionMenu == id)
            _sessionMenu = null;
        Refresh();
    }

    private void SyncSessionMenuExclusion(UIRoot? root)
    {
        if (_preview)
            return;
        Rect? bounds = _sessionMenu is not null && root is not null
            ? FindSessionMenu(root.Overlay.Element)?.GetBoundingClientRect() : null;
        foreach (var tab in _sessions)
            tab.Session.ExcludeMenu(tab.Id == _active ? bounds : null);
    }

    private static Element? FindSessionMenu(Element element)
    {
        if (element.GetAttribute("aria-label") == "会话操作" && element.IsVisible)
            return element;
        foreach (var child in element.ElementChildren)
            if (FindSessionMenu(child) is { } menu)
                return menu;
        return null;
    }

    private void OnSessionPointerDown(OpenSession tab, PointerEvent pointer)
    {
        if (pointer.Button == PointerButtons.Right && !pointer.DefaultPrevented)
        {
            pointer.PreventDefault();
            SetSessionMenu(tab.Id, true);
        }
    }

    private void OnSessionClick(OpenSession tab, PointerEvent click)
    {
        if (click.ClickCount == 2)
            Perform(() => CloseTab(tab));
        else if (click.ClickCount <= 1)
            Perform(() => ActivateTab(tab));
    }

    private void OnSessionKey(OpenSession tab, KeyEvent key)
    {
        if (!key.DefaultPrevented && !key.IsComposing && !key.IsRepeat && OpensMenu(key))
        {
            key.PreventDefault();
            SetSessionMenu(tab.Id, true);
        }
    }

    private void AfterSessionMenu(OpenSession tab, Action action)
    {
        ActivateTab(tab);
        _sessionMenu = null;
        _sessionAfterMenu = (tab, action);
    }

    private void CompleteSessionMenuAction()
    {
        if (_sessionMenu is not null || _sessionAfterMenu is not { } pending)
            return;
        if (_closed || Active != pending.Tab || DialogOpen || _window.WindowState == WindowState.Minimized)
        {
            _sessionAfterMenu = null;
            return;
        }
        if (pending.Tab.Session.Handle != 0 && !pending.Tab.Session.IsViewVisible)
            return;
        if (pending.Tab.Session is TerminalSession { HasView: false })
            return;
        _sessionAfterMenu = null;
        Perform(pending.Action);
    }

    private void RevealActiveSessionTab(UIRoot root)
    {
        if (_dialogOffset != default)
            SetDialogOffset(_dialogOffset);
        SyncSessionMenuExclusion(root);
        if (_preview)
            CompleteSessionMenuAction();
        if (_sessionTabs.Current is not { } strip)
            return;
        var scroll = strip.ScrollController;
        var layout = (_active, scroll.ViewportSize.Width, scroll.ContentSize.Width);
        if (layout == _tabLayout)
            return;
        _tabLayout = layout;
        if (_active.HasValue && strip.ElementChildren.FirstOrDefault(tab => tab.GetAttribute("data-active") == "true") is { } activeTab)
            _ = scroll.ScrollIntoView(activeTab);
    }

    private static void ScrollSessionTabs(WheelEvent wheel)
    {
        if (wheel.IsPrecise || wheel.DeltaX != 0 || wheel.DeltaY == 0 || wheel.CurrentTarget is not { } strip)
            return;

        var scroll = strip.ScrollController;
        if (scroll.MaxOffset.X <= 0)
            return;

        wheel.PreventDefault();
        scroll.JumpTo(scroll.OffsetX + wheel.DeltaY, 0);
    }

    private void OnWorkspaceKey(KeyEvent key)
    {
        if (key.DefaultPrevented || key.IsComposing || key.IsRepeat || key.Target is NativeViewHostElement)
            return;
        if (key.PhysicalKey == PhysicalKey.Escape && _treeDrag is not null)
        {
            ClearTreeDrag();
            key.PreventDefault();
            return;
        }
        if (key.PhysicalKey == PhysicalKey.Escape && key.Modifiers == KeyModifiers.None && (DialogOpen || _full))
        {
            key.PreventDefault();
            if (_draft is { IconPickerOpen: true } draft)
            {
                Perform(() => draft.IconPickerOpen = false);
                return;
            }
            Perform(_connectionFailure is not null ? DismissConnectionFailure : _deletion is not null ? CancelDelete : DialogOpen ? CloseDialog : ToggleFullScreen);
        }
        else if (!DialogOpen && key.Matches(OpenQuickGesture))
        {
            key.PreventDefault();
            Perform(OpenQuickDialog);
        }
        else if (!DialogOpen && _sessions.Count > 1 && (key.Matches(PreviousSessionGesture) || key.Matches(NextSessionGesture)))
        {
            var current = _sessions.FindIndex(tab => tab.Id == _active);
            var delta = key.Matches(PreviousSessionGesture) ? -1 : 1;
            var next = (current + delta + _sessions.Count) % _sessions.Count;
            key.PreventDefault();
            Perform(() => ActivateTab(_sessions[next]));
        }
    }

    private void Reconnect(OpenSession tab)
    {
        EnsureSessionCanChange(tab);
        var index = _sessions.IndexOf(tab);
        if (index < 0)
            return;
        var target = tab.Session.Target;
        if (tab.EntryId is { } id)
        {
            var saved = _data.Entries.Find(entry => entry.Id == id && !entry.Folder)
                ?? throw new InvalidOperationException("保存的连接已删除。");
            target = ConnectionStore.ResolveDirect(saved);
        }

        if (!PromptForRdpPassword(target, tab.EntryId, tab, out var password))
            StartSession(target, tab.EntryId, password, tab);
    }

    private void SendCtrlAltDelete(OpenSession tab)
    {
        if (DialogOpen || Active != tab || !tab.Session.CanSendCtrlAltDelete)
            return;
        tab.Session.SendCtrlAltDelete();
        _notice = "已向当前会话发送 Ctrl+Alt+Del。";
    }

    private void SendCtrlAltDeleteFromMenu(OpenSession tab)
    {
        AfterSessionMenu(tab, () =>
        {
            tab.Session.Focus();
            SendCtrlAltDelete(tab);
        });
    }

    private void ToggleFullScreen()
    {
        if (!_full)
            _beforeFullScreen = _window.WindowState;
        _full = !_full;
        _window.WindowState = _full ? WindowState.FullScreen : _beforeFullScreen;
    }

    private void EnterRequestedFullscreen(ConnectionTarget target)
    {
        if (!_full && target.Protocol == "RDP" && target.RdpDisplay.Mode == RdpDisplayMode.Fullscreen)
            ToggleFullScreen();
    }

    private void OpenFileAction(bool import) => Perform(() =>
    {
        _fileAction = import ? "导入" : "导出";
        SelectImportSource("mremoteng");
    });

    private static readonly (string Id, string Name, string Description, string Format)[] ImportSources =
    [
        ("mremoteng", "mRemoteNG", "迁移连接和目录", "XML / CSV"),
        ("terminal", "Windows Terminal", "从启动配置创建终端连接", "settings.json"),
        ("modernremote", "ModernRemote", "恢复导出的连接和目录", "JSON"),
    ];

    private string ImportFileHint => _importSource switch
    {
        "terminal" => "选择 Windows Terminal 的 settings.json",
        "modernremote" => "选择 ModernRemote 导出的 JSON",
        _ => "选择 mRemoteNG 的 XML 或 CSV",
    };

    private void SelectImportSource(string source)
    {
        _importSource = source;
        _filePath = "";
        if (source == "terminal" && !_preview)
            _filePath = WindowsTerminalImport.FindSettings() ?? "";
        _notice = "";
    }

    private void ToggleTheme()
    {
        Commit(_data with { Dark = !_data.Dark });
        foreach (var tab in _sessions)
        {
            if (tab.Session is TerminalSession terminal)
                terminal.SetTheme(_data.Dark);
        }
    }
    private void OpenSettings()
    {
        _settings = true;
        _notice = "";
    }
    private void ChangeWidth(int delta) => Commit(_data with { SidebarWidth = Math.Clamp(_data.SidebarWidth + delta, 230, 390) });

    private void OpenQuickDialog()
    {
        _quickDialog = true;
        _notice = "";
    }

    private EditorDescription DescribeEditor(ConnectionDraft draft)
    {
        var known = _data.Entries.Any(entry => entry.Id == draft.Entry.Id);
        var title = draft.Entry.Folder ? (known ? "目录属性" : "新建目录") : (known ? "连接属性" : "新建连接");
        var entry = draft.Preview();
        var effective = ConnectionStore.ResolveDirect(entry);
        var passwordStatus = effective.RequiresPassword ? "需重新输入" : effective.Credential.HasValue ? "已保存" : "无";
        var gatewayPasswordStatus = effective.GatewayRequiresPassword ? "需重新输入" : effective.GatewayCredential.HasValue ? "已保存" : "无";
        return new(effective, known, title, $"目录 · {_data.Entries.FolderPath(draft.Parent)}", $"密码 · {passwordStatus}",
            $"网关密码 · {gatewayPasswordStatus}");
    }

    private static string GatewayModeLabel(RdpGatewayMode mode) => mode switch
    {
        RdpGatewayMode.Always => "始终使用网关",
        RdpGatewayMode.Detect => "直连失败时使用网关",
        _ => "不使用网关",
    };

    private static string DisplayModeLabel(RdpDisplayMode mode) => mode switch
    {
        RdpDisplayMode.Fixed => "固定分辨率",
        RdpDisplayMode.SmartSize => "智能缩放",
        RdpDisplayMode.Fullscreen => "连接时全屏",
        _ => "随窗口",
    };

    private static string ServerAuthenticationLabel(RdpServerAuthentication mode)
        => mode == RdpServerAuthentication.Require ? "必须验证成功" : "验证失败时询问";

    private static string AudioPlaybackLabel(RdpAudioPlayback playback) => playback switch
    {
        RdpAudioPlayback.Remote => "在远程计算机播放",
        RdpAudioPlayback.Disabled => "不播放",
        _ => "在本机播放",
    };

    private static string AudioQualityLabel(RdpAudioQuality quality) => quality switch
    {
        RdpAudioQuality.Medium => "中等",
        RdpAudioQuality.High => "高",
        _ => "动态",
    };

    private static string GatewayAuthenticationLabel(RdpGatewayAuthentication authentication) => authentication switch
    {
        RdpGatewayAuthentication.Separate => "独立网关凭据",
        RdpGatewayAuthentication.SameAsHost => "使用远程主机凭据",
        RdpGatewayAuthentication.SmartCard => "智能卡认证",
        _ => "由 Windows 提示",
    };

    private void ToggleAdvancedOptions(ConnectionDraft draft)
    {
        draft.Advanced = !draft.Advanced;
        ResetPasswordAccess();
    }

    private void ChooseProtocol(ConnectionDraft draft, string? protocol)
    {
        draft.Protocol = protocol;
        ResetPasswordAccess();
    }

    private void ChooseQuickProtocol(string? protocol)
    {
        _quickProtocol = protocol ?? "RDP";
    }

    private void ChangeIdleMinutes(ConnectionDraft draft, string? value)
    {
        draft.IdleMinutes = string.IsNullOrWhiteSpace(value) ? null : value;
        var corrected = _notice == InvalidRdpIdleMinutes && (draft.IdleMinutes is null || RdpIdleTimeout.Parse(draft.IdleMinutes).HasValue);
        if (corrected)
            _notice = "";
        if (corrected)
            Refresh();
    }

    private void ChangeDriveLetters(ConnectionDraft draft, string value)
    {
        draft.DriveLetters = value;
        if (_notice == InvalidRdpDriveLetters && RdpDriveSelection.Normalize(value) is not null)
        {
            _notice = "";
            Refresh();
        }
    }
    private static string Status(SessionPhase phase) => phase switch
    {
        SessionPhase.Connected => "已连接", SessionPhase.LoggedOn => "已连接 · 已登录",
        SessionPhase.Terminal => "终端已打开", SessionPhase.TerminalExited => "终端已退出",
        SessionPhase.Closed => "已关闭", SessionPhase.IdleTimeout => "空闲断开",
        SessionPhase.Failed => "连接失败", _ => "正在连接",
    };

    private static ConnectionTag? GetProtocolBadge(string protocol, string? command) => protocol switch
    {
        "RDP" => new("RDP", "blue"),
        "SSH" or "SSH2" => new("SSH", "teal"),
        ConnectionTarget.TerminalProtocol when TerminalLaunch.IsSshCommand(command) => new("SSH", "teal"),
        _ => null,
    };

    private ConnectionTag[]? SessionTags(OpenSession tab)
        => tab.EntryId is { } id ? _data.Entries.Find(entry => entry.Id == id)?.Tags : null;

    private static string? DescribeTags(ConnectionTag? protocol, ConnectionTag[]? tags, bool startsAutomatically = false)
    {
        if (protocol is null && !startsAutomatically && tags is not { Length: > 0 })
            return null;
        var names = new List<string>();
        if (protocol is { } automatic)
            names.Add(automatic.Name);
        if (startsAutomatically)
            names.Add("启动时自动打开");
        if (tags is not null)
            names.AddRange(tags.Select(tag => tag.Name));
        return string.Join("、", names);
    }

    private sealed record TreeRow(ConnectionEntry Entry, int Depth, SvgDocument? Chevron, SvgDocument Icon, ImageSource? CustomIcon,
        ConnectionTag? ProtocolBadge, bool Selected, string? Expanded)
    {
        internal string Style => $"--tree-indent: {Math.Min(Depth, 8) * 13}px; padding-left: var(--tree-indent)";
    }
    private sealed record EditorDescription(ConnectionTarget Effective, bool Known, string Title, string Location,
        string PasswordLabel, string GatewayPasswordLabel);
}
