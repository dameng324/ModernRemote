using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Security.Credentials.UI;

namespace ModernRemote.Storage;

internal interface ICredentials
{
    string? Read(Guid id);
    void Save(Guid id, string password);
    void Delete(Guid id);
    Task<CredentialVerification> VerifyAsync(string message, CancellationToken cancellation);
    void Copy(string value);
}

internal enum CredentialVerification
{
    Unavailable, Verified, Canceled, Busy, NotConfigured, DisabledByPolicy, RetriesExhausted, DeviceNotPresent,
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

    public async Task<CredentialVerification> VerifyAsync(string message, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var window = owner();
        if (window == 0)
            return CredentialVerification.Unavailable;
        return await WindowsConsent.VerifyAsync(window, message, cancellation).ConfigureAwait(false) switch
        {
            UserConsentVerificationResult.Verified => CredentialVerification.Verified,
            UserConsentVerificationResult.Canceled => CredentialVerification.Canceled,
            UserConsentVerificationResult.DeviceBusy => CredentialVerification.Busy,
            UserConsentVerificationResult.NotConfiguredForUser => CredentialVerification.NotConfigured,
            UserConsentVerificationResult.DisabledByPolicy => CredentialVerification.DisabledByPolicy,
            UserConsentVerificationResult.RetriesExhausted => CredentialVerification.RetriesExhausted,
            UserConsentVerificationResult.DeviceNotPresent => CredentialVerification.DeviceNotPresent,
            var unexpected => throw new InvalidOperationException($"未知的 Windows Hello 验证结果（{(int)unexpected}）。"),
        };
    }

    public void Copy(string value)
    {
        const uint unicodeText = 13;
        var exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        if (exclude == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!OpenClipboard(owner()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            if (!EmptyClipboard())
                throw new Win32Exception(Marshal.GetLastWin32Error());
            SetClipboardContent(exclude, "");
            SetClipboardContent(unicodeText, value);
        }
        finally { CloseClipboard(); }
    }

    private static unsafe void SetClipboardContent(uint format, string text)
    {
        const uint movableZeroed = 0x42;
        var length = checked(text.Length + 1);
        var data = GlobalAlloc(movableZeroed, checked((nuint)length * 2));
        if (data == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var pointer = GlobalLock(data);
            if (pointer == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try { text.AsSpan().CopyTo(new Span<char>((void*)pointer, length)); }
            finally { GlobalUnlock(data); }
            if (SetClipboardData(format, data) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            data = 0;
        }
        finally { if (data != 0) GlobalFree(data); }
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
    [DllImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormat(string format);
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
