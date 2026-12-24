using System.Runtime.InteropServices;
using ModernRemote.Storage;

namespace ModernRemote.Sessions;

internal static class RdpOptions
{
    internal const int ConnectionTimeoutSeconds = 60;

    internal static void Apply(Automation client, ComWrappers wrappers, ConnectionTarget target)
    {
        using (var settings = client.GetObject("AdvancedSettings9", wrappers))
        {
            settings.PutInt32("RDPPort", target.Port);
            settings.PutInt32("overallConnectionTimeout", ConnectionTimeoutSeconds);
            settings.PutBoolean("SmartSizing", true);
            settings.PutBoolean("RedirectClipboard", target.RedirectClipboard);
            settings.PutBoolean("RedirectDrives", target.RedirectDrives);
            settings.PutBoolean("RedirectPrinters", target.RedirectPrinters);
            settings.PutBoolean("RedirectPorts", target.RedirectPorts);
            settings.PutBoolean("RedirectSmartCards", target.RedirectSmartCards);
        }

        if (target.RedirectKeys)
        {
            using var secured = client.GetObject("SecuredSettings2", wrappers);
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
        }
    }
}
