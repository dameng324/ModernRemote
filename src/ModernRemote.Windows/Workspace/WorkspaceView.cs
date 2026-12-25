using AwAUI.Platform;
using AwAUI.UI;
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
    private ConnectionEntry? SelectedEntry => _data.Entries.Find(entry => entry.Id == _selected);
    private string PlaceholderTitle => Active?.Session.Target.Name ?? SelectedEntry?.Name ?? "打开远程连接";
    private string PlaceholderDetails => Active is { } active
        ? active.Session.Message ?? $"{Status(active.Session.Phase)} · {active.Session.Target.Protocol}"
        : SelectedEntry is { Folder: false } selected ? ConnectionStore.Resolve(selected, _data.Entries).Host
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

        bool Matches(ConnectionEntry entry, SearchFields fields)
        {
            if (!matches.TryGetValue(entry.Id, out var found))
            {
                found = _search.Length == 0 || entry.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
                    || fields.Host.Contains(_search, StringComparison.OrdinalIgnoreCase)
                    || fields.Description.Contains(_search, StringComparison.OrdinalIgnoreCase)
                    || fields.UserField.Contains(_search, StringComparison.OrdinalIgnoreCase)
                    || (entry.Folder && children[entry.Id].Any(child => Matches(child, fields.For(child))));
                matches.Add(entry.Id, found);
            }
            return found;
        }

        void AddRow(ConnectionEntry entry, int depth, SearchFields inheritedFields, string inheritedProtocol)
        {
            var fields = inheritedFields.For(entry);
            if (!Matches(entry, fields))
                return;
            var protocol = entry.Protocol ?? inheritedProtocol;
            var closed = entry.Collapsed && _search.Length == 0;
            var tag = entry.Folder ? (closed ? "›" : "⌄") : (ConnectionTarget.UsesPutty(protocol) ? ">_" : "▣");
            rows.Add(new(entry, $"padding-left: {Math.Min(depth, 8) * 13}px", tag, _selected == entry.Id,
                entry.Folder && _search.Length == 0 ? (closed ? "false" : "true") : null));
            if (entry.Folder && !closed)
                foreach (var child in children[entry.Id])
                    AddRow(child, depth + 1, fields, protocol);
        }

        foreach (var root in children[null])
            AddRow(root, 0, new("", "", ""), "RDP");
        return rows;
    }

    private string TreeMenuItemClass(string action) => $"tree-menu-item {action}{(_data.Dark ? " tree-menu-dark" : "")}";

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
        if (key.Key == "ContextMenu" || (key.Key == "F10" && key.Modifiers == KeyModifiers.Shift))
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

    private void Open(ConnectionEntry entry) => Connect(ConnectionStore.Resolve(entry, _data.Entries), entry.Id);
    private static string NativeSessionKey(OpenSession tab) => $"{tab.Id:N}-{tab.Session.Handle}";

    private void ActivateTab(OpenSession tab)
    {
        _active = tab.Id;
        _tabLayout = default;
        ResetPasswordAccess();
    }

    private void RevealActiveSessionTab(UIRoot root)
    {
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
            target = ConnectionStore.Resolve(saved, _data.Entries);
        }

        var replacement = CreateSession(target);
        _sessions[index] = tab with { Session = replacement };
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
    private void OpenSettings() => _settings = true;
    private void ChangeWidth(int delta) => Commit(_data with { SidebarWidth = Math.Clamp(_data.SidebarWidth + delta, 230, 390) });

    private void SaveSettings()
    {
        Commit(_data with { PuttyPath = _putty.Trim() });
        CloseDialog();
    }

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
        var chain = _data.Entries.Lineage(entry).ToList();
        var inherited = chain.Skip(1).ToList();
        var effective = ConnectionStore.Resolve(entry, _data.Entries);
        string Source(ConnectionEntry? item) => item is null ? "默认值" : _data.Entries.FolderPath(item.Id);
        string SourceOf(Predicate<ConnectionEntry> match) => Source(inherited.Find(match));
        FieldDescription MetadataField(Func<ConnectionEntry, string?> read, string label)
        {
            var origin = chain.Find(item => read(item) is not null);
            return new(origin is not null && origin.Id != entry.Id ? $"{label} · {Source(origin)}" : label,
                read(entry) is null ? "自定义" : "使用继承", origin is null ? "" : read(origin)!);
        }
        var gatewaySource = chain.Find(ConnectionStore.DefinesGatewayMode) ?? chain.Find(item => item.Gateway is not null);
        var gatewayMode = GatewayModeLabel(effective.GatewayMode);
        if (draft.GatewayMode is null)
            gatewayMode = $"{(gatewaySource?.Id == entry.Id ? "随地址" : Source(gatewaySource))} · {gatewayMode}";
        var gatewayAuthentication = GatewayAuthenticationLabel(effective.GatewayAuthentication);
        if (draft.GatewayAuthentication is null)
            gatewayAuthentication = $"{SourceOf(item => item.GatewayAuthentication.HasValue)} · {gatewayAuthentication}";

        var passwordOwner = chain.Find(item => item.HasPasswordRule);
        var passwordStatus = effective.RequiresPassword ? "需重新输入" : effective.Credential.HasValue ? "已保存" : "无";
        var passwordLabel = passwordOwner is null || passwordOwner.Id == entry.Id
            ? $"密码 · {passwordStatus}" : $"密码 · {Source(passwordOwner)} · {passwordStatus}";
        var gatewayPasswordOwner = chain.Find(item => item.HasGatewayPasswordRule);
        var gatewayPasswordStatus = effective.GatewayRequiresPassword ? "需重新输入" : effective.GatewayCredential.HasValue ? "已保存" : "无";
        var gatewayPasswordLabel = gatewayPasswordOwner is null || gatewayPasswordOwner.Id == entry.Id
            ? $"网关密码 · {gatewayPasswordStatus}" : $"网关密码 · {Source(gatewayPasswordOwner)} · {gatewayPasswordStatus}";

        var audioPlayback = AudioPlaybackLabel(effective.RdpAudioPlayback);
        if (draft.AudioPlayback is null)
            audioPlayback = $"{SourceOf(item => item.RdpAudioPlayback.HasValue)} · {audioPlayback}";
        var audioQuality = AudioQualityLabel(effective.RdpAudioQuality);
        if (draft.AudioQuality is null)
            audioQuality = $"{SourceOf(item => item.RdpAudioQuality.HasValue)} · {audioQuality}";
        var idleMinutes = effective.RdpIdleMinutes.ToString();
        var idleTimeout = draft.IdleMinutes is null
            ? new FieldDescription($"{SourceOf(item => item.RdpIdleMinutes.HasValue)} · {(effective.RdpIdleMinutes == 0 ? "关闭" : $"{idleMinutes} 分钟")}", "自定义", idleMinutes)
            : new FieldDescription($"0 至 {RdpIdleTimeout.MaxMinutes} 分钟，0 表示关闭", "使用继承", idleMinutes);
        var driveSource = SourceOf(item => item.RedirectDrives.HasValue || item.RedirectDriveLetters is not null);
        var drives = draft.DriveLetters is not null ? "指定盘符"
            : effective.RedirectDriveLetters is { } letters ? $"{driveSource} · {string.Join("、", letters.Split(',').Select(letter => letter + ":"))}"
            : Flag(draft.Drives, effective.RedirectDrives, driveSource);

        RdpPerformanceEditor? performance = null;
        if (draft.EditingRdpPerformance)
        {
            string PerformanceFlag(Func<RdpPerformance, bool?> read) => read(effective.RdpPerformance) is { } applicable
                ? Flag(read(draft.Performance), applicable, SourceOf(item => read(item.RdpPerformance).HasValue))
                : "由 Windows 决定";
            var depth = effective.RdpPerformance.ColorDepth is { } bits ? $"{bits} 位" : "由 Windows 决定";
            if (draft.Performance.ColorDepth is null && effective.RdpPerformance.ColorDepth.HasValue)
                depth = $"{SourceOf(item => item.RdpPerformance.ColorDepth.HasValue)} · {depth}";
            performance = new(depth, PerformanceFlag(settings => settings.CacheBitmaps), PerformanceFlag(settings => settings.Wallpaper),
                PerformanceFlag(settings => settings.Themes), PerformanceFlag(settings => settings.FontSmoothing),
                PerformanceFlag(settings => settings.DesktopComposition));
        }

        return new(entry, effective, known, title, $"目录 · {_data.Entries.FolderPath(draft.Parent)}",
            MetadataField(item => item.Description, "备注"), MetadataField(item => item.UserField, "自定义字段"),
            draft.Protocol ?? $"{SourceOf(item => item.Protocol is not null)} · {effective.Protocol}",
            $"{SourceOf(item => item.Port.HasValue)} · {effective.Port}", passwordLabel,
            DescribeField(draft.Host, effective.Host, SourceOf(item => item.Host is not null)),
            DescribeField(draft.User, effective.User, SourceOf(item => item.User is not null)),
            DescribeField(draft.Domain, effective.Domain, SourceOf(item => item.Domain is not null)),
            DescribeField(draft.Gateway, effective.Gateway, SourceOf(item => item.Gateway is not null)),
            DescribeField(draft.RdpLoadBalanceInfo, effective.RdpLoadBalanceInfo, SourceOf(item => item.RdpLoadBalanceInfo is not null)),
            draft.ServerAuthentication is { } serverAuthentication
                ? ServerAuthenticationLabel(serverAuthentication)
                : $"{SourceOf(item => item.RdpServerAuthentication.HasValue)} · {ServerAuthenticationLabel(effective.RdpServerAuthentication)}",
            gatewayMode, gatewayAuthentication, gatewayPasswordLabel,
            DescribeField(draft.GatewayUser, effective.GatewayUser, SourceOf(item => item.GatewayUser is not null)),
            DescribeField(draft.GatewayDomain, effective.GatewayDomain, SourceOf(item => item.GatewayDomain is not null)),
            DescribeField(draft.SshHostKey, effective.SshHostKey ?? "", SourceOf(item => item.SshHostKey is not null)),
            DescribeField(draft.PuttySession, effective.PuttySession, SourceOf(item => item.PuttySession is not null)),
            draft.DisplayMode.HasValue ? DisplayModeLabel(draft.DisplayMode.Value)
                : $"{SourceOf(item => item.RdpDisplay.HasValue)} · {DisplayModeLabel(effective.RdpDisplay.Mode)}"
                    + (effective.RdpDisplay.Mode == RdpDisplayMode.Fixed ? $" {effective.RdpDisplay.Width}×{effective.RdpDisplay.Height}" : ""),
            $"自动调整分辨率 · {Flag(draft.AutomaticResize, effective.RdpAutomaticResize, SourceOf(item => item.RdpAutomaticResize.HasValue))}",
            $"管理会话 · {Flag(draft.AdminSession, effective.RdpAdminSession, SourceOf(item => item.RdpAdminSession.HasValue))}",
            $"声音播放 · {audioPlayback}", $"本地播放音质 · {audioQuality}", performance, idleTimeout,
            $"空闲断开提醒 · {Flag(draft.AlertOnIdle, effective.RdpAlertOnIdle, SourceOf(item => item.RdpAlertOnIdle.HasValue))}",
            $"剪贴板 · {Flag(draft.Clipboard, effective.RedirectClipboard, SourceOf(item => item.RedirectClipboard.HasValue))}",
            $"驱动器 · {drives}",
            $"打印机 · {Flag(draft.Printers, effective.RedirectPrinters, SourceOf(item => item.RedirectPrinters.HasValue))}",
            $"串口和并口 · {Flag(draft.Ports, effective.RedirectPorts, SourceOf(item => item.RedirectPorts.HasValue))}",
            $"智能卡 · {Flag(draft.SmartCards, effective.RedirectSmartCards, SourceOf(item => item.RedirectSmartCards.HasValue))}",
            $"Windows 组合键重定向 · {Flag(draft.Keys, effective.RedirectKeys, SourceOf(item => item.RedirectKeys.HasValue))}");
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
        RdpAudioPlayback.Disabled => null,
        _ => RdpAudioPlayback.Local,
    };

    private static RdpAudioQuality? NextAudioQuality(RdpAudioQuality? quality) => quality switch
    {
        RdpAudioQuality.Dynamic => RdpAudioQuality.Medium,
        RdpAudioQuality.Medium => RdpAudioQuality.High,
        RdpAudioQuality.High => null,
        _ => RdpAudioQuality.Dynamic,
    };

    private static RdpServerAuthentication? NextServerAuthentication(RdpServerAuthentication? value) => value switch
    {
        RdpServerAuthentication.Require => RdpServerAuthentication.Warn,
        RdpServerAuthentication.Warn => null,
        _ => RdpServerAuthentication.Require,
    };

    private static void CycleDisplayMode(ConnectionDraft draft) => draft.DisplayMode = draft.DisplayMode switch
    {
        RdpDisplayMode.FitToWindow => RdpDisplayMode.Fixed,
        RdpDisplayMode.Fixed => RdpDisplayMode.SmartSize,
        RdpDisplayMode.SmartSize => RdpDisplayMode.Fullscreen,
        RdpDisplayMode.Fullscreen => null,
        _ => RdpDisplayMode.FitToWindow,
    };

    private static RdpGatewayMode? NextGatewayMode(RdpGatewayMode? mode) => mode switch
    {
        RdpGatewayMode.Always => RdpGatewayMode.Detect,
        RdpGatewayMode.Detect => RdpGatewayMode.Never,
        RdpGatewayMode.Never => null,
        _ => RdpGatewayMode.Always,
    };

    private void CycleGatewayMode(ConnectionDraft draft)
    {
        draft.GatewayMode = NextGatewayMode(draft.GatewayMode);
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
            RdpGatewayAuthentication.Prompt => null,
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

    private static FieldDescription DescribeField(string? value, string effective, string source) => value is null
        ? new($"{source} · {(effective.Length != 0 ? effective : "空")}", "自定义", effective)
        : new("留空以覆盖继承值", "使用继承", effective);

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

    private void UpdateText(Func<string?> read, Action<string?> write, string value)
    {
        var inherited = read() is null;
        write(value);
        if (inherited)
            Refresh();
    }

    private void OverrideText(Func<string?> read, Action<string?> write, string effective)
        => Perform(() => write(read() is null ? effective : null));

    private void ChangeIdleMinutes(ConnectionDraft draft, string? value)
    {
        var inheritanceChanged = (draft.IdleMinutes is null) != (value is null);
        draft.IdleMinutes = value;
        var corrected = _notice == InvalidRdpIdleMinutes && (value is null || RdpIdleTimeout.Parse(value).HasValue);
        if (corrected)
            _notice = "";
        if (inheritanceChanged || corrected)
            Refresh();
    }

    private static string Flag(bool? value, bool effective, string source)
        => value.HasValue ? (value.Value ? "开启" : "关闭") : $"{source} · {(effective ? "开启" : "关闭")}";
    private static bool? Next(bool? value) => value switch { true => false, false => null, _ => true };

    private void CycleDriveRedirection(ConnectionDraft draft)
    {
        draft.Drives = draft.DriveLetters is null ? Next(draft.Drives) : null;
        draft.DriveLetters = null;
        if (_notice == InvalidRdpDriveLetters)
            _notice = "";
    }

    private static void SelectDriveLetters(ConnectionDraft draft, string? inherited)
    {
        draft.Drives = null;
        draft.DriveLetters = inherited ?? "";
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
        SessionPhase.Terminal => "终端已打开", SessionPhase.TerminalInactive => "终端报告未活动",
        SessionPhase.Closed => "已关闭", SessionPhase.IdleTimeout => "空闲断开",
        SessionPhase.Failed => "连接失败", _ => "正在连接",
    };

    private sealed record TreeRow(ConnectionEntry Entry, string Style, string Icon, bool Selected, string? Expanded);
    private readonly record struct SearchFields(string Host, string Description, string UserField)
    {
        internal SearchFields For(ConnectionEntry entry)
            => new(entry.Host ?? Host, entry.Description ?? Description, entry.UserField ?? UserField);
    }
    private sealed record FieldDescription(string Hint, string Label, string Effective);
    private sealed record RdpPerformanceEditor(string ColorDepth, string CacheBitmaps, string Wallpaper,
        string Themes, string FontSmoothing, string DesktopComposition);
    private sealed record EditorDescription(ConnectionEntry Entry, ConnectionTarget Effective, bool Known, string Title,
        string Location, FieldDescription Description, FieldDescription UserField, string Protocol, string PortHint, string PasswordLabel,
        FieldDescription Host, FieldDescription User,
        FieldDescription Domain, FieldDescription Gateway, FieldDescription RdpLoadBalanceInfo, string ServerAuthentication, string GatewayMode, string GatewayAuthentication,
        string GatewayPasswordLabel, FieldDescription GatewayUser, FieldDescription GatewayDomain, FieldDescription SshHostKey,
        FieldDescription PuttySession,
        string DisplayMode, string AutomaticResize, string AdminSession, string AudioPlayback, string AudioQuality, RdpPerformanceEditor? Performance,
        FieldDescription IdleTimeout, string AlertOnIdle,
        string Clipboard, string Drives, string Printers, string Ports, string SmartCards, string Keys);
}
