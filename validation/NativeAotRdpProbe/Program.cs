using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;

namespace ModernRemote.Validation;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        RdpProbeWindow.Check(Native.OleInitialize(0));
        try
        {
            AwAppBuilder.Create().Run<RdpProbeWindow>(args);
            return RdpProbeWindow.Result;
        }
        finally { Native.OleUninitialize(); }
    }
}

public sealed class RdpProbeWindow : Application
{
    private const string ClientClass = "{A0C63C30-F08D-4AB4-907C-34905D770C7D}";
    private readonly Stopwatch _clock = new();
    private readonly RdpPage _page = new();
    private readonly StrategyBasedComWrappers _wrappers = new();
    private Window? _window;
    private nint _top;
    private nint _pane;
    private Native.TimerProc? _timer;
    private nuint _timerId;
    private Automation? _client;
    private ProbeState _state;
    private bool _inTick;
    private int _width;

    internal static int Result { get; private set; } = 1;

    private enum ProbeState { WaitingForHost, Connecting, Resizing, Hiding, Showing }

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is not DesktopApplicationLifetime lifetime)
            return;
        _window = new Window(new WindowOptions { Title = "ModernRemote NativeAOT COM RDP Probe", Size = new Size(800, 600) }) { Content = _page };
        _window.Opened += Start;
        _window.Closed += _ =>
        {
            if (_pane != 0)
                Native.DestroyWindow(_pane);
        };
        lifetime.MainWindow = _window;
    }

    private void Start(Window window)
    {
        try
        {
            Require(!RuntimeFeature.IsDynamicCodeSupported, "Expected NativeAOT runtime");
            Require(Native.AtlAxWinInit(), "ATL host initialization");
            _top = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("Missing AwAUI HWND");
            _pane = Native.CreateWindowEx(0, "STATIC", "", 0x42000000, 0, 0, 100, 100, _top, 0, 0, 0);
            Require(_pane != 0, "Win32 child HWND");
            _page.Attach(_pane);
            _timer = Tick;
            _timerId = Native.SetTimer(_top, 0x401, 100, _timer);
            Require(_timerId != 0, "Win32 timer");
            _clock.Start();
            Console.WriteLine("PASS NativeAOT AwAUI window and ATL initialization");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            End();
        }
    }

    private void Tick(nint hwnd, uint message, nuint id, uint elapsed)
    {
        // ActiveX can dispatch messages recursively while activating or connecting.
        if (_inTick)
            return;
        _inTick = true;
        try
        {
            if (_clock.Elapsed > TimeSpan.FromSeconds(30))
                throw new TimeoutException($"State {_state}; connected={_client?.GetInt16("Connected")}");
            if (_state == ProbeState.WaitingForHost && Native.GetParent(Native.GetParent(_pane)) == _top && Native.IsWindowVisible(_pane))
            {
                _state = ProbeState.Connecting;
                Activate();
                return;
            }
            if (_state == ProbeState.Connecting && _client!.GetInt16("Connected") == 1 && Native.GetWindow(_pane, 5) != 0)
            {
                Require(Native.GetClientRect(_pane, out var rect), "Read RDP container size");
                _width = rect.Right;
                _window!.Resize(new Size(1040, 690));
                _state = ProbeState.Resizing;
                Console.WriteLine("PASS RDP ActiveX connected and created an HWND inside the AwAUI child");
            }
            if (_state == ProbeState.Resizing && Native.GetClientRect(_pane, out var size) && size.Right > _width)
            {
                _page.Hide(true);
                _state = ProbeState.Hiding;
            }
            if (_state == ProbeState.Hiding && !Native.IsWindowVisible(_pane))
            {
                Require(_client!.GetInt16("Connected") == 1, "RDP stays connected while its view is hidden");
                _page.Hide(false);
                _state = ProbeState.Showing;
            }
            if (_state == ProbeState.Showing && Native.IsWindowVisible(_pane))
            {
                Require(_client!.GetInt16("Connected") == 1, "RDP stays connected after restoring its view");
                Console.WriteLine("PASS resize and hide/show preserved the RDP connection");
                Result = 0;
                End();
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            End();
        }
        finally { _inTick = false; }
    }

    private void Activate()
    {
        int hr = Native.AtlAxCreateControlEx(ClientClass, _pane, 0, out var container, out var control, Guid.Empty, 0);
        try
        {
            Check(hr);
            var wrapper = _wrappers.GetOrCreateObjectForComInstance(control, CreateObjectFlags.None);
            _client = new Automation((IDispatchAbi)wrapper);
            _client.PutString("Server", "127.0.0.1");
            _client.PutString("UserName", "probe");
            _client.PutInt32("DesktopWidth", 800);
            _client.PutInt32("DesktopHeight", 600);
            _client.GetObject("AdvancedSettings9", _wrappers).PutInt32("RDPPort", int.Parse(Required("MR_COM_RDP_PORT")));
            nint password = Marshal.StringToBSTR(Required("MR_COM_RDP_PASSWORD"));
            try { Check(((IRdpPassword)wrapper).PutClearTextPassword(password)); }
            finally { Marshal.ZeroFreeBSTR(password); }
            _client.Call("Connect");
            Console.WriteLine("PASS generated COM called IDispatch and IMsTscNonScriptable on the RDP control");
        }
        finally
        {
            if (control != 0)
                Marshal.Release(control);
            if (container != 0)
                Marshal.Release(container);
        }
    }

    private void End()
    {
        if (_timerId != 0)
        {
            Native.KillTimer(_top, _timerId);
            _timerId = 0;
        }
        try
        {
            if (_client is not null && _client.GetInt16("Connected") != 0)
                _client.Call("Disconnect");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            Result = 1;
        }
        finally { _window?.Close(); }
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Missing {name}");
    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
    internal static void Check(int hr)
    {
        if (hr < 0) throw new COMException($"COM HRESULT 0x{hr:X8}", hr);
    }
}

internal sealed class RdpPage : Component
{
    private readonly State<nint> _handle = new((nint)0);
    private readonly State<bool> _hidden = new(false);
    internal void Attach(nint handle) => _handle.Value = handle;
    internal void Hide(bool hidden) => _hidden.Value = hidden;

    protected override Node Build()
    {
        var handle = _handle.Value;
        return new Div
        {
            Style = "position: relative; width: 100%; height: 100%;",
            Children = handle == 0
                ? [new Text("Starting RDP session")]
                : [new NativeViewHost(new NativeViewHandle(handle))
                    {
                        Style = "position: absolute; left: 0; top: 0; width: 100%; height: 100%;",
                        SuppressNativeView = _hidden.Value,
                    }],
        };
    }
}
