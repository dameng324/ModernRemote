using System.Globalization;
using Microsoft.Win32;
using ModernRemote.Sessions;

namespace ModernRemote.Storage;

internal static class TerminalMigration
{
    internal const string PuttySettings = "PuTTY";
    internal const string HostTrust = "HostKey";
    internal const string Imported = "Imported";
    private static readonly Lazy<bool> DefaultPuttyProfile = new(HasCustomPuttyDefaults);

    internal static ConnectionEntry Upgrade(ConnectionEntry entry)
    {
        if (entry.Folder || entry.Protocol is not ("SSH" or "SSH2"))
            return entry;

        var host = entry.Host?.Trim() ?? "";
        var port = entry.Port ?? 22;
        var hostType = Uri.CheckHostName(host);
        string? command = null;
        if (hostType != UriHostNameType.Unknown && !host.StartsWith('-') && port is >= 1 and <= 65535
            && !host.Any(char.IsControl) && entry.User?.Any(char.IsControl) != true)
        {
            try
            {
                if (hostType == UriHostNameType.Dns)
                    host = new IdnMapping().GetAscii(host);
                host = host.Trim('[', ']');
                var user = string.IsNullOrWhiteSpace(entry.User) ? "" : $" -l {TerminalLaunch.Quote(entry.User)}";
                var strict = string.IsNullOrWhiteSpace(entry.SshHostKey) ? "" : " -o StrictHostKeyChecking=yes";
                command = $"ssh{strict} -p {port}{user} -- {TerminalLaunch.Quote(host)}";
            }
            catch (ArgumentException) { }
        }
        return entry with
        {
            Protocol = ConnectionTarget.TerminalProtocol,
            TerminalCommand = command,
            TerminalReview = !string.IsNullOrWhiteSpace(entry.SshHostKey) ? HostTrust
                : entry.PuttySession is not null || DefaultPuttyProfile.Value ? PuttySettings : null,
        };
    }

    internal static ConnectionEntry ReviewImport(ConnectionEntry entry) => entry.Protocol == ConnectionTarget.TerminalProtocol && !entry.Folder
        ? entry with { TerminalReview = !string.IsNullOrWhiteSpace(entry.SshHostKey) ? HostTrust : entry.TerminalReview ?? Imported }
        : Upgrade(entry);

    internal static string? ReviewMessage(ConnectionTarget target) => target.TerminalReview switch
    {
        HostTrust => "请核对旧主机指纹并在 OpenSSH 的 known_hosts 中登记公钥，然后确认迁移。",
        PuttySettings => "此项使用旧 PuTTY 设置。请核对启动命令、身份验证及跳板后保存。",
        Imported => "请核对导入的启动命令和起始目录，然后保存。",
        null => null,
        _ => "请核对终端启动配置后保存。",
    };

    private static bool HasCustomPuttyDefaults()
    {
        try
        {
            using var profile = Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions\Default%20Settings");
            return profile?.GetValue("ProxyMethod") is int method && method != 0
                || profile?.GetValue("SSHManualHostKeys") is string { Length: > 0 }
                || profile?.GetValue("PublicKeyFile") is string { Length: > 0 };
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException) { return true; }
    }
}
