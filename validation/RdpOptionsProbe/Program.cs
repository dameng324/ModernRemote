using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using ModernRemote.Sessions;
using ModernRemote.Storage;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        const string clientClass = "{A0C63C30-F08D-4AB4-907C-34905D770C7D}";
        Native.Check(Native.OleInitialize(0));
        var host = Native.CreateWindowEx(0, "STATIC", "", 0x80000000, 0, 0, 640, 480, 0, 0, 0, 0);
        try
        {
            if (host == 0 || !Native.AtlAxWinInit())
                throw new Win32Exception("Could not create the hidden RDP settings probe.");
            var result = Native.AtlAxCreateControlEx(clientClass, host, 0, out var container, out var control, Guid.Empty, 0);
            try
            {
                Native.Check(result);
                var wrappers = new StrategyBasedComWrappers();
                CheckRdpEvents(wrappers);
                var instance = wrappers.GetOrCreateObjectForComInstance(control, CreateObjectFlags.UniqueInstance);
                using var client = new Automation((IDispatchAbi)instance);
                var owner = (IRdpWindowOwner)instance;
                Native.Check(owner.PutUiParentWindowHandle(host));
                Native.Check(owner.GetUiParentWindowHandle(out var dialogOwner));
                Require(dialogOwner == host, "the control owns modal dialogs through the supplied window");
                using (var advanced = client.GetObject("AdvancedSettings9", wrappers))
                {
                    Console.WriteLine($"Windows ActiveX defaults: AuthenticationLevel={advanced.GetInt32("AuthenticationLevel")}, EnableCredSspSupport={advanced.GetBoolean("EnableCredSspSupport")}");
                    Console.WriteLine($"Windows ActiveX graphics defaults: ColorDepth={client.GetInt32("ColorDepth")}, PerformanceFlags={advanced.GetInt32("PerformanceFlags")}, BitmapPeristence={advanced.GetInt32("BitmapPeristence")}");
                }
                CheckOptions(client, wrappers);
                CheckPerformance(client, wrappers);
                CheckDriveSelection(client, (IRdpDriveAccess)instance, wrappers, args.SingleOrDefault());
            }
            finally
            {
                if (control != 0) Marshal.Release(control);
                if (container != 0) Marshal.Release(container);
            }
        }
        finally
        {
            if (host != 0) Native.DestroyWindow(host);
            Native.OleUninitialize();
        }
    }

    private static void CheckDriveSelection(Automation client, IRdpDriveAccess access, ComWrappers wrappers, string? requested)
    {
        var names = new List<string>();
        RdpOptions.ReadDrives(access, wrappers, (_, name) => names.Add(name));
        var selection = requested ?? RdpDriveSelection.Normalize(names.First(name => name.Length >= 2 && name[1] == ':')[..2]);
        Require(selection is { Length: 1 }, "drive selection probe requires one drive letter");
        var target = new ConnectionTarget("Drive probe", "RDP", "localhost", 3389) { RedirectDriveLetters = selection };
        RdpOptions.Apply(client, wrappers, target);
        RdpOptions.ApplyDriveSelection(access, wrappers, selection!);
        var redirected = new List<string>();
        RdpOptions.ReadDrives(access, wrappers, (drive, name) =>
        {
            Native.Check(drive.GetRedirectionState(out var enabled));
            if (enabled != 0)
                redirected.Add(name);
        });
        using var settings = client.GetObject("AdvancedSettings9", wrappers);
        Native.Check(access.GetRedirectDynamicDrives(out var dynamicDrives));
        Require(settings.GetBoolean("RedirectDrives") && dynamicDrives == 0
            && redirected is [var selected] && selected.StartsWith(selection + ":", StringComparison.OrdinalIgnoreCase),
            "the selection must enable only its drive, with dynamic redirection off");
        Console.WriteLine($"PASS ActiveX enabled only selected drive {selection}: ({names.Count} enumerated)");
        RdpOptions.Apply(client, wrappers, target with { RedirectDriveLetters = null });
        RdpOptions.ReadDrives(access, wrappers, (drive, _) =>
        {
            Native.Check(drive.GetRedirectionState(out var enabled));
            Require(enabled == 0, "turning off drive redirection clears each drive");
        });

        var missing = Enumerable.Range('A', 26).Select(value => (char)value)
            .FirstOrDefault(letter => !names.Any(name => name.StartsWith(letter + ":", StringComparison.OrdinalIgnoreCase)));
        if (missing == '\0')
            return;
        try { RdpOptions.ApplyDriveSelection(access, wrappers, missing.ToString()); }
        catch (InvalidOperationException error) when (error.Message.Contains($"{missing}:", StringComparison.Ordinal))
        {
            Console.WriteLine("PASS missing drive is reported before connecting");
            return;
        }
        throw new InvalidOperationException("A missing selected drive should prevent the connection.");
    }

    private static unsafe void CheckRdpEvents(ComWrappers wrappers)
    {
        var events = new List<(RdpEvent Event, int Code)>();
        var unknown = wrappers.GetOrCreateComInterfaceForObject(new RdpEvents((kind, code) => events.Add((kind, code))),
            CreateComInterfaceFlags.None);
        try
        {
            var eventId = RdpEvents.Id;
            Native.Check(Marshal.QueryInterface(unknown, in eventId, out var dispatch));
            try
            {
                // IDispatch::Invoke follows IUnknown and the three type/name methods in the COM vtable.
                var invoke = (delegate* unmanaged[Stdcall]<nint, int, Guid*, uint, ushort, DispatchArgs*, nint, nint, nint, int>)
                    (*(nint**)dispatch)[6];
                var iidNull = Guid.Empty;
                DispatchArgs args = default;
                Native.Check(invoke(dispatch, 2, &iidNull, 0, 1, &args, 0, 0, 0));
                Require(events.Count == 0, "OnConnected does not signal a completed login");
                args.Count = 1;
                Native.Check(invoke(dispatch, 3, &iidNull, 0, 1, &args, 0, 0, 0));
                Native.Check(invoke(dispatch, 13, &iidNull, 0, 1, &args, 0, 0, 0));
                Require(events.Count == 0, "argument-bearing dispatches do not signal login or idle timeout");
                args = default;
                Native.Check(invoke(dispatch, 3, &iidNull, 0, 1, &args, 0, 0, 0));
                Native.Check(invoke(dispatch, 13, &iidNull, 0, 1, &args, 0, 0, 0));
                Require(events is [(RdpEvent.LoginComplete, 0), (RdpEvent.IdleTimeout, 0)], "the generated COM sink receives login and idle timeout as distinct events");
            }
            finally { Marshal.Release(dispatch); }
        }
        finally { Marshal.Release(unknown); }
        Console.WriteLine("PASS generated COM sink distinguishes connection, login and idle timeout events");
    }

    private static void CheckOptions(Automation client, ComWrappers wrappers)
    {
        const string gatewayHost = "gateway.example.test";
        var target = new ConnectionTarget("Settings probe", "RDP", "desktop.example.test", 3390, Gateway: gatewayHost,
            RedirectClipboard: false, RedirectDrives: true)
        {
            RedirectPrinters = true, RedirectPorts = true, RedirectSmartCards = true,
        };
        foreach (var (mode, nativeValue) in new[]
        {
            (RdpGatewayMode.Never, 0), (RdpGatewayMode.Always, 1), (RdpGatewayMode.Detect, 2),
        })
        {
            RdpOptions.Apply(client, wrappers, target with { GatewayMode = mode });
            using var gateway = client.GetObject("TransportSettings", wrappers);
            Require(gateway.GetInt32("GatewayUsageMethod") == nativeValue, $"{mode} maps to the correct ActiveX mode");
            if (mode != RdpGatewayMode.Never)
                Require(gateway.GetString("GatewayHostname") == gatewayHost && gateway.GetInt32("GatewayProfileUsageMethod") == 1,
                    "ActiveX uses the configured hostname and explicit profile");
        }
        using var settings = client.GetObject("AdvancedSettings9", wrappers);
        Require(settings.GetInt32("RDPPort") == 3390 && settings.GetBoolean("SmartSizing"), "port and sizing");
        Require(settings.GetInt32("AuthenticationLevel") == 2 && settings.GetBoolean("EnableCredSspSupport"),
            "default RDP asks on server identity failure and negotiates CredSSP");
        Require(settings.GetInt32("overallConnectionTimeout") == RdpOptions.ConnectionTimeoutSeconds, "ActiveX owns its connection timeout");
        foreach (var minutes in new[] { 1, RdpIdleTimeout.MaxMinutes, 0 })
        {
            RdpOptions.Apply(client, wrappers, target with { GatewayMode = RdpGatewayMode.Never, RdpIdleMinutes = minutes });
            Require(settings.GetInt32("MinutesToIdleTimeout") == minutes, "ActiveX idle timeout minutes are applied, including zero to disable");
        }
        Require(!settings.GetBoolean("RedirectClipboard") && settings.GetBoolean("RedirectDrives")
            && settings.GetBoolean("RedirectPrinters") && settings.GetBoolean("RedirectPorts")
            && settings.GetBoolean("RedirectSmartCards"), "enabled and disabled device redirections");
        RdpOptions.Apply(client, wrappers, new("Defaults", "RDP", "desktop.example.test", 3389));
        Require(settings.GetBoolean("RedirectClipboard") && !settings.GetBoolean("RedirectDrives")
            && !settings.GetBoolean("RedirectPrinters") && !settings.GetBoolean("RedirectPorts")
            && !settings.GetBoolean("RedirectSmartCards"), "default device options reset the control");
        Require(!settings.GetBoolean("ConnectToAdministerServer"), "admin session is opt-in");
        RdpOptions.Apply(client, wrappers, target with
        {
            RdpAdminSession = true, RdpDisplay = new(RdpDisplayMode.Fixed, 1440, 900),
            RdpServerAuthentication = RdpServerAuthentication.Require,
        }, viewport: (800, 600));
        Require(settings.GetBoolean("ConnectToAdministerServer"), "admin session is passed to ActiveX");
        Require(client.GetInt32("DesktopWidth") == 1440 && client.GetInt32("DesktopHeight") == 900,
            "fixed resolution overrides the viewport");
        Require(settings.GetInt32("AuthenticationLevel") == 1 && settings.GetBoolean("EnableCredSspSupport"),
            "strict server authentication and CredSSP are passed to ActiveX");
        RdpOptions.Apply(client, wrappers, target, viewport: (800, 600));
        Require(!settings.GetBoolean("ConnectToAdministerServer") && client.GetInt32("DesktopWidth") == 800
            && client.GetInt32("DesktopHeight") == 600, "normal mode uses viewport dimensions and resets admin mode");
        Require(settings.GetInt32("AuthenticationLevel") == 2, "normal mode restores the warning policy");
        using var secured = client.GetObject("SecuredSettings2", wrappers);
        Require(secured.GetInt32("KeyboardHookMode") == 2, "default keyboard mode remains full-screen only");
        foreach (var (playback, quality, expectedPlayback, expectedQuality) in new[]
        {
            (RdpAudioPlayback.Remote, RdpAudioQuality.Medium, 1, 1),
            (RdpAudioPlayback.Disabled, RdpAudioQuality.High, 2, 2),
            (RdpAudioPlayback.Local, RdpAudioQuality.Dynamic, 0, 0),
        })
        {
            RdpOptions.Apply(client, wrappers, target with { RdpAudioPlayback = playback, RdpAudioQuality = quality });
            Require(secured.GetInt32("AudioRedirectionMode") == expectedPlayback
                && settings.GetInt32("AudioQualityMode") == expectedQuality, "RDP audio options round-trip through ActiveX");
        }
        Console.WriteLine("PASS ActiveX audio playback locations and quality modes");
        RdpOptions.Apply(client, wrappers, target with { RedirectKeys = true });
        Require(secured.GetInt32("KeyboardHookMode") == 1, "opted-in shortcuts use the remote keyboard mode");
        using var transport = client.GetObject("TransportSettings2", wrappers);
        var gatewayTarget = target with { GatewayMode = RdpGatewayMode.Always, User = "desktop-user", Domain = "DESKTOP" };
        RdpOptions.Apply(client, wrappers, gatewayTarget with { GatewayAuthentication = RdpGatewayAuthentication.SameAsHost });
        Require(transport.GetInt32("GatewayCredSharing") == 1 && transport.GetInt32("GatewayCredsSource") == 0,
            "same credentials without a stored password use a shared prompt");
        RdpOptions.Apply(client, wrappers, gatewayTarget with { GatewayAuthentication = RdpGatewayAuthentication.SameAsHost }, "fixture-host-password");
        Require(transport.GetInt32("GatewayCredSharing") == 0 && transport.GetString("GatewayUsername") == "desktop-user"
            && transport.GetString("GatewayDomain") == "DESKTOP", "same credentials use the host account when a stored password exists");
        RdpOptions.Apply(client, wrappers, gatewayTarget with
        {
            GatewayAuthentication = RdpGatewayAuthentication.Separate, GatewayUser = "gateway-user", GatewayDomain = "GATEWAY",
        }, "fixture-host-password", "fixture-gateway-password");
        Require(transport.GetInt32("GatewayCredSharing") == 0 && transport.GetInt32("GatewayUserSelectedCredsSource") == 0
            && transport.GetString("GatewayUsername") == "gateway-user" && transport.GetString("GatewayDomain") == "GATEWAY",
            "separate credentials use the gateway account");
        RdpOptions.Apply(client, wrappers, gatewayTarget with { GatewayAuthentication = RdpGatewayAuthentication.SmartCard });
        Require(transport.GetInt32("GatewayCredSharing") == 0 && transport.GetInt32("GatewayCredsSource") == 1
            && transport.GetInt32("GatewayUserSelectedCredsSource") == 1, "smart card remains separate from the desktop password");
        Console.WriteLine("PASS ActiveX gateway modes, credentials, redirection, dimensions, administration and server authentication");
    }

    private static void CheckPerformance(Automation client, ComWrappers wrappers)
    {
        using var settings = client.GetObject("AdvancedSettings9", wrappers);
        var target = new ConnectionTarget("Display probe", "RDP", "desktop.example.test", 3389);
        const int unrelatedFlags = 0x06;
        settings.PutInt32("PerformanceFlags", unrelatedFlags);
        var initialDepth = client.GetInt32("ColorDepth");
        var initialCache = settings.GetInt32("BitmapPeristence");
        RdpOptions.Apply(client, wrappers, target);
        Require(client.GetInt32("ColorDepth") == initialDepth && settings.GetInt32("BitmapPeristence") == initialCache
            && settings.GetInt32("PerformanceFlags") == unrelatedFlags, "missing graphics options preserve existing ActiveX defaults");

        RdpOptions.Apply(client, wrappers, target with { RdpPerformance = new(24, false, false, false, true, true) });
        Require(client.GetInt32("ColorDepth") == 24 && settings.GetInt32("BitmapPeristence") == 0
            && settings.GetInt32("PerformanceFlags") == 0x18f, "explicit display options update the targeted ActiveX settings");
        RdpOptions.Apply(client, wrappers, target with { RdpPerformance = new(32, true, true, true, false, false) });
        Require(client.GetInt32("ColorDepth") == 32 && settings.GetInt32("BitmapPeristence") != 0
            && settings.GetInt32("PerformanceFlags") == unrelatedFlags, "reversing appearance options preserves unrelated bits");
        foreach (var depth in new[] { 8, 15, 16, 24, 32 })
        {
            RdpOptions.Apply(client, wrappers, target with { RdpPerformance = new(ColorDepth: depth) });
            Require(client.GetInt32("ColorDepth") == depth && settings.GetInt32("PerformanceFlags") == unrelatedFlags,
                $"{depth}-bit color is set independently of the performance flags");
        }
        Console.WriteLine("PASS ActiveX color depths, persistent bitmap caching and desktop appearance flags");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }
}
