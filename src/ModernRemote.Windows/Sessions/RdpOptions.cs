using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using ModernRemote.Storage;

namespace ModernRemote.Sessions;

internal readonly record struct RdpDisplayScale(uint DesktopPercent, uint DevicePercent)
{
    internal static RdpDisplayScale FromDpi(uint dpi)
    {
        var desktop = (uint)Math.Clamp((dpi * 100UL + 48) / 96, 100UL, 500UL);
        // RDP accepts three device-scale values. Choose the closest supported value.
        var device = desktop switch { < 120 => 100u, < 160 => 140u, _ => 180u };
        return new(desktop, device);
    }
}

internal static class RdpOptions
{
    internal const int ConnectionTimeoutSeconds = 60;
    private const int DisableWallpaper = 0x01, DisableThemes = 0x08, EnableFontSmoothing = 0x80, EnableDesktopComposition = 0x100;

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
            settings.PutInt32("MinutesToIdleTimeout", target.RdpIdleMinutes);
            settings.PutUInt32("AuthenticationLevel", (uint)target.RdpServerAuthentication);
            settings.PutBoolean("EnableCredSspSupport", true);
            settings.PutBoolean("SmartSizing", true);
            settings.PutBoolean("ConnectToAdministerServer", target.RdpAdminSession);
            if (target.RdpLoadBalanceInfo.Length != 0)
                settings.PutByteString("LoadBalanceInfo", RdpRoutingToken.Encoding.GetBytes(target.RdpLoadBalanceInfo + "\r\n"));
            settings.PutBoolean("RedirectClipboard", target.RedirectClipboard);
            settings.PutBoolean("RedirectDrives", target.RedirectDrives && target.RedirectDriveLetters is null);
            settings.PutBoolean("RedirectPrinters", target.RedirectPrinters);
            settings.PutBoolean("RedirectPorts", target.RedirectPorts);
            settings.PutBoolean("RedirectSmartCards", target.RedirectSmartCards);
            settings.PutUInt32("AudioQualityMode", (uint)target.RdpAudioQuality);
            ApplyPerformance(client, settings, target.RdpPerformance);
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

    internal static void ApplyDisplayScale(IRdpExtendedSettings settings, RdpDisplayScale scale)
    {
        SetExtendedScale(settings, "DesktopScaleFactor", scale.DesktopPercent);
        SetExtendedScale(settings, "DeviceScaleFactor", scale.DevicePercent);
    }

    private static void SetExtendedScale(IRdpExtendedSettings settings, string property, uint percent)
    {
        var name = Marshal.StringToBSTR(property);
        try
        {
            var value = new Variant { Type = (ushort)VarEnum.VT_UI4, UInt32 = percent };
            Native.Check(settings.PutProperty(name, value));
        }
        finally { Marshal.FreeBSTR(name); }
    }

    internal static void ApplyDriveSelection(IRdpDriveAccess client, ComWrappers wrappers, string selected)
    {
        Native.Check(client.PutRedirectDynamicDrives(0));
        var requested = selected.Split(',').Select(letter => letter[0]).ToHashSet();
        var missing = new HashSet<char>(requested);
        ReadDrives(client, wrappers, (drive, name) =>
        {
            var letter = name.Length >= 2 && name[1] == ':' ? char.ToUpperInvariant(name[0]) : '\0';
            Native.Check(drive.PutRedirectionState(requested.Contains(letter) ? (short)-1 : (short)0));
            missing.Remove(letter);
        });
        if (missing.Count != 0)
            throw new InvalidOperationException($"找不到本机驱动器 {string.Join("、", missing.Order().Select(letter => $"{letter}:"))}。请核对连接属性或接入对应驱动器。");
    }

    internal static void ReadDrives(IRdpDriveAccess client, ComWrappers wrappers, Action<IRdpDrive, string> visit)
    {
        Native.Check(client.GetDriveCollection(out var pointer));
        var collection = Wrap<IRdpDriveCollection>(pointer, wrappers);
        try
        {
            Native.Check(collection.GetDriveCount(out var count));
            for (uint index = 0; index < count; index++)
            {
                Native.Check(collection.GetDriveByIndex(index, out pointer));
                var drive = Wrap<IRdpDrive>(pointer, wrappers);
                try
                {
                    Native.Check(drive.GetName(out var name));
                    try { visit(drive, Marshal.PtrToStringBSTR(name)); }
                    finally { Marshal.FreeBSTR(name); }
                }
                finally { ((ComObject)(object)drive).FinalRelease(); }
            }
        }
        finally { ((ComObject)(object)collection).FinalRelease(); }
    }

    private static T Wrap<T>(nint pointer, ComWrappers wrappers) where T : class
    {
        try { return (T)wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(pointer); }
    }

    private static void ApplyPerformance(Automation client, Automation settings, RdpPerformance performance)
    {
        if (performance.ColorDepth is { } depth)
            client.PutInt32("ColorDepth", depth);
        if (performance.CacheBitmaps is { } cache)
            // The automation type library uses this spelling of BitmapPersistence.
            settings.PutInt32("BitmapPeristence", cache ? 1 : 0);

        if (performance is { Wallpaper: null, Themes: null, FontSmoothing: null, DesktopComposition: null })
            return;

        var flags = settings.GetInt32("PerformanceFlags");
        flags = SetFlag(flags, DisableWallpaper, !performance.Wallpaper);
        flags = SetFlag(flags, DisableThemes, !performance.Themes);
        flags = SetFlag(flags, EnableFontSmoothing, performance.FontSmoothing);
        flags = SetFlag(flags, EnableDesktopComposition, performance.DesktopComposition);
        settings.PutInt32("PerformanceFlags", flags);
    }

    private static int SetFlag(int flags, int mask, bool? enabled) => enabled switch
    {
        true => flags | mask,
        false => flags & ~mask,
        null => flags,
    };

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
