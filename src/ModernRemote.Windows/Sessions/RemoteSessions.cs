using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using ModernRemote.Storage;

namespace ModernRemote.Sessions;

internal enum SessionPhase { Starting, Connecting, Connected, LoggedOn, Terminal, TerminalExited, Closed, IdleTimeout, Failed }

internal abstract class RemoteSession(ConnectionTarget target) : IDisposable
{
    internal ConnectionTarget Target { get; } = target;
    internal abstract nint Handle { get; }
    internal bool IsViewVisible => Handle != 0 && Native.IsWindowVisible(Handle);
    internal SessionPhase Phase { get; private protected set; }
    internal string? Message { get; private protected set; }
    internal bool FailureReported { get; set; }
    internal virtual bool AuthenticationPending => false;
    internal virtual bool SupportsCtrlAltDelete => false;
    internal bool CanSendCtrlAltDelete => SupportsCtrlAltDelete && Phase is (SessionPhase.Connected or SessionPhase.LoggedOn) && !AuthenticationPending;
    internal virtual void Tick() { }
    internal virtual void Focus() { }
    internal virtual void ExcludeMenu(AwAUI.Rect? bounds) { }
    internal virtual void SendCtrlAltDelete() => throw new InvalidOperationException("当前会话无法发送 Ctrl+Alt+Del。");
    public abstract void Dispose();
}

internal sealed class PreviewSession(ConnectionTarget target) : RemoteSession(target)
{
    internal override nint Handle => 0;
    internal override bool SupportsCtrlAltDelete => Target.Protocol == "RDP";
    internal override void Tick() => Phase = Target.Protocol switch
    {
        "RDP" => SessionPhase.LoggedOn,
        _ => SessionPhase.Terminal,
    };
    internal override void SendCtrlAltDelete() { }
    public override void Dispose() { }
}

internal abstract class WindowsSession : RemoteSession
{
    private string? _password;
    private string? _gatewayPassword;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private nint _pane;
    private (nint Viewport, int Left, int Top, int Right, int Bottom, int Width, int Height)? _menuClip;
    private bool _started;
    private bool _advancing;
    private bool _closeRequested;
    private bool _authenticationPending;

    protected WindowsSession(nint owner, ConnectionTarget target, string? password, string? gatewayPassword = null) : base(target)
    {
        OwnerWindow = owner;
        _password = password;
        _gatewayPassword = gatewayPassword;
        _pane = Native.CreateWindowEx(0, "STATIC", "", 0x42000000, 0, 0, 120, 100, owner, 0, 0, 0);
        if (_pane == 0)
            throw new InvalidOperationException("无法创建会话窗口。");
    }

    internal override nint Handle => _pane;
    internal override bool AuthenticationPending => _authenticationPending;
    protected nint OwnerWindow { get; }
    protected abstract void Start(string? password, string? gatewayPassword);
    protected abstract void Observe();
    protected abstract void Release();
    protected virtual int ConnectionTimeoutSeconds => 60;

    internal override void ExcludeMenu(AwAUI.Rect? bounds)
    {
        if (_pane == 0)
            return;

        var viewport = Native.GetParent(_pane);
        if (_menuClip is { } previous && previous.Viewport != viewport)
            _menuClip = null;
        if (viewport == 0 || Native.GetParent(viewport) != OwnerWindow)
            return;

        if (bounds is { } menu && Native.GetClientRect(viewport, out var client))
        {
            var origin = new Native.Point();
            Native.MapWindowPoints(OwnerWindow, viewport, ref origin, 1);
            var dpi = Native.GetDpiForWindow(OwnerWindow) / 96f;
            // Round outward and include the small popup shadow in the cutout.
            var left = Math.Max(0, origin.X + (int)Math.Floor((menu.X - 3) * dpi));
            var top = Math.Max(0, origin.Y + (int)Math.Floor((menu.Y - 3) * dpi));
            var right = Math.Min(client.Right, origin.X + (int)Math.Ceiling((menu.X + menu.Width + 3) * dpi));
            var bottom = Math.Min(client.Bottom, origin.Y + (int)Math.Ceiling((menu.Y + menu.Height + 3) * dpi));
            if (left < right && top < bottom)
            {
                var clip = (viewport, left, top, right, bottom, client.Right, client.Bottom);
                if (_menuClip == clip)
                    return;
                var region = Native.CreateRectRgn(0, 0, client.Right, client.Bottom);
                var cutout = Native.CreateRectRgn(left, top, right, bottom);
                // The outer host and its descendants must all leave room for the AwAUI popup.
                if (region != 0 && cutout != 0 && Native.CombineRgn(region, region, cutout, 4) != 0
                    && Native.SetWindowRgn(viewport, region, 1) != 0)
                {
                    _menuClip = clip;
                    region = 0; // SetWindowRgn takes ownership on success.
                }
                if (cutout != 0) Native.DeleteObject(cutout);
                if (region != 0) Native.DeleteObject(region);
                return;
            }
        }
        if (_menuClip is not null && Native.SetWindowRgn(viewport, 0, 1) != 0)
            _menuClip = null;
    }

    internal override void Tick()
    {
        if (_pane == 0 || _authenticationPending)
            return;
        if (_closeRequested)
        {
            Dispose();
            return;
        }
        if (Phase is SessionPhase.Closed or SessionPhase.IdleTimeout or SessionPhase.Failed)
            return;
        _advancing = true;
        try
        {
            if (!_started)
            {
                if (Native.GetParent(Native.GetParent(_pane)) != OwnerWindow || !Native.IsWindowVisible(_pane))
                    return;
                _started = true;
                _clock.Restart();
                Phase = SessionPhase.Connecting;
                try { Start(_password, _gatewayPassword); }
                finally { _password = _gatewayPassword = null; }
            }

            if (_closeRequested || _authenticationPending)
                return;
            Observe();
            if (Phase == SessionPhase.Connecting && _clock.Elapsed > TimeSpan.FromSeconds(ConnectionTimeoutSeconds))
                Fail(Target.GatewayMode == RdpGatewayMode.Never || Target.Protocol != "RDP"
                    ? "连接超时。请检查服务器地址或重连。"
                    : "RDP 连接超时。请检查目标主机及 RD Gateway 是否可达。");
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
        }
        finally
        {
            _advancing = false;
            if (_closeRequested)
                Dispose();
        }
    }

    protected void SetAuthenticationPending(bool pending)
    {
        if (_authenticationPending == pending)
            return;
        _authenticationPending = pending;
        if (pending)
            _clock.Stop();
        else if (Phase == SessionPhase.Connecting)
            _clock.Start();
    }

    protected void Fail(string reason)
    {
        Phase = SessionPhase.Failed;
        Message = reason;
        Dispose();
    }

    internal override void Focus()
    {
        var child = Native.GetWindow(_pane, 5);
        if (child == 0 || !Native.IsWindowVisible(child))
            return;

        Native.SetFocus(child);
        if (Native.GetFocus() == child)
            return;

        var currentThread = Native.GetCurrentThreadId();
        var targetThread = Native.GetWindowThreadProcessId(child, out _);
        if (targetThread == 0 || targetThread == currentThread || !Native.AttachThreadInput(currentThread, targetThread, true))
            return;
        try { Native.SetFocus(child); }
        finally { Native.AttachThreadInput(currentThread, targetThread, false); }
    }

    internal bool ReturnKeyboardFocusToOwner()
    {
        if (_pane == 0 || Native.GetForegroundWindow() != OwnerWindow)
            return false;

        var focused = Native.GetFocus();
        if (focused == 0 || (focused != _pane && !Native.IsChild(_pane, focused)))
            return false;

        // The ActiveX HWND can keep keyboard focus while AwAUI changes its logical focus.
        Native.SetFocus(OwnerWindow);
        return true;
    }

    public override void Dispose()
    {
        _password = null;
        _gatewayPassword = null;
        if (_pane == 0)
            return;
        // ActiveX can pump messages while a connection operation is on the stack.
        if (_advancing || _authenticationPending)
        {
            _closeRequested = true;
            return;
        }
        ExcludeMenu(null);
        var pane = _pane;
        _pane = 0;
        try { Release(); }
        catch (COMException) { }
        finally { Native.DestroyWindow(pane); }
    }
}

internal sealed class RdpSession(nint owner, ConnectionTarget target, string? password, string? gatewayPassword)
    : WindowsSession(owner, target, password, gatewayPassword)
{
    private const string ClientClass = "{A0C63C30-F08D-4AB4-907C-34905D770C7D}";
    private const int DisplayResizeDelayMilliseconds = 250;
    private readonly StrategyBasedComWrappers _wrappers = new();
    private Automation? _client;
    private IRdpNonScriptable? _input;
    private IConnectionPoint? _events;
    private uint _cookie;
    private (RdpEvent Event, int Code)? _ended;
    private bool _loginComplete;
    private (int Width, int Height, RdpDisplayScale Scale)? _requestedDisplay;
    private (int Width, int Height, RdpDisplayScale Scale)? _observedDisplay;
    private long _displaySizeChangedAt;

    // Give ActiveX time to finish its own timeout and report OnDisconnected first.
    protected override int ConnectionTimeoutSeconds => RdpOptions.ConnectionTimeoutSeconds + 5;
    internal override bool SupportsCtrlAltDelete => true;

    internal override void SendCtrlAltDelete()
    {
        if (!CanSendCtrlAltDelete || _input is not { } input || Handle == 0)
            throw new InvalidOperationException("请先连接远程桌面，再发送 Ctrl+Alt+Del。");
        var result = RdpKeyboard.SendCtrlAltDelete(input);
        if (result < 0)
            throw new InvalidOperationException($"RDP 控件无法发送 Ctrl+Alt+Del（0x{result:X8}）。");
    }

    protected override void Start(string? password, string? gatewayPassword)
    {
        if (!Native.AtlAxWinInit())
            throw new InvalidOperationException("无法初始化 RDP ActiveX 宿主。");
        int result = Native.AtlAxCreateControlEx(ClientClass, Handle, 0, out var container, out var control, Guid.Empty, 0);
        try
        {
            Native.Check(result);
            var wrapper = _wrappers.GetOrCreateObjectForComInstance(control, CreateObjectFlags.UniqueInstance);
            _client = new((IDispatchAbi)wrapper);
            _input = (IRdpNonScriptable)wrapper;
            Subscribe((IConnectionPoints)wrapper);
            Native.Check(((IRdpWindowOwner)wrapper).PutUiParentWindowHandle(OwnerWindow));
            _client.PutString("Server", Target.Host);
            _client.PutString("UserName", Target.User);
            _client.PutString("Domain", Target.Domain);
            var display = ReadDesktopDisplay();
            _requestedDisplay = display;
            (int Width, int Height)? viewport = display is { } initial ? (initial.Width, initial.Height) : null;
            RdpOptions.Apply(_client, _wrappers, Target, password, gatewayPassword, viewport);
            if (wrapper is IRdpExtendedSettings extended)
                RdpOptions.ApplyDisplayScale(extended, display?.Scale ?? ReadDisplayScale());
            if (Target.RedirectDriveLetters is { } selectedDrives)
                RdpOptions.ApplyDriveSelection((IRdpDriveAccess)wrapper, _wrappers, selectedDrives);
            if (password is not null)
            {
                var bstr = Marshal.StringToBSTR(password);
                try { Native.Check(((IRdpPassword)wrapper).PutClearTextPassword(bstr)); }
                finally { Marshal.ZeroFreeBSTR(bstr); }
            }
            _client.Call("Connect");
        }
        finally
        {
            if (control != 0) Marshal.Release(control);
            if (container != 0) Marshal.Release(container);
        }
    }

    private void Subscribe(IConnectionPoints points)
    {
        Native.Check(points.FindConnectionPoint(RdpEvents.Id, out var connection));
        try { _events = (IConnectionPoint)_wrappers.GetOrCreateObjectForComInstance(connection, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(connection); }
        var sink = _wrappers.GetOrCreateComInterfaceForObject(new RdpEvents((kind, code) =>
        {
            switch (kind)
            {
                case RdpEvent.LoginComplete:
                    _loginComplete = true;
                    break;
                case RdpEvent.AuthenticationWarningDisplayed:
                    SetAuthenticationPending(true);
                    break;
                case RdpEvent.AuthenticationWarningDismissed:
                    SetAuthenticationPending(false);
                    break;
                case RdpEvent.Disconnected when _ended is null:
                case RdpEvent.IdleTimeout when _ended is null:
                case RdpEvent.FatalError:
                    _ended = (kind, code);
                    break;
            }
        }), CreateComInterfaceFlags.None);
        try { Native.Check(_events.Advise(sink, out _cookie)); }
        finally { Marshal.Release(sink); }
    }

    protected override void Observe()
    {
        if (_ended is { } ended)
        {
            if (ended.Event == RdpEvent.FatalError)
                Fail($"RDP 控件出错（{ended.Code}）。");
            else if (ended.Event == RdpEvent.IdleTimeout)
            {
                Phase = SessionPhase.IdleTimeout;
                Message = $"RDP 会话已空闲 {Target.RdpIdleMinutes} 分钟，连接已断开。";
                Dispose();
            }
            else
            {
                var message = DisconnectMessage(ended.Code);
                if (Phase == SessionPhase.Connecting)
                    Fail(message);
                else
                {
                    Phase = SessionPhase.Closed;
                    Message = message;
                    Dispose();
                }
            }
        }
        else if (_client!.GetInt16("Connected") == 1)
        {
            Phase = _loginComplete ? SessionPhase.LoggedOn : SessionPhase.Connected;
            if (Target.RdpAutomaticResize && Target.RdpDisplay.FitsWindow)
                ResizeRemoteDesktop(_client);
        }
    }

    private RdpDisplayScale ReadDisplayScale() => RdpDisplayScale.FromDpi(Native.GetDpiForWindow(OwnerWindow));

    private (int Width, int Height, RdpDisplayScale Scale)? ReadDesktopDisplay()
    {
        if (!Native.GetClientRect(Handle, out var area) || area.Right <= 0 || area.Bottom <= 0)
            return null;
        return (Math.Clamp(area.Right, 640, 4096) & ~1, Math.Clamp(area.Bottom, 480, 4096), ReadDisplayScale());
    }

    private void ResizeRemoteDesktop(Automation client)
    {
        if (!Native.IsWindowVisible(Handle) || Native.IsIconic(OwnerWindow) || ReadDesktopDisplay() is not { } display)
        {
            _observedDisplay = null;
            return;
        }

        if (display != _observedDisplay)
        {
            _observedDisplay = display;
            _displaySizeChangedAt = Environment.TickCount64;
            return;
        }

        if (display == _requestedDisplay || Environment.TickCount64 - _displaySizeChangedAt < DisplayResizeDelayMilliseconds)
            return;

        _requestedDisplay = display;
        try { client.UpdateRdpDisplay(display.Width, display.Height, display.Scale); }
        catch (COMException) { /* SmartSizing still fits the current desktop when display updates are unavailable. */ }
    }

    private string DisconnectMessage(int reason)
    {
        var message = $"RDP 连接已断开（{reason}）。";
        try
        {
            var extended = _client!.GetInt32("ExtendedDisconnectReason");
            if (extended != 0)
                message = $"RDP 连接已断开（{reason}，扩展代码 {extended}）。";
            var description = _client.GetRdpErrorDescription(reason, extended)?.Trim();
            if (!string.IsNullOrWhiteSpace(description))
                message += $" {description}";
        }
        catch (Exception error) when (error is COMException or InvalidOperationException) { }
        return message;
    }

    protected override void Release()
    {
        _input = null;
        try
        {
            if (_events is not null && _cookie != 0)
                _events.Unadvise(_cookie);
        }
        finally
        {
            if (_events is not null)
                ((ComObject)(object)_events).FinalRelease();
            if (_client is not null)
            {
                using (_client)
                    if (_client.GetInt16("Connected") == 1)
                        _client.Call("Disconnect");
                _client = null;
            }
        }
    }
}
