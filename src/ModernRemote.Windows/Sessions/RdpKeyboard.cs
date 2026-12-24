namespace ModernRemote.Sessions;

internal static class RdpKeyboard
{
    internal static unsafe int SendCtrlAltDelete(IRdpNonScriptable input)
    {
        const int leftCtrl = 0x1D;
        const int leftAlt = 0x38;
        // The desktop ActiveX control takes the scan code in the low byte and the extended flag in bit 8.
        const int extendedDelete = 0x100 | 0x53;
        short* released = stackalloc short[] { 0, 0, 0, -1, -1, -1 };
        int* keys = stackalloc int[] { leftCtrl, leftAlt, extendedDelete, extendedDelete, leftAlt, leftCtrl };
        return input.SendKeys(6, (nint)released, (nint)keys);
    }
}
