using System.Runtime.InteropServices;
using ModernRemote.Storage;

namespace ModernRemote.Sessions;

internal static class RdpOptions
{
    internal const int ConnectionTimeoutSeconds = 60;

    internal static void Apply(Automation client, ComWrappers wrappers, ConnectionTarget target,
        string? hostPassword = null, string? gatewayPassword = null, (int Width, int Height)? viewport = null)
    {
        var display = target.RdpDisplay;
        var initialSize = display.Mode == RdpDisplayMode.Fixed ? (display.Width, display.Height) : viewport;
        if (initialSize is { } size)
        {
            client.PutInt32("DesktopWidth", size.Width);
            client.PutInt32("DesktopHeight", size.Height);
        }
        using (var settings = client.GetObject("AdvancedSettings9", wrappers))
        {
            settings.PutInt32("RDPPort", target.Port);
            settings.PutInt32("overallConnectionTimeout", ConnectionTimeoutSeconds);
            settings.PutUInt32("AuthenticationLevel", (uint)target.RdpServerAuthentication);
            settings.PutBoolean("EnableCredSspSupport", true);
            settings.PutBoolean("SmartSizing", true);
            settings.PutBoolean("ConnectToAdministerServer", target.RdpAdminSession);
            if (target.RdpLoadBalanceInfo.Length != 0)
                settings.PutByteString("LoadBalanceInfo", RdpRoutingToken.Encoding.GetBytes(target.RdpLoadBalanceInfo + "\r\n"));
            settings.PutBoolean("RedirectClipboard", target.RedirectClipboard);
            settings.PutBoolean("RedirectDrives", target.RedirectDrives);
            settings.PutBoolean("RedirectPrinters", target.RedirectPrinters);
            settings.PutBoolean("RedirectPorts", target.RedirectPorts);
            settings.PutBoolean("RedirectSmartCards", target.RedirectSmartCards);
            settings.PutUInt32("AudioQualityMode", (uint)target.RdpAudioQuality);
        }

        using (var secured = client.GetObject("SecuredSettings2", wrappers))
        {
            secured.PutInt32("AudioRedirectionMode", (int)target.RdpAudioPlayback);
            if (target.RedirectKeys)
                secured.PutInt32("KeyboardHookMode", 1); // Apply Windows shortcut keys to the remote session.
        }

        using var gateway = client.GetObject("TransportSettings", wrappers);
        gateway.PutUInt32("GatewayUsageMethod", target.GatewayMode switch
        {
            RdpGatewayMode.Never => 0,
            RdpGatewayMode.Always => 1,
            RdpGatewayMode.Detect => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        });
        if (target.GatewayMode != RdpGatewayMode.Never)
        {
            gateway.PutString("GatewayHostname", target.Gateway);
            gateway.PutUInt32("GatewayProfileUsageMethod", 1); // Explicit settings.
            ApplyGatewayAuthentication(client, wrappers, target, hostPassword, gatewayPassword);
        }
    }

    private static void ApplyGatewayAuthentication(Automation client, ComWrappers wrappers, ConnectionTarget target,
        string? hostPassword, string? gatewayPassword)
    {
        if (target.GatewayAuthentication == RdpGatewayAuthentication.Prompt)
            return;

        using var settings = client.GetObject("TransportSettings2", wrappers);
        if (target.GatewayAuthentication == RdpGatewayAuthentication.SmartCard)
        {
            settings.PutUInt32("GatewayCredSharing", 0);
            settings.PutUInt32("GatewayCredsSource", 1);
            settings.PutUInt32("GatewayUserSelectedCredsSource", 1);
            return;
        }

        var sameAsHost = target.GatewayAuthentication == RdpGatewayAuthentication.SameAsHost;
        var user = sameAsHost ? target.User : target.GatewayUser;
        var domain = sameAsHost ? target.Domain : target.GatewayDomain;
        var password = sameAsHost ? hostPassword : gatewayPassword;
        settings.PutUInt32("GatewayCredsSource", 0);
        settings.PutUInt32("GatewayUserSelectedCredsSource", 0);
        // Sharing is a single system prompt. The control takes explicit web credentials with sharing off.
        settings.PutUInt32("GatewayCredSharing", sameAsHost && password is null ? 1u : 0u);
        if (user.Length != 0)
            settings.PutString("GatewayUsername", user);
        if (domain.Length != 0)
            settings.PutString("GatewayDomain", domain);
        if (password is not null)
            settings.PutPassword("GatewayPassword", password);
    }
}
