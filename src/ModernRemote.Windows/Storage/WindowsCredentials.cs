using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Security.Credentials.UI;

namespace ModernRemote.Storage;

internal interface ICredentials
{
    string? Read(Guid id);
    void Save(Guid id, string password);
    void Delete(Guid id);
    Task<bool> VerifyAsync(string message);
    void Copy(string value);
}

internal sealed class WindowsCredentials(Func<nint> owner) : ICredentials
{
    private const uint Generic = 1;
    private const int NotFound = 1168;
    private static string Target(Guid id) => $"ModernRemote/{id:N}";

    public string? Read(Guid id)
    {
        if (!CredRead(Target(id), Generic, 0, out var address))
        {
            var error = Marshal.GetLastWin32Error();
            return error == NotFound ? null : throw new Win32Exception(error);
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(address);
            return Marshal.PtrToStringUni(credential.Blob, checked((int)credential.Size / 2));
        }
        finally { CredFree(address); }
    }

    public void Save(Guid id, string password)
    {
        var size = checked(password.Length * 2);
        if (size > 2560)
            throw new ArgumentException("密码超过 Windows 凭据管理器的长度限制。");
        var blob = Marshal.StringToHGlobalUni(password);
        try
        {
            var value = new Credential { Type = Generic, Target = Target(id), Size = (uint)size, Blob = blob, Persist = 2 };
            if (!CredWrite(ref value, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(blob); }
    }

    public void Delete(Guid id)
    {
        if (!CredDelete(Target(id), Generic, 0) && Marshal.GetLastWin32Error() != NotFound)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public async Task<bool> VerifyAsync(string message)
    {
        var window = owner();
        if (window == 0)
            return false;
        return await UserConsentVerifierInterop.RequestVerificationForWindowAsync(window, message)
            == UserConsentVerificationResult.Verified;
    }

    public void Copy(string value)
    {
        if (!OpenClipboard(owner()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var text = value + '\0';
            var data = GlobalAlloc(2, checked((nuint)text.Length * 2));
            if (data == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var pointer = GlobalLock(data);
                if (pointer == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                Marshal.Copy(text.ToCharArray(), 0, pointer, text.Length);
                GlobalUnlock(data);
                if (!EmptyClipboard() || SetClipboardData(13, data) == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                data = 0;
            }
            finally { if (data != 0) GlobalFree(data); }
        }
        finally { CloseClipboard(); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags, Type;
        public string Target, Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public uint Size;
        public nint Blob;
        public uint Persist, AttributeCount;
        public nint Attributes;
        public string Alias, User;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out nint value);
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential value, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);
    [DllImport("advapi32.dll")]
    private static extern void CredFree(nint value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalLock(nint data);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint data);
    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint data);
}
