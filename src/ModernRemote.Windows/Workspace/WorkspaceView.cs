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
            root.LayoutCompleted += RevealActiveSessionTab;
    }

    protected override void OnUnmount()
    {
        if (Root is { } root)
            root.LayoutCompleted -= RevealActiveSessionTab;
    }

    private string SidebarWidthStyle => $"width: {_data.SidebarWidth}px";
    private static Node CreateMenuIcon => new AwAUI.UI.Svg(LucideIcons.Plus) { Class = "h-4 w-4" };
    private static Node SessionMenuIcon => new AwAUI.UI.Svg(LucideIcons.Ellipsis) { Class = "h-4 w-4" };
    private ConnectionEntry? SelectedEntry => _data.Entries.Find(entry => entry.Id == _selected);
    private string PlaceholderTitle => Active?.Session.Target.Name ?? SelectedEntry?.Name ?? "打开远程连接";
    private string PlaceholderDetails => Active is { } active
        ? active.Session.Message ?? $"{Status(active.Session.Phase)} · {active.Session.Target.Protocol}"
        : SelectedEntry is { Folder: false } selected ? ConnectionStore.ResolveDirect(selected).Host
        : "从左侧选择连接，或打开临时连接。";
    private string WorkspaceNotice => _notice.Length == 0 || _draft is not null
        ? $"{_data.Entries.Count(entry => !entry.Folder)} 个已保存连接" : _notice;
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
            rows.Add(new(entry, $"padding-left: {Math.Min(depth, 8) * 13}px", chevron, icon, custom, _selected == entry.Id,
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
            _selected = id;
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

    private void Open(ConnectionEntry entry) => Connect(ConnectionStore.ResolveDirect(entry), entry.Id);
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
            Perform(_deletion is not null ? CancelDelete : DialogOpen ? CloseDialog : ToggleFullScreen);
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

        var replacement = CreateSession(target);
        var reopened = tab with { Session = replacement };
        _sessions[index] = reopened;
        if (replacement is TerminalSession)
            _sessionAfterMenu = (reopened, replacement.Focus);
        tab.Session.Dispose();
        EnterRequestedFullscreen(target);
        _notice = "";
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
        _filePath = "";
        _notice = "";
    });

    private void ToggleTheme() => Commit(_data with { Dark = !_data.Dark });
    private void OpenSettings()
    {
        _settings = true;
        _notice = "";
    }
    private void ChangeWidth(int delta) => Commit(_data with { SidebarWidth = Math.Clamp(_data.SidebarWidth + delta, 230, 390) });

    private void OpenQuickDialog()
    {
        _quickDialog = true;
        _choosingQuickProtocol = false;
        _notice = "";
    }

    private IEnumerable<(Guid Id, string Path)> AvailableParents(ConnectionDraft draft) => _data.Entries
        .Where(folder => folder.Folder && !_data.Entries.Lineage(folder).Any(item => item.Id == draft.Entry.Id))
        .Select(folder => (folder.Id, Path: _data.Entries.FolderPath(folder.Id)))
        .OrderBy(folder => folder.Path, StringComparer.CurrentCulture);

    private EditorDescription DescribeEditor(ConnectionDraft draft)
    {
        var known = _data.Entries.Any(entry => entry.Id == draft.Entry.Id);
        var title = draft.Entry.Folder ? (known ? "目录属性" : "新建目录") : (known ? "连接属性" : "新建连接");
        var entry = draft.Preview();
        var effective = ConnectionStore.ResolveDirect(entry);
        var passwordStatus = effective.RequiresPassword ? "需重新输入" : effective.Credential.HasValue ? "已保存" : "无";
        var gatewayPasswordStatus = effective.GatewayRequiresPassword ? "需重新输入" : effective.GatewayCredential.HasValue ? "已保存" : "无";
        var drives = draft.DriveLetters is not null ? "指定盘符" : Flag(effective.RedirectDrives);
        RdpPerformanceEditor? performance = null;
        if (draft.EditingRdpPerformance)
        {
            var settings = effective.RdpPerformance;
            string PerformanceFlag(bool? value) => value is { } enabled ? Flag(enabled) : "由 Windows 决定";
            performance = new(settings.ColorDepth is { } bits ? $"{bits} 位" : "由 Windows 决定",
                PerformanceFlag(settings.CacheBitmaps), PerformanceFlag(settings.Wallpaper),
                PerformanceFlag(settings.Themes), PerformanceFlag(settings.FontSmoothing), PerformanceFlag(settings.DesktopComposition));
        }

        return new(effective, known, title, $"目录 · {_data.Entries.FolderPath(draft.Parent)}", $"密码 · {passwordStatus}",
            ServerAuthenticationLabel(effective.RdpServerAuthentication), GatewayModeLabel(effective.GatewayMode),
            GatewayAuthenticationLabel(effective.GatewayAuthentication), $"网关密码 · {gatewayPasswordStatus}",
            DisplayModeLabel(effective.RdpDisplay.Mode), $"自动调整分辨率 · {Flag(effective.RdpAutomaticResize)}",
            $"管理会话 · {Flag(effective.RdpAdminSession)}", $"声音播放 · {AudioPlaybackLabel(effective.RdpAudioPlayback)}",
            $"本地播放音质 · {AudioQualityLabel(effective.RdpAudioQuality)}", performance,
            $"空闲断开提醒 · {Flag(effective.RdpAlertOnIdle)}", $"剪贴板 · {Flag(effective.RedirectClipboard)}",
            $"驱动器 · {drives}", $"打印机 · {Flag(effective.RedirectPrinters)}", $"串口和并口 · {Flag(effective.RedirectPorts)}",
            $"智能卡 · {Flag(effective.RedirectSmartCards)}", $"Windows 组合键重定向 · {Flag(effective.RedirectKeys)}");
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

    private static int? NextColorDepth(int? depth) => depth switch
    {
        32 => 24,
        24 => 16,
        16 => 15,
        15 => 8,
        8 => null,
        _ => 32,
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

    private static RdpAudioPlayback? NextAudioPlayback(RdpAudioPlayback? playback) => playback switch
    {
        RdpAudioPlayback.Local => RdpAudioPlayback.Remote,
        RdpAudioPlayback.Remote => RdpAudioPlayback.Disabled,
        RdpAudioPlayback.Disabled => RdpAudioPlayback.Local,
        _ => RdpAudioPlayback.Local,
    };

    private static RdpAudioQuality? NextAudioQuality(RdpAudioQuality? quality) => quality switch
    {
        RdpAudioQuality.Dynamic => RdpAudioQuality.Medium,
        RdpAudioQuality.Medium => RdpAudioQuality.High,
        RdpAudioQuality.High => RdpAudioQuality.Dynamic,
        _ => RdpAudioQuality.Dynamic,
    };

    private static RdpServerAuthentication? NextServerAuthentication(RdpServerAuthentication? value) => value switch
    {
        RdpServerAuthentication.Require => RdpServerAuthentication.Warn,
        RdpServerAuthentication.Warn => RdpServerAuthentication.Require,
        _ => RdpServerAuthentication.Require,
    };

    private static void CycleDisplayMode(ConnectionDraft draft) => draft.DisplayMode = (draft.DisplayMode ?? RdpDisplayMode.FitToWindow) switch
    {
        RdpDisplayMode.FitToWindow => RdpDisplayMode.Fixed,
        RdpDisplayMode.Fixed => RdpDisplayMode.SmartSize,
        RdpDisplayMode.SmartSize => RdpDisplayMode.Fullscreen,
        RdpDisplayMode.Fullscreen => RdpDisplayMode.FitToWindow,
        _ => RdpDisplayMode.FitToWindow,
    };

    private static RdpGatewayMode? NextGatewayMode(RdpGatewayMode? mode) => mode switch
    {
        RdpGatewayMode.Always => RdpGatewayMode.Detect,
        RdpGatewayMode.Detect => RdpGatewayMode.Never,
        RdpGatewayMode.Never => RdpGatewayMode.Always,
        _ => RdpGatewayMode.Always,
    };

    private void CycleGatewayMode(ConnectionDraft draft)
    {
        draft.GatewayMode = NextGatewayMode(draft.GatewayMode ?? ConnectionStore.ResolveDirect(draft.Preview()).GatewayMode);
        ResetPasswordAccess();
    }

    private static string GatewayAuthenticationLabel(RdpGatewayAuthentication authentication) => authentication switch
    {
        RdpGatewayAuthentication.Separate => "独立网关凭据",
        RdpGatewayAuthentication.SameAsHost => "使用远程主机凭据",
        RdpGatewayAuthentication.SmartCard => "智能卡认证",
        _ => "由 Windows 提示",
    };

    private void CycleGatewayAuthentication(ConnectionDraft draft)
    {
        draft.GatewayAuthentication = draft.GatewayAuthentication switch
        {
            RdpGatewayAuthentication.Separate => RdpGatewayAuthentication.SameAsHost,
            RdpGatewayAuthentication.SameAsHost => RdpGatewayAuthentication.SmartCard,
            RdpGatewayAuthentication.SmartCard => RdpGatewayAuthentication.Prompt,
            _ => RdpGatewayAuthentication.Separate,
        };
        draft.RememberGatewayPassword = false;
        draft.GatewayPassword = "";
        ResetPasswordAccess();
    }

    private void ToggleAdvancedOptions(ConnectionDraft draft)
    {
        draft.Advanced = !draft.Advanced;
        ResetPasswordAccess();
    }

    private void ChooseProtocol(ConnectionDraft draft, string? protocol)
    {
        draft.Protocol = protocol;
        draft.ChoosingProtocol = false;
        ResetPasswordAccess();
    }

    private void ChooseQuickProtocol(string? protocol)
    {
        _quickProtocol = protocol ?? "RDP";
        _choosingQuickProtocol = false;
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

    private static string Flag(bool value) => value ? "开启" : "关闭";
    private static bool? NextPerformanceFlag(bool? value) => value switch { true => false, false => null, _ => true };

    private void CycleDriveRedirection(ConnectionDraft draft)
    {
        draft.Drives = draft.DriveLetters is null && !(draft.Drives ?? false);
        draft.DriveLetters = null;
        if (_notice == InvalidRdpDriveLetters)
            _notice = "";
    }

    private static void SelectDriveLetters(ConnectionDraft draft)
    {
        draft.Drives = null;
        draft.DriveLetters ??= "";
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

    private sealed record TreeRow(ConnectionEntry Entry, string Style, SvgDocument? Chevron, SvgDocument Icon, ImageSource? CustomIcon, bool Selected, string? Expanded);
    private sealed record RdpPerformanceEditor(string ColorDepth, string CacheBitmaps, string Wallpaper,
        string Themes, string FontSmoothing, string DesktopComposition);
    private sealed record EditorDescription(ConnectionTarget Effective, bool Known, string Title, string Location,
        string PasswordLabel, string ServerAuthentication, string GatewayMode, string GatewayAuthentication, string GatewayPasswordLabel,
        string DisplayMode, string AutomaticResize, string AdminSession, string AudioPlayback, string AudioQuality, RdpPerformanceEditor? Performance,
        string AlertOnIdle, string Clipboard, string Drives, string Printers, string Ports, string SmartCards, string Keys);
}
