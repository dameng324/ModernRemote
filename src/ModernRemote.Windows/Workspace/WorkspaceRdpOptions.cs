using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private static readonly (string Value, string Label)[] RdpSections =
        [("display", "显示与声音"), ("connection", "连接与网关"), ("devices", "本地资源"), ("performance", "画质与性能")];
    private static readonly (string Value, string Label)[] DriveModes = [("off", "关闭"), ("all", "全部"), ("selected", "指定盘符")];
    private static readonly (string Value, string Label)[] PerformanceModes = [("default", "系统默认"), ("on", "开启"), ("off", "关闭")];
    private static readonly (string Value, string Label)[] ColorDepths =
        [("default", "系统默认"), ("32", "32 位"), ("24", "24 位"), ("16", "16 位"), ("15", "15 位"), ("8", "8 位")];
    private static readonly (string Value, string Label)[] DisplayModes = Options<RdpDisplayMode>(DisplayModeLabel);
    private static readonly (string Value, string Label)[] ServerAuthenticationModes = Options<RdpServerAuthentication>(ServerAuthenticationLabel);
    private static readonly (string Value, string Label)[] GatewayModes = Options<RdpGatewayMode>(GatewayModeLabel);
    private static readonly (string Value, string Label)[] GatewayAuthenticationModes = Options<RdpGatewayAuthentication>(GatewayAuthenticationLabel);
    private static readonly (string Value, string Label)[] AudioPlaybackModes = Options<RdpAudioPlayback>(AudioPlaybackLabel);
    private static readonly (string Value, string Label)[] AudioQualityModes = Options<RdpAudioQuality>(AudioQualityLabel);

    private static (string Value, string Label)[] Options<T>(Func<T, string> label) where T : struct, Enum
        => Enum.GetValues<T>().Select(value => (value.ToString(), label(value))).ToArray();

    private void SetGatewayAuthentication(ConnectionDraft draft, string value)
    {
        draft.GatewayAuthentication = Enum.Parse<RdpGatewayAuthentication>(value);
        draft.RememberGatewayPassword = false;
        draft.GatewayPassword = "";
        ResetPasswordAccess();
    }

    private void SetDriveMode(ConnectionDraft draft, string value)
    {
        draft.Drives = value switch { "selected" => null, "all" => true, _ => false };
        draft.DriveLetters = value == "selected" ? draft.DriveLetters ?? "" : null;
        if (_notice == InvalidRdpDriveLetters)
            _notice = "";
    }

    private static string PerformanceMode(bool? value) => value switch { true => "on", false => "off", _ => "default" };
    private static bool? ParsePerformanceMode(string value) => value switch { "on" => true, "off" => false, _ => null };
}
