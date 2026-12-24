using System.Diagnostics;
using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using Forms = System.Windows.Forms;
using UiButton = AwAUI.Controls.Button;
using UiSize = AwAUI.Size;

namespace ModernRemote.Validation;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        var result = AwAppBuilder.Create().Run<ProbeApplication>(args);
        return ProbeApplication.NativeExitCode ?? result;
    }
}

public sealed class ProbeApplication : AwAUI.UI.Application
{
    internal static int? NativeExitCode { get; private set; }

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is not DesktopApplicationLifetime desktop)
            return;

        var page = new SessionProbePage();
        var window = new Window(new WindowOptions { Title = "ModernRemote Native Host Probe", Size = new UiSize(880, 600) })
        {
            Content = page,
        };
        if (Environment.GetEnvironmentVariable("MODERNREMOTE_PROBE_MODE") == "native"
            && Environment.GetEnvironmentVariable("AWAUI_PLATFORM") != "headless")
        {
            NativeExitCode = 1;
            window.Opened += opened => { _ = RunNativeAsync(opened, page); };
        }
        desktop.MainWindow = window;
    }

    private static async Task RunNativeAsync(Window window, SessionProbePage page)
    {
        try
        {
            using var rig = new WindowsProbe(window, page);
            await rig.RunAsync();
            NativeExitCode = 0;
            Console.WriteLine("PASS native session hosting");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
        }
        finally
        {
            window.Close();
        }
    }
}

internal sealed class SessionProbePage : Component
{
    private readonly State<bool> _sshSelected = new(false);
    private readonly State<(nint Rdp, nint Ssh)> _views = new(((nint)0, (nint)0));

    internal void Attach(nint rdp, nint ssh) => _views.Value = (rdp, ssh);
    internal void SelectSsh(bool selected) => _sshSelected.Value = selected;

    protected override Node Build()
    {
        var sshSelected = _sshSelected.Value;
        var views = _views.Value;
        var caption = sshSelected ? "SSH session" : "RDP session";
        return new Div
        {
            Style = "display: flex; flex-direction: column; width: 100%; height: 100%; background: #f6f8fb; color: #172134;",
            Children =
            [
                new Div
                {
                    Style = "display: flex; gap: 8px; padding: 12px; align-items: center;",
                    Children =
                    [
                        new UiButton { Class = "rdp-tab", OnClick = _ => SelectSsh(false), Children = [new Text("RDP")] },
                        new UiButton { Class = "ssh-tab", OnClick = _ => SelectSsh(true), Children = [new Text("SSH")] },
                        new Span { Class = "session-caption", Children = [new Text(caption)] },
                    ],
                },
                new Div
                {
                    Style = "position: relative; flex: 1; min-height: 0; margin: 0 12px 12px; background: #25334b; color: #fff;",
                    Children = views == default
                        ? [new Div { Class = "session-placeholder", Style = "padding: 20px;", Children = [new Text($"{caption} preview")] }]
                        : [
                            Native(views.Rdp, "rdp-view", sshSelected),
                            Native(views.Ssh, "ssh-view", !sshSelected),
                        ],
                },
            ],
        };
    }

    private static NativeViewHost Native(nint handle, string key, bool hidden) => new(new NativeViewHandle(handle))
    {
        Key = key,
        Style = "position: absolute; left: 0; top: 0; width: 100%; height: 100%;",
        SuppressNativeView = hidden,
    };
}

internal sealed class WindowsProbe(Window window, SessionProbePage page) : IDisposable
{
    private readonly Forms.Form _parking = new();
    private readonly Forms.Panel _rdpPane = new() { Size = new System.Drawing.Size(600, 380) };
    private readonly Forms.Panel _sshPane = new() { Size = new System.Drawing.Size(600, 380) };
    private readonly RdpHost _rdp = new() { Dock = Forms.DockStyle.Fill };
    private Process? _putty;
    private dynamic? _client;
    private nint _terminalHandle;

    internal async Task RunAsync()
    {
        _parking.Controls.Add(_rdpPane);
        _parking.Controls.Add(_sshPane);
        _rdpPane.Controls.Add(_rdp);
        _ = _parking.Handle;
        _ = _rdp.Handle;
        _client = _rdp.GetOcx();
        page.Attach(_rdpPane.Handle, _sshPane.Handle);

        var top = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("No HWND");
        await WaitForAsync(() => IsHosted(_rdpPane.Handle, top) && IsHosted(_sshPane.Handle, top));
        Require(IsWindowVisible(_rdpPane.Handle) && !IsWindowVisible(_sshPane.Handle), "initial RDP surface visibility");
        Require(_rdp.Handle != 0 && GetParent(_rdp.Handle) == _rdpPane.Handle, "RDP ActiveX HWND created in the hosted panel");
        Console.WriteLine("PASS native parent chains and ActiveX activation");

        bool connecting = int.TryParse(Environment.GetEnvironmentVariable("MODERNREMOTE_PROBE_RDP_PORT"), out int port);
        if (connecting)
        {
            StartRdp(port);
            await WaitForAsync(() => (int)_client!.Connected == 1, 25);
            Console.WriteLine("PASS RDP ActiveX connected");
        }

        page.SelectSsh(true);
        await WaitForAsync(() => IsWindowVisible(_sshPane.Handle) && !IsWindowVisible(_rdpPane.Handle));
        StartSsh();
        await WaitForAsync(() =>
        {
            _terminalHandle = FindWindowEx(_sshPane.Handle, 0, "PuTTY", null);
            return _terminalHandle != 0 && IsWindowVisible(_terminalHandle);
        }, 12);
        Console.WriteLine("PASS PuTTYNG child HWND hosted");

        int originalWidth = _sshPane.Width;
        window.Resize(new UiSize(1080, 680));
        await WaitForAsync(() => _sshPane.Width > originalWidth);
        // The Windows adapter forwards Move/Resize to the terminal. Set its client area explicitly here.
        Require(MoveWindow(_terminalHandle, 0, 0, _sshPane.Width, _sshPane.Height, true), "PuTTYNG resize");
        Require(GetClientRect(_terminalHandle, out var dimensions) && dimensions.Right > originalWidth, "PuTTYNG client width updated");
        Console.WriteLine("PASS resized AwAUI host and PuTTYNG client surface");

        for (int pass = 0; pass < 3; pass++)
        {
            page.SelectSsh(false);
            await WaitForAsync(() => IsWindowVisible(_rdpPane.Handle) && !IsWindowVisible(_sshPane.Handle));
            if (connecting)
                Require((int)_client!.Connected == 1, "RDP stayed connected while hidden");
            page.SelectSsh(true);
            await WaitForAsync(() => IsWindowVisible(_terminalHandle) && !IsWindowVisible(_rdpPane.Handle));
            Require(FindWindowEx(_sshPane.Handle, 0, "PuTTY", null) == _terminalHandle && !_putty!.HasExited, "PuTTYNG process and HWND persisted");
        }
        Console.WriteLine("PASS three tab round trips preserve the RDP and PuTTYNG hosts");

        if (connecting && int.TryParse(Environment.GetEnvironmentVariable("MODERNREMOTE_PROBE_HOLD"), out int hold))
            await Task.Delay(TimeSpan.FromSeconds(hold));
    }

    private void StartRdp(int port)
    {
        dynamic client = _client!;
        client.Server = "127.0.0.1";
        client.UserName = "probe";
        client.DesktopWidth = 800;
        client.DesktopHeight = 600;
        client.AdvancedSettings9.RDPPort = port;
        client.AdvancedSettings9.ClearTextPassword = Required("MODERNREMOTE_PROBE_PASSWORD");
        client.Connect();
    }

    private void StartSsh()
    {
        var info = new ProcessStartInfo(Required("MODERNREMOTE_PROBE_PUTTY")) { UseShellExecute = false };
        info.ArgumentList.Add("-hwndparent");
        info.ArgumentList.Add(_sshPane.Handle.ToString());
        if (Environment.GetEnvironmentVariable("MODERNREMOTE_PROBE_SSH_PORT") is { } port)
        {
            foreach (var arg in new[] { "-ssh", "-P", port, "-hostkey", Required("MODERNREMOTE_PROBE_HOSTKEY"), "-pwfile", Required("MODERNREMOTE_PROBE_PASSWORD_FILE"), "probe@127.0.0.1" })
                info.ArgumentList.Add(arg);
        }
        else
        {
            info.ArgumentList.Add("-raw");
            info.ArgumentList.Add("-P");
            info.ArgumentList.Add("1");
            info.ArgumentList.Add("127.0.0.1");
        }
        _putty = Process.Start(info) ?? throw new InvalidOperationException("Could not start PuTTYNG");
    }

    private static string Required(string key) => Environment.GetEnvironmentVariable(key) ?? throw new InvalidOperationException($"Missing {key}");

    private static async Task WaitForAsync(Func<bool> check, int seconds = 5)
    {
        var clock = Stopwatch.StartNew();
        while (!check())
        {
            if (clock.Elapsed.TotalSeconds >= seconds)
                throw new TimeoutException("Native host observation did not reach the expected state.");
            await Task.Delay(75);
        }
    }

    private static void Require(bool condition, string step)
    {
        if (!condition)
            throw new InvalidOperationException(step);
    }

    private static bool IsHosted(nint child, nint top) => GetParent(GetParent(child)) == top;

    public void Dispose()
    {
        page.Attach(0, 0);
        if (_putty is { } putty)
        {
            if (!putty.HasExited)
            {
                putty.Kill();
                putty.WaitForExit(3000);
            }
            putty.Dispose();
        }
        if (_client is not null && (int)_client!.Connected != 0)
            _client.Disconnect();
        _parking.Dispose();
    }

    private sealed class RdpHost() : Forms.AxHost("A0C63C30-F08D-4AB4-907C-34905D770C7D");

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern nint GetParent(nint window);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string className, string? caption);
    [DllImport("user32.dll")]
    private static extern bool MoveWindow(nint window, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint window, out Rect rect);
}
