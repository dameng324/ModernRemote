using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace ModernRemote.Sessions;

[GeneratedComInterface]
[Guid("00020400-0000-0000-C000-000000000046")]
internal partial interface IDispatchAbi
{
    [PreserveSig] int GetTypeInfoCount(out uint count);
    [PreserveSig] int GetTypeInfo(uint index, uint lcid, out nint typeInfo);
    [PreserveSig] int GetIdsOfNames(in Guid riid, in nint names, uint count, uint lcid, out int dispid);
    [PreserveSig] int Invoke(int dispid, in Guid riid, uint lcid, ushort flags, in DispatchArgs args, nint result, nint exception, nint badArg);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("C1E6743A-41C1-4A74-832A-0DD06C1C7A0E")]
internal partial interface IRdpPassword
{
    [PreserveSig] int PutClearTextPassword(nint bstr);
    // These slots precede the window ownership methods in the native interface.
    [PreserveSig] int PutPortablePassword(nint bstr);
    [PreserveSig] int GetPortablePassword(out nint bstr);
    [PreserveSig] int PutPortableSalt(nint bstr);
    [PreserveSig] int GetPortableSalt(out nint bstr);
    [PreserveSig] int PutBinaryPassword(nint bstr);
    [PreserveSig] int GetBinaryPassword(out nint bstr);
    [PreserveSig] int PutBinarySalt(nint bstr);
    [PreserveSig] int GetBinarySalt(out nint bstr);
    [PreserveSig] int ResetPassword();
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("2F079C4C-87B2-4AFD-97AB-20CDB43038AE")]
internal partial interface IRdpNonScriptable : IRdpPassword
{
    [PreserveSig] int NotifyRedirectDeviceChange(nuint wParam, nint lParam);
    [PreserveSig] int SendKeys(int count, nint keyUp, nint scanCodes);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("17A5E535-4072-4FA4-AF32-C8D0D47345E9")]
internal partial interface IRdpWindowOwner : IRdpNonScriptable
{
    [PreserveSig] int PutUiParentWindowHandle(nint hwnd);
    [PreserveSig] int GetUiParentWindowHandle(out nint hwnd);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("B3378D90-0728-45C7-8ED7-B6159FB92219")]
internal partial interface IRdpDriveAccess : IRdpWindowOwner
{
    // IMsRdpClientNonScriptable3 includes these properties before DriveCollection.
    [PreserveSig] int PutShowRedirectionWarningDialog(short enabled);
    [PreserveSig] int GetShowRedirectionWarningDialog(out short enabled);
    [PreserveSig] int PutPromptForCredentials(short enabled);
    [PreserveSig] int GetPromptForCredentials(out short enabled);
    [PreserveSig] int PutNegotiateSecurityLayer(short enabled);
    [PreserveSig] int GetNegotiateSecurityLayer(out short enabled);
    [PreserveSig] int PutEnableCredSspSupport(short enabled);
    [PreserveSig] int GetEnableCredSspSupport(out short enabled);
    [PreserveSig] int PutRedirectDynamicDrives(short enabled);
    [PreserveSig] int GetRedirectDynamicDrives(out short enabled);
    [PreserveSig] int PutRedirectDynamicDevices(short enabled);
    [PreserveSig] int GetRedirectDynamicDevices(out short enabled);
    [PreserveSig] int GetDeviceCollection(out nint devices);
    [PreserveSig] int GetDriveCollection(out nint drives);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("7FF17599-DA2C-4677-AD35-F60C04FE1585")]
internal partial interface IRdpDriveCollection
{
    [PreserveSig] int RescanDrives(short redirectDynamicDrives);
    [PreserveSig] int GetDriveByIndex(uint index, out nint drive);
    [PreserveSig] int GetDriveCount(out uint count);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("D28B5458-F694-47A8-8E61-40356A767E46")]
internal partial interface IRdpDrive
{
    [PreserveSig] int GetName(out nint bstr);
    [PreserveSig] int PutRedirectionState(short enabled);
    [PreserveSig] int GetRedirectionState(out short enabled);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("302D8188-0052-4807-806A-362B628F9AC5")]
internal partial interface IRdpExtendedSettings
{
    [PreserveSig] int PutProperty(nint name, in Variant value);
    [PreserveSig] int GetProperty(nint name, out Variant value);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("B196B284-BAB4-101A-B69C-00AA00341D07")]
internal partial interface IConnectionPoints
{
    [PreserveSig] int EnumConnectionPoints(out nint result);
    [PreserveSig] int FindConnectionPoint(in Guid iid, out nint result);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("B196B286-BAB4-101A-B69C-00AA00341D07")]
internal partial interface IConnectionPoint
{
    [PreserveSig] int GetConnectionInterface(out Guid iid);
    [PreserveSig] int GetConnectionPointContainer(out nint result);
    [PreserveSig] int Advise(nint sink, out uint cookie);
    [PreserveSig] int Unadvise(uint cookie);
}

[GeneratedComInterface]
[Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6")]
internal partial interface IRdpEvents : IDispatchAbi;

internal enum RdpEvent
{
    LoginComplete = 3,
    Disconnected = 4,
    FatalError = 10,
    IdleTimeout = 13,
    AuthenticationWarningDisplayed = 18,
    AuthenticationWarningDismissed = 19,
}

[GeneratedComClass]
internal sealed partial class RdpEvents(Action<RdpEvent, int> received) : IRdpEvents
{
    internal static Guid Id { get; } = new("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6");

    public int GetTypeInfoCount(out uint count) { count = 0; return 0; }
    public int GetTypeInfo(uint index, uint lcid, out nint typeInfo) { typeInfo = 0; return unchecked((int)0x80004001); }
    public int GetIdsOfNames(in Guid riid, in nint names, uint count, uint lcid, out int dispid) { dispid = -1; return unchecked((int)0x80020006); }

    public unsafe int Invoke(int dispid, in Guid riid, uint lcid, ushort flags, in DispatchArgs args, nint result, nint exception, nint badArg)
    {
        var kind = (RdpEvent)dispid;
        if (kind is RdpEvent.LoginComplete or RdpEvent.IdleTimeout or RdpEvent.AuthenticationWarningDisplayed or RdpEvent.AuthenticationWarningDismissed
            && args.Count == 0)
            received(kind, 0);
        else if (kind is RdpEvent.Disconnected or RdpEvent.FatalError
            && args is { Count: 1, Arguments: not 0 } && ((Variant*)args.Arguments)->Type == 3)
            received(kind, ((Variant*)args.Arguments)->Int32);
        return 0;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct DispatchArgs
{
    public nint Arguments;
    public nint NamedArguments;
    public uint Count;
    public uint NamedCount;
}

// x64 VARIANT, with the scalar fields used by the RDP automation adapter.
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct Variant
{
    [FieldOffset(0)] public ushort Type;
    [FieldOffset(8)] public nint Pointer;
    [FieldOffset(8)] public int Int32;
    [FieldOffset(8)] public uint UInt32;
    [FieldOffset(8)] public short Int16;
}

internal sealed unsafe class Automation(IDispatchAbi dispatch) : IDisposable
{
    private const ushort Method = 1, PropertyGet = 2, PropertyPut = 4;
    private const ushort VtInt16 = 2, VtInt32 = 3, VtBstr = 8, VtDispatch = 9, VtUInt32 = 19;

    internal void Call(string member)
        => Dispatch(member, Method, new DispatchArgs(), null);

    internal short GetInt16(string member) => GetInt16(member, VtInt16);

    internal bool GetBoolean(string member) => GetInt16(member, 11) != 0;

    private short GetInt16(string member, ushort type)
    {
        Variant result = default;
        try
        {
            Dispatch(member, PropertyGet, new DispatchArgs(), &result);
            if (result.Type != type)
                throw new InvalidOperationException($"{member}: unexpected variant {result.Type}");
            return result.Int16;
        }
        finally { Native.Check(Native.VariantClear(ref result)); }
    }

    internal string GetString(string member)
    {
        Variant result = default;
        try
        {
            Dispatch(member, PropertyGet, default, &result);
            if (result.Type != VtBstr)
                throw new InvalidOperationException($"{member}: unexpected variant {result.Type}");
            return result.Pointer == 0 ? "" : Marshal.PtrToStringBSTR(result.Pointer);
        }
        finally { Native.Check(Native.VariantClear(ref result)); }
    }

    internal int GetInt32(string member)
    {
        Variant result = default;
        try
        {
            Dispatch(member, PropertyGet, default, &result);
            if (result.Type is not (VtInt32 or VtUInt32))
                throw new InvalidOperationException($"{member}: unexpected variant {result.Type}");
            return result.Int32;
        }
        finally { Native.Check(Native.VariantClear(ref result)); }
    }

    internal string? GetRdpErrorDescription(int reason, int extendedReason)
    {
        // IDispatch expects positional arguments in reverse order.
        Variant* values = stackalloc Variant[2];
        values[0] = new() { Type = VtUInt32, Int32 = extendedReason };
        values[1] = new() { Type = VtUInt32, Int32 = reason };
        var arguments = new DispatchArgs { Arguments = (nint)values, Count = 2 };
        Variant result = default;
        try
        {
            Dispatch("GetErrorDescription", Method, arguments, &result);
            return result.Type == VtBstr && result.Pointer != 0 ? Marshal.PtrToStringBSTR(result.Pointer) : null;
        }
        finally { Native.Check(Native.VariantClear(ref result)); }
    }

    internal void UpdateRdpDisplay(int width, int height, RdpDisplayScale scale)
    {
        // IDispatch passes positional arguments in reverse order. Physical dimensions are unspecified.
        Variant* values = stackalloc Variant[7];
        for (int index = 0; index < 7; index++)
            values[index] = new() { Type = VtUInt32 };
        values[0].UInt32 = scale.DevicePercent;
        values[1].UInt32 = scale.DesktopPercent;
        values[5].UInt32 = (uint)height;
        values[6].UInt32 = (uint)width;
        Dispatch("UpdateSessionDisplaySettings", Method, new DispatchArgs { Arguments = (nint)values, Count = 7 }, null);
    }

    internal Automation GetObject(string member, ComWrappers wrappers)
    {
        Variant result = default;
        try
        {
            Dispatch(member, PropertyGet, new DispatchArgs(), &result);
            if (result.Type != VtDispatch || result.Pointer == 0)
                throw new InvalidOperationException($"{member}: no dispatch object (variant {result.Type})");
            return new Automation((IDispatchAbi)wrappers.GetOrCreateObjectForComInstance(result.Pointer, CreateObjectFlags.UniqueInstance));
        }
        finally { Native.Check(Native.VariantClear(ref result)); }
    }

    internal void PutString(string member, string value)
    {
        var argument = new Variant { Type = VtBstr, Pointer = Marshal.StringToBSTR(value) };
        try { Put(member, argument); }
        finally { Native.Check(Native.VariantClear(ref argument)); }
    }

    internal void PutByteString(string member, ReadOnlySpan<byte> bytes)
    {
        fixed (byte* data = bytes)
        {
            var pointer = Native.SysAllocStringByteLen((nint)data, (uint)bytes.Length);
            if (pointer == 0)
                throw new OutOfMemoryException();
            var argument = new Variant { Type = VtBstr, Pointer = pointer };
            try { Put(member, argument); }
            finally { Native.Check(Native.VariantClear(ref argument)); }
        }
    }

    internal void PutPassword(string member, string value)
    {
        var pointer = Marshal.StringToBSTR(value);
        try { Put(member, new Variant { Type = VtBstr, Pointer = pointer }); }
        finally { Marshal.ZeroFreeBSTR(pointer); }
    }

    internal void PutInt32(string member, int value)
        => Put(member, new Variant { Type = VtInt32, Int32 = value });

    internal void PutUInt32(string member, uint value)
        => Put(member, new Variant { Type = VtUInt32, UInt32 = value });

    internal void PutBoolean(string member, bool value)
        => Put(member, new Variant { Type = 11, Int16 = value ? (short)-1 : (short)0 });

    public void Dispose() => ((ComObject)(object)dispatch).FinalRelease();

    private void Put(string member, Variant value)
    {
        int named = -3;
        var args = new DispatchArgs { Arguments = (nint)(&value), NamedArguments = (nint)(&named), Count = 1, NamedCount = 1 };
        Dispatch(member, PropertyPut, args, null);
    }

    private void Dispatch(string member, ushort flags, DispatchArgs args, Variant* result)
    {
        Guid empty = Guid.Empty;
        fixed (char* memberName = member)
        {
            nint names = (nint)memberName;
            int hr = dispatch.GetIdsOfNames(in empty, in names, 1, 0, out int dispid);
            if (hr < 0) throw new COMException($"GetIDsOfNames({member}) returned 0x{hr:X8}", hr);
            hr = dispatch.Invoke(dispid, in empty, 0, flags, in args, (nint)result, 0, 0);
            if (hr < 0) throw new COMException($"Invoke({member}) returned 0x{hr:X8}", hr);
        }
    }
}

internal static class Native
{
    internal static void Check(int hr)
    {
        if (hr < 0)
            throw new COMException($"COM HRESULT 0x{hr:X8}", hr);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    [DllImport("user32.dll")]
    internal static extern int MapWindowPoints(nint from, nint to, ref Point point, uint count);
    [DllImport("user32.dll")]
    internal static extern int SetWindowRgn(nint window, nint region, int redraw);
    [DllImport("gdi32.dll")]
    internal static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    internal static extern int CombineRgn(nint target, nint first, nint second, int operation);
    [DllImport("gdi32.dll")]
    internal static extern bool DeleteObject(nint value);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate void TimerProc(nint hwnd, uint message, nuint id, uint elapsed);

    [DllImport("ole32.dll", ExactSpelling = true)]
    internal static extern int OleInitialize(nint reserved);
    [DllImport("ole32.dll", ExactSpelling = true)]
    internal static extern void OleUninitialize();
    [DllImport("oleaut32.dll", ExactSpelling = true)]
    internal static extern int VariantClear(ref Variant value);
    [DllImport("oleaut32.dll", ExactSpelling = true)]
    internal static extern nint SysAllocStringByteLen(nint data, uint length);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    internal static extern uint GetCurrentThreadId();

    [DllImport("atl.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern bool AtlAxWinInit();
    [DllImport("atl.dll", EntryPoint = "AtlAxCreateControlEx", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern int AtlAxCreateControlEx(string classId, nint hwnd, nint stream, out nint container, out nint control, in Guid sinkId, nint sink);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern nint CreateWindowEx(uint exStyle, string windowClass, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")]
    internal static extern nint GetParent(nint window);
    [DllImport("user32.dll")]
    internal static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")]
    internal static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    internal static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    internal static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern nint FindWindowEx(nint parent, nint after, string className, string? caption);
    [DllImport("user32.dll")]
    internal static extern bool MoveWindow(nint window, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")]
    internal static extern nint SetFocus(nint window);
    [DllImport("user32.dll")]
    internal static extern nint GetFocus();
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")]
    internal static extern bool AttachThreadInput(uint fromThread, uint toThread, bool attach);
    [DllImport("user32.dll")]
    internal static extern bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")]
    internal static extern nuint SetTimer(nint hwnd, nuint id, uint milliseconds, TimerProc proc);
    [DllImport("user32.dll")]
    internal static extern bool KillTimer(nint hwnd, nuint id);
}
