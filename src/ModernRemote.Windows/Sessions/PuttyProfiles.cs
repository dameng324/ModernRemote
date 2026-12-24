using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ModernRemote.Sessions;

internal static class PuttyProfiles
{
    private const string SessionsPath = @"Software\SimonTatham\PuTTY\Sessions";

    internal static void Validate(string name, bool explicitHostKey)
    {
        var named = name.Length != 0;
        using var profile = Registry.CurrentUser.OpenSubKey($@"{SessionsPath}\{RegistryKey(named ? name : "Default Settings")}");
        if (profile is null && named)
            throw new InvalidOperationException($"找不到 PuTTY 会话「{name}」。请在当前 Windows 用户下保存对应会话，或清空连接属性中的会话名称。");
        if (explicitHostKey && profile?.GetValue("SSHManualHostKeys") is string { Length: > 0 })
            throw new InvalidOperationException("PuTTY 会话已配置手动信任的主机密钥。请将指纹统一配置在连接属性或 PuTTY 会话中。");
    }

    private static string RegistryKey(string name)
    {
        // PuTTYNG 0.85 uses the Windows ANSI code page for the -load argument and escapes its bytes.
        var ansi = Marshal.StringToCoTaskMemAnsi(name);
        try
        {
            if (Marshal.PtrToStringAnsi(ansi) != name || name.Any(char.IsControl))
                throw new ArgumentException("此 PuTTY 会话名称无法通过当前 Windows 代码页加载，请改用兼容的会话名称。");

            var key = new StringBuilder();
            for (int index = 0; ; index++)
            {
                var value = Marshal.ReadByte(ansi, index);
                if (value == 0)
                    break;
                if (value <= ' ' || value > '~' || value is (byte)'\\' or (byte)'*' or (byte)'?' or (byte)'%' || index == 0 && value == '.')
                    key.Append('%').Append(value.ToString("X2"));
                else
                    key.Append((char)value);
            }
            return key.ToString();
        }
        finally { Marshal.FreeCoTaskMem(ansi); }
    }
}
