#Requires -Version 7.2

[CmdletBinding()]
param(
    [string]$Package = (Join-Path $PSScriptRoot '../artifacts/ModernRemote-win-x64-validation.zip'),
    [switch]$RejectUntrustedRdp,
    [switch]$ConfirmLoopbackCertificate,
    [switch]$VerifyRdpIdle,
    [switch]$VerifyRdpKeyboard,
    [switch]$VerifyRdpDrives,
    [switch]$VerifyRdpDisplay,
    [switch]$VerifySshFailure,
    [switch]$VerifyTerminalCrashCleanup,
    [switch]$VerifyStartupConnections,
    [switch]$VerifyTerminalClipboard,
    [switch]$VerifyTerminalZoom,
    [switch]$VerifyRdpMenuRendering,
    [switch]$VerifyTreeOrganization
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Run the package test in a Windows desktop session with a local Linux Docker engine.' }
if ($RejectUntrustedRdp -and ($VerifyRdpIdle -or $VerifyRdpKeyboard -or $VerifyRdpDrives -or $VerifyRdpDisplay -or $VerifyStartupConnections -or $VerifyRdpMenuRendering)) {
    throw 'These extra tests require a successful RDP login.'
}
if ($RejectUntrustedRdp -and $ConfirmLoopbackCertificate) { throw 'Choose either certificate rejection or verified one-time confirmation.' }
$archive = (Resolve-Path -LiteralPath $Package).Path
$runId = [Guid]::NewGuid().ToString('N')
$artifacts = Join-Path $PSScriptRoot '../artifacts'
$work = (New-Item -ItemType Directory -Path (Join-Path $artifacts "package-test-$runId")).FullName
$payload = Join-Path $work 'payload'
$config = (New-Item -ItemType Directory -Path (Join-Path $work 'config')).FullName
Expand-Archive -LiteralPath $archive -DestinationPath $payload

$executable = Join-Path $payload 'ModernRemote.exe'
$terminal = Join-Path $env:WINDIR 'System32/OpenSSH/ssh.exe'
if (-not (Test-Path -LiteralPath $terminal -PathType Leaf)) { throw 'Install the Windows OpenSSH Client to run this fixture.' }
$longSshName = 'Second fixture with a long connection name for the session strip'
foreach ($path in $executable, (Join-Path $payload 'ThirdParty/XTerm.NET-LICENSE.txt')) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Package file missing: $path" }
}
$build = Get-Content -LiteralPath (Join-Path $payload 'build-info.json') -Raw | ConvertFrom-Json
if ($build.Target -ne 'win-x64' -or -not $build.NativeAotRuntime) { throw 'Expected Windows x64 NativeAOT build information.' }
$browser = '^puttyng\.exe$|webview2|^msedge(?:webview2)?\.exe$|^chrome\.(exe|dll)$|^libcef\.dll$'
$unexpected = Get-ChildItem -LiteralPath $payload -Recurse -File |
    Where-Object { $_.Extension -eq '.pdb' -or $_.Name -match $browser }
if ($unexpected) { throw "Unexpected package files: $($unexpected.Name -join ', ')" }
Write-Output "PACKAGE bytes=$((Get-Item -LiteralPath $archive).Length) sha256=$((Get-FileHash -LiteralPath $archive).Hash) source=$($build.SourceCommit)"
Write-Output "PROBE directory=$work"

function Wait-For([scriptblock]$condition, [string]$description, [int]$timeoutSeconds = 40) {
    $deadline = [DateTime]::UtcNow.AddSeconds($timeoutSeconds)
    while ($true) {
        try { if (& $condition) { return } }
        catch [Windows.Automation.ElementNotAvailableException] { } # A render can replace the UI Automation tree.
        if ([DateTime]::UtcNow -gt $deadline) { throw "Timed out waiting for $description." }
        Start-Sleep -Milliseconds 200
    }
}

function Use-Docker {
    & docker @args
    if ($LASTEXITCODE) { throw "Docker $($args[0]) failed with exit code $LASTEXITCODE." }
}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class PackageTestWindows
{
    private delegate bool ChildCallback(IntPtr child, IntPtr state);
    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, ChildCallback action, IntPtr state);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowUnicode(IntPtr window);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback action, IntPtr state);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int length);
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr value);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr value);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Bounds, Work; public uint Flags; }

    public static bool FitsMonitorWorkArea(IntPtr window)
    {
        var previous = SetThreadDpiAwarenessContext((IntPtr)(-4));
        try
        {
            var monitor = MonitorFromWindow(window, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(window, out var rect)) return false;
            const int resizeBorder = 16;
            return rect.Left >= info.Work.Left - resizeBorder && rect.Top >= info.Work.Top - resizeBorder
                && rect.Right <= info.Work.Right + resizeBorder && rect.Bottom <= info.Work.Bottom + resizeBorder;
        }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }

    private static IntPtr FindVisibleChild(IntPtr parent, uint pid)
    {
        var visible = IntPtr.Zero;
        EnumChildWindows(parent, (child, _) =>
        {
            GetWindowThreadProcessId(child, out var owner);
            if (owner != pid || !IsWindowVisible(child))
                return true;
            visible = child;
            return false;
        }, IntPtr.Zero);
        return visible;
    }

    public static bool HasVisibleChild(IntPtr parent, uint pid) => FindVisibleChild(parent, pid) != IntPtr.Zero;

    public static bool CredentialExists(string target)
    {
        const uint generic = 1;
        const int notFound = 1168;
        if (CredRead(target, generic, 0, out var credential))
        {
            CredFree(credential);
            return true;
        }
        var error = Marshal.GetLastWin32Error();
        return error == notFound ? false : throw new System.ComponentModel.Win32Exception(error);
    }

    public static IntPtr FindFocusedRdpInput(IntPtr parent)
    {
        var thread = GetWindowThreadProcessId(parent, out var owner);
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || !IsChild(parent, info.Focus) || !IsOwnedVisibleWindow(info.Focus, owner))
            return IntPtr.Zero;

        var name = new System.Text.StringBuilder(64);
        GetClassName(info.Focus, name, name.Capacity);
        return name.ToString() == "IHWindowClass" ? info.Focus : IntPtr.Zero;
    }

    public static IntPtr KeyboardFocus(IntPtr parent)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(GetWindowThreadProcessId(parent, out _), ref info) ? info.Focus : IntPtr.Zero;
    }

    public static bool TypeBAtKeyboardFocus(IntPtr parent)
    {
        var focused = KeyboardFocus(parent);
        if (focused != parent && !IsChild(parent, focused)) return false;
        return PostMessageW(focused, 0x0100, (IntPtr)0x42, (IntPtr)0x00300001)
            && PostMessageW(focused, 0x0101, (IntPtr)0x42, unchecked((IntPtr)(int)0xC0300001));
    }

    public static bool ControlWheel(IntPtr window, int x, int y, bool up)
    {
        if (GetForegroundWindow() != window && !SetForegroundWindow(window)) return false;
        if (GetForegroundWindow() != window || !GetCursorPos(out var previous) || !SetCursorPos(x, y)) return false;
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        try { mouse_event(0x0800, 0, 0, unchecked((uint)(up ? 120 : -120)), UIntPtr.Zero); }
        finally
        {
            keybd_event(0x11, 0, 2, UIntPtr.Zero);
            if (GetCursorPos(out var current) && current.X == x && current.Y == y) SetCursorPos(previous.X, previous.Y);
        }
        return true;
    }

    public static bool ClickAt(IntPtr window, int x, int y, bool control)
    {
        if (GetForegroundWindow() != window && !SetForegroundWindow(window)) return false;
        if (GetForegroundWindow() != window || !GetCursorPos(out var previous) || !SetCursorPos(x, y)) return false;
        if (control) keybd_event(0x11, 0, 0, UIntPtr.Zero);
        try
        {
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        }
        finally
        {
            if (control) keybd_event(0x11, 0, 2, UIntPtr.Zero);
            if (GetCursorPos(out var current) && current.X == x && current.Y == y) SetCursorPos(previous.X, previous.Y);
        }
        return true;
    }

    public static bool ClickRdpViewport(IntPtr parent)
    {
        var previous = SetThreadDpiAwarenessContext((IntPtr)(-4));
        try
        {
            return GetWindowRect(RdpClipWindow(parent), out var bounds)
                && ClickAt(parent, (bounds.Left + bounds.Right) / 2, (bounds.Top + bounds.Bottom) / 2, false);
        }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();

    public static bool TerminalShortcut(IntPtr window, byte key, bool control, bool shift)
    {
        if (GetForegroundWindow() != window && !SetForegroundWindow(window)) return false;
        if (GetForegroundWindow() != window) return false;
        if (control) keybd_event(0x11, 0, 0, UIntPtr.Zero);
        if (shift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
        try
        {
            var scan = key == 0x2D ? (byte)0x52 : (byte)0;
            var extended = key == 0x2D ? 1u : 0u;
            keybd_event(key, scan, extended, UIntPtr.Zero);
            keybd_event(key, scan, extended | 2u, UIntPtr.Zero);
        }
        finally
        {
            if (shift) keybd_event(0x10, 0, 2, UIntPtr.Zero);
            if (control) keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }
        return true;
    }

    public static bool SendFocusedRdpProbeKey(IntPtr parent)
    {
        var window = FindFocusedRdpInput(parent);
        const uint keyDown = 0x0100, keyUp = 0x0101, abortIfHung = 0x0002;
        var keyA = (IntPtr)0x41;
        return window != IntPtr.Zero &&
            SendMessageTimeoutW(window, keyDown, keyA, (IntPtr)0x001E0001, abortIfHung, 2000, out _) != IntPtr.Zero &&
            SendMessageTimeoutW(window, keyUp, keyA, (IntPtr)unchecked((int)0xC01E0001), abortIfHung, 2000, out _) != IntPtr.Zero;
    }

    public static bool SendTerminalText(IntPtr parent, uint pid, string text)
    {
        var window = parent;
        if (window == IntPtr.Zero || !IsWindowUnicode(window))
            return false;
        const uint character = 0x0102, abortIfHung = 0x0002;
        foreach (var codeUnit in text)
            if ((codeUnit == (char)13 ? !SendTerminalEnter(parent, pid) : SendMessageTimeoutW(window, character, (IntPtr)(int)codeUnit, (IntPtr)1, abortIfHung, 2000, out _) == IntPtr.Zero))
                return false;
        return true;
    }

    public static bool SendTerminalEnter(IntPtr parent, uint pid)
    {
        var window = parent;
        const uint keyDown = 0x0100, keyUp = 0x0101, abortIfHung = 0x0002;
        var enter = (IntPtr)0x0D;
        return window != IntPtr.Zero &&
            SendMessageTimeoutW(window, keyDown, enter, (IntPtr)0x001C0001, abortIfHung, 2000, out _) != IntPtr.Zero &&
            SendMessageTimeoutW(window, keyUp, enter, (IntPtr)unchecked((int)0xC01C0001), abortIfHung, 2000, out _) != IntPtr.Zero;
    }

    public static bool CloseOwnedDialog(IntPtr window, uint pid)
    {
        const uint close = 0x0010;
        return window != IntPtr.Zero && GetWindowThreadProcessId(window, out var actual) != 0 &&
            actual == pid && PostMessageW(window, close, IntPtr.Zero, IntPtr.Zero);
    }

    public static bool ClickCertificateButton(IntPtr window, uint pid)
        => IsOwnedVisibleWindow(window, pid) && PostMessageW(window, 0x00F5, IntPtr.Zero, IntPtr.Zero);

    public static bool PressCertificateKey(IntPtr window, uint pid, uint key)
        => IsOwnedVisibleWindow(window, pid) && PostMessageW(window, 0x0100, (IntPtr)key, (IntPtr)1)
            && PostMessageW(window, 0x0101, (IntPtr)key, (IntPtr)unchecked((int)0xC0000001));

    public static bool IsCertificateCheckboxUnchecked(IntPtr window, uint pid)
        => IsOwnedVisibleWindow(window, pid) &&
            SendMessageTimeoutW(window, 0x00F0, IntPtr.Zero, IntPtr.Zero, 2, 2000, out var check) != IntPtr.Zero && check == IntPtr.Zero;

    private static bool IsOwnedVisibleWindow(IntPtr window, uint pid)
        => window != IntPtr.Zero && IsWindowVisible(window) && GetWindowThreadProcessId(window, out var owner) != 0 && owner == pid;

    public static int[] WindowSize(IntPtr window)
    {
        if (!GetWindowRect(window, out var rect))
            throw new InvalidOperationException("Could not read the test window bounds.");
        return new[] { rect.Right - rect.Left, rect.Bottom - rect.Top };
    }

    public static bool Resize(IntPtr window, int width, int height)
        => SetWindowPos(window, IntPtr.Zero, 0, 0, width, height, 0x16);

    private static IntPtr CaptionPosition(IntPtr window, int x)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); // Per-monitor aware v2.
        if (previous == IntPtr.Zero)
            throw new InvalidOperationException("Could not read physical caption coordinates.");
        try
        {
            if (!GetClientRect(window, out var client))
                throw new InvalidOperationException("Could not read the caption client bounds.");
            var scale = GetDpiForWindow(window) / 96.0;
            var point = new Point { X = (x < 0 ? client.Right : 0) + (int)(x * scale), Y = (int)(17 * scale) };
            if (!ClientToScreen(window, ref point))
                throw new InvalidOperationException("Could not map the caption to the screen.");
            return PackPoint(point.X, point.Y);
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    private static IntPtr PackPoint(int x, int y) => (IntPtr)(((y & 0xffff) << 16) | (x & 0xffff));

    private static int ReadHitTest(IntPtr window, IntPtr position)
    {
        const uint hitTest = 0x0084, abortIfHung = 0x0002;
        if (SendMessageTimeoutW(window, hitTest, IntPtr.Zero, position, abortIfHung, 2000, out var hit) == IntPtr.Zero)
            throw new InvalidOperationException("The test window did not answer hit testing.");
        return hit.ToInt32();
    }

    public static int CaptionHit(IntPtr window, int x) => ReadHitTest(window, CaptionPosition(window, x));

    public static int[] ResizeFrameHits(IntPtr window)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        if (previous == IntPtr.Zero)
            throw new InvalidOperationException("Could not read physical resize frame coordinates.");
        try
        {
            if (!GetWindowRect(window, out var frame))
                throw new InvalidOperationException("Could not read the resize frame bounds.");
            var middleX = frame.Left + (frame.Right - frame.Left) / 2;
            var middleY = frame.Top + (frame.Bottom - frame.Top) / 2;
            return new[] {
                ReadHitTest(window, PackPoint(frame.Left + 1, middleY)),
                ReadHitTest(window, PackPoint(frame.Right - 2, middleY)),
                ReadHitTest(window, PackPoint(middleX, frame.Top + 1)),
                ReadHitTest(window, PackPoint(middleX, frame.Bottom - 2))
            };
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    public static bool DoubleClickCaption(IntPtr window)
    {
        const uint doubleClick = 0x00A3;
        const int caption = 2;
        var position = CaptionPosition(window, 160);
        return ReadHitTest(window, position) == caption && PostMessageW(window, doubleClick, (IntPtr)caption, position);
    }

    public static bool RestoreWindow(IntPtr window) => ShowWindowAsync(window, 9);

    public static IntPtr WindowMonitor(IntPtr window) => MonitorFromWindow(window, 2);

    public static bool MoveToOtherDisplay(IntPtr window, int width, int height)
    {
        var previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); // Per-monitor aware v2.
        if (previous == IntPtr.Zero)
            throw new InvalidOperationException("Could not read physical monitor bounds for the validation window.");
        try
        {
            var source = WindowMonitor(window);
            Rect destination = default;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr state)
            {
                if (monitor == source)
                    return true;
                destination = bounds;
                return false;
            }, IntPtr.Zero);
            if (destination.Right <= destination.Left)
                return false;
            if (!SetWindowPos(window, IntPtr.Zero, destination.Left + 40, destination.Top + 40, width, height, 0x14))
                throw new InvalidOperationException("Could not move the validation window to the second display.");
            return true;
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    public static string RdpViewportSize(IntPtr parent)
    {
        string size = null;
        EnumChildWindows(parent, (child, _) =>
        {
            var name = new System.Text.StringBuilder(64);
            GetClassName(child, name, name.Capacity);
            if (name.ToString() != "UIMainClass" || !IsWindowVisible(child) || !GetClientRect(child, out var rect))
                return true;
            var width = Math.Clamp(rect.Right, 640, 4096) & ~1;
            var height = Math.Clamp(rect.Bottom, 480, 4096);
            size = width + "x" + height;
            return false;
        }, IntPtr.Zero);
        return size;
    }

    public static bool DoubleClick(IntPtr window, int x, int y)
    {
        var point = new Point { X = x, Y = y };
        if (!ScreenToClient(window, ref point))
            return false;
        var position = (IntPtr)((point.Y << 16) | (point.X & 0xffff));
        const uint mouseDown = 0x0201, mouseUp = 0x0202;
        return PostMessageW(window, mouseDown, (IntPtr)1, position) && PostMessageW(window, mouseUp, IntPtr.Zero, position)
            && PostMessageW(window, mouseDown, (IntPtr)1, position) && PostMessageW(window, mouseUp, IntPtr.Zero, position);
    }

    public static bool RightClick(IntPtr window, int x, int y)
    {
        var point = new Point { X = x, Y = y };
        if (!ScreenToClient(window, ref point)) return false;
        var position = (IntPtr)((point.Y << 16) | (point.X & 0xffff));
        return PostMessageW(window, 0x0204, (IntPtr)2, position) && PostMessageW(window, 0x0205, IntPtr.Zero, position);
    }

    public static bool Drag(IntPtr window, int fromX, int fromY, int toX, int toY)
    {
        var start = new Point { X = fromX, Y = fromY };
        var end = new Point { X = toX, Y = toY };
        if (!ScreenToClient(window, ref start) || !ScreenToClient(window, ref end)) return false;
        var source = (IntPtr)((start.Y << 16) | (start.X & 0xffff));
        var target = (IntPtr)((end.Y << 16) | (end.X & 0xffff));
        return PostMessageW(window, 0x0201, (IntPtr)1, source) && PostMessageW(window, 0x0200, (IntPtr)1, target)
            && PostMessageW(window, 0x0202, IntPtr.Zero, target);
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr region);
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr window, IntPtr region);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public static bool HasWindowIcon(IntPtr window) => SendMessage(window, 0x007F, (IntPtr)1, IntPtr.Zero) != IntPtr.Zero;
    public static bool PressEscape(IntPtr window) => PostMessageW(window, 0x0100, (IntPtr)0x1B, (IntPtr)0x00010001)
        && PostMessageW(window, 0x0101, (IntPtr)0x1B, unchecked((IntPtr)(int)0xC0010001));

    private static IntPtr RdpClipWindow(IntPtr parent)
    {
        var viewport = IntPtr.Zero;
        EnumChildWindows(parent, (child, _) =>
        {
            var name = new System.Text.StringBuilder(64);
            GetClassName(child, name, name.Capacity);
            if (name.ToString() != "UIMainClass" || !IsWindowVisible(child)) return true;
            for (var host = GetParent(child); host != IntPtr.Zero && host != parent; host = GetParent(host))
            {
                if (GetParent(host) != parent) continue;
                viewport = host;
                break;
            }
            return viewport == IntPtr.Zero;
        }, IntPtr.Zero);
        return viewport;
    }

    public static bool HasMenuCutout(IntPtr parent)
    {
        var viewport = RdpClipWindow(parent);
        if (viewport == IntPtr.Zero) return false;
        var region = CreateRectRgn(0, 0, 0, 0);
        try { return GetWindowRgn(viewport, region) == 3; }
        finally { DeleteObject(region); }
    }

    public static string RdpMenuPixel(IntPtr parent, int x, int y)
    {
        var viewport = RdpClipWindow(parent);
        if (viewport == IntPtr.Zero || GetForegroundWindow() != parent) return "no foreground RDP";
        var previous = SetThreadDpiAwarenessContext((IntPtr)(-4));
        try
        {
            if (!GetWindowRect(viewport, out var bounds) || x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
                return "outside the RDP viewport";
            var target = WindowFromPoint(new Point { X = x, Y = y });
            if (target != parent && !IsChild(parent, target)) return "occluded by another window";
            var dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return "no screen DC";
            try
            {
                var pixel = GetPixel(dc, x, y);
                return $"{(target == parent ? "workspace" : "native child")} #{pixel & 255:x2}{(pixel >> 8) & 255:x2}{(pixel >> 16) & 255:x2}";
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
}
'@

function Find-Buttons([string]$name) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $root.FindAll('Descendants', $condition) |
        Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button }
}

function Invoke-Button([string]$name, [int]$index = 0) {
    $buttons = @(Find-Buttons $name)
    if ($buttons.Count -le $index) { throw "Missing button $name ($index)." }
    $buttons[$index].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Test-WindowCaption {
    if (-not [PackageTestWindows]::HasWindowIcon($window)) { throw 'The window has no application icon.' }
    if ([PackageTestWindows]::CaptionHit($window, 160) -ne 2 -or
        [PackageTestWindows]::CaptionHit($window, -115) -ne 8 -or
        [PackageTestWindows]::CaptionHit($window, -69) -ne 9 -or
        [PackageTestWindows]::CaptionHit($window, -23) -ne 20) {
        throw 'The caption or one of its window buttons returned an unexpected native hit code.'
    }
    $edges = [PackageTestWindows]::ResizeFrameHits($window) -join ','
    if ($edges -ne '10,11,12,15') { throw "Unexpected left, right, top and bottom resize hits: $edges." }

    if (-not [PackageTestWindows]::DoubleClickCaption($window)) { throw 'Could not send the native caption double-click.' }
    Wait-For { [PackageTestWindows]::IsZoomed($window) -and (Find-Buttons '还原') } 'the maximized window and restore button'
    if ([PackageTestWindows]::CaptionHit($window, -69) -ne 9) { throw 'The restore region no longer matches the maximize hit code.' }
    if (-not [PackageTestWindows]::DoubleClickCaption($window)) { throw 'Could not send the native caption restore double-click.' }
    Wait-For { -not [PackageTestWindows]::IsZoomed($window) -and (Find-Buttons '最大化') } 'the restored window and maximize button'

    Invoke-Button '最大化'
    Wait-For { [PackageTestWindows]::IsZoomed($window) -and (Find-Buttons '还原') } 'maximization via the title bar button'
    Invoke-Button '还原'
    Wait-For { -not [PackageTestWindows]::IsZoomed($window) -and (Find-Buttons '最大化') } 'restoration via the title bar button'
    Invoke-Button '最小化'
    Wait-For { [PackageTestWindows]::IsIconic($window) } 'minimization via the title bar button'
    if (-not [PackageTestWindows]::RestoreWindow($window)) { throw 'Could not restore the minimized package window.' }
    Wait-For { -not [PackageTestWindows]::IsIconic($window) -and (Has-Label '添加连接、目录或临时连接') } 'the workspace after minimizing'
    Write-Output "PASS native caption and resize hits, double-click maximize and restore, and caption buttons at $([PackageTestWindows]::GetDpiForWindow($window)) DPI"
}

function Get-SessionCount {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    @($root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button -and $_.Current.Name -like '*的会话操作' }).Count
}

function Find-TreeConnection([string]$name) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button -and
            $_.Current.Name -ceq $name } | Select-Object -First 1
}

function Invoke-TreeAction([string]$name, [string]$action, [switch]$RightClick) {
    if ($RightClick) {
        $box = (Find-TreeConnection $name).Current.BoundingRectangle
        if ($box.IsEmpty -or -not [PackageTestWindows]::RightClick($window, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))) {
            throw "Could not right-click the connection row for $name."
        }
    } else {
        Invoke-Button "${name}的更多操作"
    }
    Invoke-MenuItem $action
}

function Find-MenuItem([string]$action) {
    $filter = [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $action),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::MenuItem))
    $element = [Windows.Automation.AutomationElement]::FromHandle($window)
    $element.FindFirst('Descendants', $filter)
}

function Invoke-MenuItem([string]$action) {
    Wait-For { ($item = Find-MenuItem $action) -and $item.Current.IsEnabled } "the $action menu item"
    (Find-MenuItem $action).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Invoke-SessionAction([string]$tab, [string]$action, [switch]$RightClick) {
    if ($RightClick) {
        $element = Find-Buttons $tab | Select-Object -First 1
        if (-not $element) { throw "Missing session tab $tab." }
        $box = $element.Current.BoundingRectangle
        if ($box.IsEmpty -or -not [PackageTestWindows]::RightClick($window, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))) {
            throw "Could not right-click the session tab for $tab."
        }
    } else {
        Invoke-Button "${tab}的会话操作"
    }
    Invoke-MenuItem $action
}

function Open-TreeConnection([string]$name) {
    $row = Find-TreeConnection $name
    if (-not $row) { throw "Missing connection row for $name." }
    $box = $row.Current.BoundingRectangle
    if ($box.IsEmpty -or -not [PackageTestWindows]::DoubleClick($window, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))) {
        throw "Could not double-click the connection row for $name."
    }
}

function Close-SessionByDoubleClick([string]$name) {
    $tab = Find-Buttons $name | Select-Object -First 1
    $box = $tab.Current.BoundingRectangle
    if ($box.IsEmpty -or -not [PackageTestWindows]::DoubleClick($window, [int]($box.Left + $box.Width / 2), [int]($box.Top + $box.Height / 2))) {
        throw "Could not double-click the $name tab."
    }
    Wait-For { -not (Find-Buttons $name) } "the $name tab to close"
}

function Has-Label([string]$prefix) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        ForEach-Object { $_.Current.Name } | Where-Object { ([string]$_).StartsWith($prefix, [StringComparison]::Ordinal) } | Select-Object -First 1
}

function Find-CertificateDialog([string]$message) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    $root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.Name -in @('Remote Desktop Connection', '远程桌面连接') } |
        Where-Object {
            $labels = $_.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
                ForEach-Object { $_.Current.Name }
            $labels -match $message
        } | Select-Object -First 1
}

function Find-CertificateControl($parent, [string]$class, [string]$id) {
    $parent.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ClassName -eq $class -and (!$id -or $_.Current.AutomationId -eq $id) } |
        Select-Object -First 1
}

function Find-CertificateViewer {
    [Windows.Automation.AutomationElement]::FromHandle($window).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ClassName -eq '#32770' -and $_.Current.Name -in @('Certificate', '证书') } |
        Select-Object -First 1
}

function ConvertTo-Thumbprint([string]$text) {
    $hex = $text -replace '[\s:\p{Cf}]', ''
    if ($hex -match '\A[0-9a-fA-F]{40}\z') { $hex.ToUpperInvariant() }
}

function Read-CertificateThumbprint($viewer) {
    foreach ($element in $viewer.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) {
        if ($element.Current.ClassName -notmatch '^RichEdit') { continue }
        $value = $null
        if ($element.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$value)) {
            $thumbprint = ConvertTo-Thumbprint $value.Current.Value
            if ($thumbprint) { return $thumbprint }
        }
    }
}

function Confirm-FixtureCertificate($dialog, [string]$expectedThumbprint) {
    $names = $dialog.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
    if ('127.0.0.1' -notin $names -or $expectedThumbprint -cnotmatch '\A[0-9A-F]{40}\z') {
        throw 'The warning does not identify the current loopback test fixture.'
    }
    $view = Find-CertificateControl $dialog 'Button' '13443'
    if (-not $view -or -not [PackageTestWindows]::ClickCertificateButton($view.Current.NativeWindowHandle, $app.Id)) {
        throw 'Could not open the loopback certificate details.'
    }
    Wait-For { Find-CertificateViewer } 'the loopback certificate viewer' 10
    $viewer = Find-CertificateViewer
    $tabs = Find-CertificateControl $viewer 'SysTabControl32' '12320'
    if (-not $tabs -or -not [PackageTestWindows]::PressCertificateKey($tabs.Current.NativeWindowHandle, $app.Id, 0x27)) {
        throw 'Could not select the certificate details tab.'
    }
    Wait-For { Find-CertificateControl $viewer 'SysListView32' '101' } 'the certificate property list' 10
    $properties = Find-CertificateControl $viewer 'SysListView32' '101'
    if (-not [PackageTestWindows]::PressCertificateKey($properties.Current.NativeWindowHandle, $app.Id, 0x23)) {
        throw 'Could not select the certificate thumbprint.'
    }
    Wait-For { Read-CertificateThumbprint $viewer } 'the certificate thumbprint' 10
    if ((Read-CertificateThumbprint $viewer) -cne $expectedThumbprint) { throw 'The loopback certificate thumbprint did not match.' }

    $close = Find-CertificateControl $viewer 'Button' '1'
    if (-not $close -or -not [PackageTestWindows]::ClickCertificateButton($close.Current.NativeWindowHandle, $app.Id)) {
        throw 'Could not close the verified certificate viewer.'
    }
    Wait-For { -not (Find-CertificateViewer) } 'the verified certificate viewer to close' 10
    $remember = Find-CertificateControl $dialog 'Button' '14002'
    $yes = Find-CertificateControl $dialog 'Button' '14004'
    if (-not $remember -or -not $yes -or
        -not [PackageTestWindows]::IsCertificateCheckboxUnchecked($remember.Current.NativeWindowHandle, $app.Id) -or
        -not [PackageTestWindows]::ClickCertificateButton($yes.Current.NativeWindowHandle, $app.Id)) {
        throw 'Could not confirm just this connection to the verified loopback fixture.'
    }
    Write-Output "PASS verified loopback RDP certificate for one connection ($expectedThumbprint)"
}

function Wait-ForFixtureRdpLogin([string]$description, [int]$loginCount) {
    if ($ConfirmLoopbackCertificate) {
        $warning = 'Do you want to connect|是否仍要连接|仍然连接'
        Wait-For { (Find-CertificateDialog $warning) -or (Has-Label "127.0.0.1:$rdpPort · 已连接") } 'the fixture certificate prompt or active connection' 90
        $dialog = Find-CertificateDialog $warning
        if ($dialog) { Confirm-FixtureCertificate $dialog $fixtureThumbprint }
        elseif ($loginCount -eq 1) { throw 'A new loopback fixture must present its certificate for verification.' }
    }
    Wait-For { (Has-Label "127.0.0.1:$rdpPort · 已连接") -and (Get-RdpCount) -eq $loginCount } $description 90
}

function Get-RdpCount { [int](Use-Docker exec $fixture sh -c 'grep -c "xrdp_wm_log_msg: login successful" /var/log/xrdp.log || :') }

function Read-RdpKeyLog { (Use-Docker exec $fixture sh -c 'cat /home/probe/rdp-key-events.log 2>/dev/null || :') -join "`n" }

function Read-XrdpDesktopSize([string]$display) {
    $output = (Use-Docker exec --user probe --env "DISPLAY=:$display" --env XAUTHORITY=/home/probe/.Xauthority $fixture xrandr --current) -join "`n"
    if ($output -match 'current (\d+) x (\d+)') { return "$($Matches[1])x$($Matches[2])" }
    throw 'Could not read the xrdp Xorg desktop size.'
}

function Test-XrdpDesktopSize([string]$viewport, [string]$desktop) {
    if ($desktop -eq $viewport) { return $true }
    # With this fixture ActiveX can align the width down to a multiple of four on the wire.
    $width, $height = $viewport -split 'x'
    return $desktop -eq "$([int]$width -band (-bnot 3))x$height"
}

function Test-RdpDisplayUpdate {
    Invoke-Button 'RDP · Fixture RDP'
    Wait-For { [PackageTestWindows]::RdpViewportSize($window) } 'the visible RDP viewport'
    $login = Use-Docker exec $fixture grep 'xrdp_wm_log_msg: login successful' /var/log/xrdp.log | Select-Object -Last 1
    if ($login -notmatch 'display (\d+)$') { throw 'Could not locate the xrdp Xorg display.' }
    $display = $Matches[1]
    $before = Read-XrdpDesktopSize $display
    if (-not [PackageTestWindows]::Resize($window, 1180, 830)) { throw 'Could not resize the RDP validation window.' }
    Wait-For {
        $expected = [PackageTestWindows]::RdpViewportSize($window)
        if (-not $expected) { return $false }
        $desktop = Read-XrdpDesktopSize $display
        $desktop -ne $before -and (Test-XrdpDesktopSize $expected $desktop)
    } 'the resized Xorg desktop to match the physical RDP viewport'
    $resized = Read-XrdpDesktopSize $display
    $firstDpi = [PackageTestWindows]::GetDpiForWindow($window)
    Write-Output "PASS xrdp desktop changed from $before to $resized on the $firstDpi DPI display"

    $firstMonitor = [PackageTestWindows]::WindowMonitor($window)
    if ([PackageTestWindows]::MoveToOtherDisplay($window, 1470, 990)) {
        try {
            Wait-For {
                $expected = [PackageTestWindows]::RdpViewportSize($window)
                if ([PackageTestWindows]::WindowMonitor($window) -eq $firstMonitor -or -not $expected) { return $false }
                $desktop = Read-XrdpDesktopSize $display
                $desktop -ne $resized -and (Test-XrdpDesktopSize $expected $desktop)
            } 'the Xorg desktop to match the viewport on the other monitor'
        } catch {
            $monitorChanged = [PackageTestWindows]::WindowMonitor($window) -ne $firstMonitor
            $viewport = [PackageTestWindows]::RdpViewportSize($window)
            Write-Output "Monitor changed=$monitorChanged, viewport=$viewport, xrdp=$(Read-XrdpDesktopSize $display)"
            throw
        }
        $secondDpi = [PackageTestWindows]::GetDpiForWindow($window)
        Write-Output "PASS xrdp desktop resized to $(Read-XrdpDesktopSize $display) after moving to the $secondDpi DPI display"
    } else {
        Write-Output 'INFO display move was skipped because the validation desktop has one monitor'
    }
    Invoke-Button '终端 · Fixture SSH'
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'the original SSH terminal after testing monitor changes'
    if ((Get-RdpCount) -ne 1 -or (Get-SshCount) -ne 1) { throw 'Display changes reconnected a session.' }
}

function Get-RedirectedDriveNames {
    # xrdp creates its own .clipboard directory beside the mounted drives.
    Use-Docker exec --user probe $fixture sh -c 'timeout 5 find /home/probe/thinclient_drives -mindepth 1 -maxdepth 1 -type d ! -name .clipboard -printf "%f\n" 2>/dev/null || :'
}

function Test-RdpDriveRedirection([string]$stage) {
    Wait-For { @(Get-RedirectedDriveNames).Count -gt 0 } 'the redirected drive in the loopback xrdp session' 45
    $drives = @(Get-RedirectedDriveNames)
    if ($drives.Count -ne 1 -or $drives[0] -notmatch "^${driveLetter}(?:$|:| )") {
        throw "Expected only disposable drive ${driveLetter}: at the xrdp endpoint. Found $($drives -join ', ')."
    }
    $path = "/home/probe/thinclient_drives/$($drives[0])"
    if ((Use-Docker exec --user probe $fixture timeout 15 cat -- "$path/readback.txt") -cne $driveMarker) {
        throw 'The xrdp endpoint did not receive the disposable drive file contents.'
    }
    $reply = "roundtrip-$stage.txt"
    Use-Docker exec --user probe $fixture timeout 15 sh -c 'printf "%s" "$1" > "$2"' sh $driveMarker "$path/$reply"
    if ([IO.File]::ReadAllText((Join-Path $driveSource $reply)) -cne $driveMarker) {
        throw 'The write through the redirected drive did not reach the disposable host folder.'
    }
    Write-Output "PASS only disposable drive ${driveLetter}: reached xrdp, and read/write contents round-tripped ($stage)"
}

function Get-RdpKeyEvents {
    $events = [regex]::Matches((Read-RdpKeyLog), 'EVENT type \d+ \(RawKey(Press|Release)\)[ \t]*\r?\n[ \t]*device:[^\r\n]*\r?\n[ \t]*detail:[ \t]*(\d+)')
    $events | ForEach-Object { "$($_.Groups[1].Value)$($_.Groups[2].Value)" }
}

function Test-RdpLocalKeyboardFocus([string]$stage) {
    Wait-For { [PackageTestWindows]::ClickRdpViewport($window) } 'the foreground RDP viewport' 5
    Wait-For { [PackageTestWindows]::FindFocusedRdpInput($window) -ne [IntPtr]::Zero } 'focus in the RDP input child'
    $searchName = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '搜索连接、主机、备注或标签')
    $search = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $searchName)
    $bounds = $search.Current.BoundingRectangle
    if (-not [PackageTestWindows]::DoubleClick($window, [int]($bounds.Left + $bounds.Width / 2), [int]($bounds.Top + $bounds.Height / 2))) {
        throw 'Could not click the local connection search.'
    }
    Wait-For {
        ([Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $searchName)).Current.HasKeyboardFocus
    } 'AwAUI focus in local search'
    if ([PackageTestWindows]::KeyboardFocus($window) -ne $window) {
        throw "Local search has AwAUI focus, but the remote input child still owns Win32 focus: $([PackageTestWindows]::FindFocusedRdpInput($window))."
    }
    $start = @(Get-RdpKeyEvents).Count
    if (-not [PackageTestWindows]::TypeBAtKeyboardFocus($window)) { throw 'Could not type at the focused window.' }
    Wait-For {
        $element = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $searchName)
        $element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ieq 'b'
    } 'normal keyboard messages reaching the local search'
    $search = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $searchName)
    $search.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('')
    if (Get-RdpKeyEvents | Select-Object -Skip $start | Where-Object { $_ -match '^(?:Press|Release)56$' }) {
        throw 'The local search keystroke also reached xrdp.'
    }
    Write-Output "PASS clicking local search reclaimed Win32 focus and the keystroke stayed local ($stage)"
}

function Test-RdpMenuRendering {
    function Assert-MenuPixel([string]$stage, [string]$expected) {
        Wait-For { Find-MenuItem '关闭会话' } 'the visible RDP menu item'
        $box = (Find-MenuItem '关闭会话').Current.BoundingRectangle
        $x = [int]($box.Right - 12)
        $y = [int]($box.Top + $box.Height / 2)
        try {
            Wait-For { [PackageTestWindows]::HasMenuCutout($window) -and
                       ([PackageTestWindows]::RdpMenuPixel($window, $x, $y) -match $expected) } "the painted RDP menu ($stage)" 5
        } catch {
            Write-Output "RDP menu overlap ($stage): $([PackageTestWindows]::RdpMenuPixel($window, $x, $y))"
            throw
        }
        Write-Output "PASS RDP menu overlap ($stage): $([PackageTestWindows]::RdpMenuPixel($window, $x, $y))"
    }

    $size = [PackageTestWindows]::WindowSize($window)
    $viewport = [PackageTestWindows]::RdpViewportSize($window)
    Invoke-Button 'RDP · Fixture RDP的会话操作'
    Assert-MenuPixel 'dark ellipsis' '^workspace #(171e28|2b3948)$'
    if ([PackageTestWindows]::RdpViewportSize($window) -ne $viewport) { throw 'The open menu changed the native viewport.' }
    [void][PackageTestWindows]::PressEscape($window)
    Wait-For { -not (Find-MenuItem '关闭会话') -and -not [PackageTestWindows]::HasMenuCutout($window) } 'the restored RDP viewport'

    if (-not [PackageTestWindows]::Resize($window, 820, 590)) { throw 'Could not narrow the RDP workspace.' }
    Invoke-Button '浅色'
    Wait-For { Find-Buttons '深色' } 'the light workspace'
    $tab = (Find-Buttons 'RDP · Fixture RDP' | Select-Object -First 1).Current.BoundingRectangle
    if (-not [PackageTestWindows]::RightClick($window, [int]($tab.Left + $tab.Width / 2), [int]($tab.Top + $tab.Height / 2))) {
        throw 'Could not open the context menu of the compact RDP tab.'
    }
    Assert-MenuPixel 'light right-click' '^workspace #(ffffff|dce5ee)$'
    [void][PackageTestWindows]::PressEscape($window)
    Wait-For { -not (Find-MenuItem '关闭会话') -and -not [PackageTestWindows]::HasMenuCutout($window) } 'the restored compact RDP viewport'
    Invoke-Button '深色'
    if (-not [PackageTestWindows]::Resize($window, $size[0], $size[1])) { throw 'Could not restore the RDP workspace size.' }
    if ((Get-RdpCount) -ne 1) { throw 'Inspecting the menus reconnected RDP.' }
}

function Test-RdpShortcut([string]$stage) {
    $shortcut = '发送 Ctrl+Alt+Del 到远程会话'
    if ($stage -eq 'initial') {
        Invoke-Button '终端 · Fixture SSH的会话操作'
        Wait-For { Find-MenuItem '重新启动' } 'the terminal session menu'
        if (Find-MenuItem $shortcut) { throw 'The SSH tab exposed the RDP-only shortcut.' }
        Invoke-Button 'RDP · Fixture RDP'
    }
    Wait-For { (Read-RdpKeyLog) -match 'Virtual core keyboard' } 'the Xorg keyboard recorder'

    $start = @(Get-RdpKeyEvents).Count
    if ($stage -eq 'initial') {
        Wait-For { [PackageTestWindows]::RdpViewportSize($window) } 'the RDP viewport before opening the menu'
        $viewport = [PackageTestWindows]::RdpViewportSize($window)
        $tab = (Find-Buttons 'RDP · Fixture RDP' | Select-Object -First 1).Current.BoundingRectangle
        if (-not [PackageTestWindows]::RightClick($window, [int]($tab.Left + $tab.Width / 2), [int]($tab.Top + $tab.Height / 2))) {
            throw 'Could not open the RDP tab menu with the right mouse button.'
        }
        Wait-For { (Find-MenuItem $shortcut) -and [PackageTestWindows]::HasMenuCutout($window) } 'the tab menu clipped out of the native pane'
        if ([PackageTestWindows]::RdpViewportSize($window) -ne $viewport) { throw 'Opening the tab menu hid or resized the remote desktop.' }
        Invoke-MenuItem $shortcut
    } else { Invoke-SessionAction 'RDP · Fixture RDP' $shortcut }
    try {
        Wait-For {
            $errorNotice = Has-Label 'RDP 控件无法发送'
            if ($errorNotice) { throw $errorNotice }
            Has-Label '已向当前会话发送 Ctrl+Alt+Del'
        } 'the workspace shortcut feedback' 8
    } catch {
        Write-Output "RDP shortcut state · viewport $([PackageTestWindows]::RdpViewportSize($window)) · status $(Has-Label "127.0.0.1:$rdpPort ·") · menu open $([bool](Find-MenuItem $shortcut))"
        throw
    }
    $expected = '(?<!\S)Press37 Press64 (?:Release107 )?Press107 Release107 Release64 Release37(?!\S)'
    Wait-For {
        $shortcutEvents = Get-RdpKeyEvents | Select-Object -Skip $start | Where-Object { $_ -match '^(?:Press|Release)(?:37|64|107)$' }
        ($shortcutEvents -join ' ') -match $expected
    } "Ctrl+Alt+Delete press and release in the RDP session ($stage)"
    Write-Output "PASS xorgxrdp received Ctrl+Alt+Delete on the active tab ($stage)"
    Wait-For { -not [PackageTestWindows]::HasMenuCutout($window) } 'the unclipped desktop after closing the tab menu'

    Wait-For { [PackageTestWindows]::ClickRdpViewport($window) } 'the foreground RDP viewport' 5
    Wait-For { [PackageTestWindows]::FindFocusedRdpInput($window) -ne [IntPtr]::Zero } 'focus in the RDP input child'
    $start = @(Get-RdpKeyEvents).Count
    Wait-For {
        $keys = Get-RdpKeyEvents | Select-Object -Skip $start | Where-Object { $_ -match '^(?:Press|Release)38$' }
        if (($keys -join ' ') -match '(?<!\S)Press38 Release38(?!\S)') { return $true }
        # The ActiveX input channel can take longer to resume than the Windows focus change.
        [void][PackageTestWindows]::SendFocusedRdpProbeKey($window)
        return $false
    } "ordinary key press and release in the focused RDP session ($stage)" 10
    Write-Output "PASS the focused RDP input window forwarded an ordinary key to xorgxrdp ($stage)"

    if ($stage -ne 'initial') { Test-RdpLocalKeyboardFocus $stage }

    if ($stage -eq 'initial') {
        Invoke-Button 'RDP · Fixture RDP的会话操作'
        Wait-For { (Find-MenuItem $shortcut) -and [PackageTestWindows]::HasMenuCutout($window) } 'the same clipping from the ellipsis button'
        if ([PackageTestWindows]::RdpViewportSize($window) -ne $viewport) { throw 'Opening the ellipsis menu hid or resized the remote desktop.' }
        if (-not [PackageTestWindows]::PressEscape($window)) { throw 'Could not dismiss the RDP menu with Escape.' }
        Wait-For { -not (Find-MenuItem $shortcut) -and -not [PackageTestWindows]::HasMenuCutout($window) } 'Escape restoring the unobstructed RDP desktop'
        Write-Output 'PASS right-click and ellipsis kept the same RDP viewport, and Escape restored the full native region'
    }

    Invoke-Button '终端 · Fixture SSH'
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'the original SSH tab'
    if ((Get-SshCount) -ne 1) { throw 'The RDP keyboard test reconnected the original SSH session.' }
}
function Get-SshCount { [int](Use-Docker exec $fixture sh -c 'wc -l < /home/probe/shell.log') }
function Get-SshPtys { Use-Docker exec $fixture cut -d ' ' -f 2 /home/probe/shell.log }

function Test-TerminalCrashCleanup {
    $before = Get-SshCount
    $children = @()
    $app = Start-Process -FilePath $executable -PassThru
    try {
        Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the disposable crash test workspace'
        $window = $app.MainWindowHandle
        Wait-For { Find-TreeConnection 'Fixture SSH' } 'the SSH profiles in the crash test workspace'
        Open-TreeConnection 'Fixture SSH'
        Wait-For { (Get-SshCount) -eq ($before + 1) } 'the first crash test SSH login'
        Open-TreeConnection 'Crash fixture SSH'
        Wait-For { (Get-SshCount) -eq ($before + 2) } 'the second crash test SSH login'
        $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'" |
            Where-Object ExecutablePath -eq $terminal | ForEach-Object { Get-Process -Id $_.ProcessId })
        if ($children.Count -ne 2) { throw 'Expected two packaged SSH terminal processes in the crash fixture.' }

        $app.Kill()
        Wait-For { $app.HasExited } 'the forcibly terminated ModernRemote process' 10
        Wait-For { -not ($children | Where-Object { -not $_.HasExited }) } 'both terminal processes to exit after their parent was killed' 10
        Write-Output 'PASS forcing ModernRemote to exit also ended both existing OpenSSH sessions'
    } finally {
        if (-not $app.HasExited) {
            $children += @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'" |
                Where-Object ExecutablePath -eq $terminal | ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue })
            Stop-Process -Id $app.Id -ErrorAction SilentlyContinue
        }
        $children | Where-Object { -not $_.HasExited } | Stop-Process -ErrorAction SilentlyContinue
    }
}

function Test-SshFailure([string]$name) {
    Open-TreeConnection $name
    Wait-For { (Has-Label "$name · 终端已退出（255）") -and (Has-Label '终端画面') } "SSH exit while leaving $name on screen"
    Invoke-SessionAction "终端 · $name" '关闭会话'
    Wait-For { Has-Label 'Fixture SSH · 终端已打开' } "the original terminal after closing $name"
    if ((Get-SshCount) -ne 1 -or $ssh.HasExited) { throw "$name changed the original SSH session." }
    Write-Output "PASS $name retained its terminal for error details and left the original SSH session running"
}

function Test-TerminalText([Diagnostics.Process]$process, [string]$pty, [string]$stage) {
    $tab = if ($stage -eq 'second') { "终端 · $copyName" } else { '终端 · Fixture SSH' }
    Focus-Terminal $tab
    $sample = '中日한 café e' + [char]0x0301 + ' ' + [char]::ConvertFromUtf32(0x20000)
    $remotePath = "/home/probe/terminal-text-$stage.txt"
    $readLine = 'printf ''%s\n'' "$(tty)" > {0}; touch {0}.ready; IFS= read -r test_input; printf ''%s'' "$test_input" >> {0}; touch {0}.done' -f $remotePath
    Wait-For {
        Use-Docker exec $fixture sh -c 'if test -f /home/probe/terminal-ready.log; then grep -m 1 -Fx -- "$1" /home/probe/terminal-ready.log || :; fi' sh $pty
    } "the shell prompt on $pty ($stage)"
    if (-not [PackageTestWindows]::SendTerminalText($window, $process.Id, "$readLine`r")) {
        throw "Could not start the line reader on the embedded test terminal ($stage)."
    }
    Wait-For {
        Use-Docker exec $fixture sh -c 'if test -f "$1.ready"; then printf ready; fi' sh $remotePath
    } "the line reader on $pty ($stage)"
    if (-not [PackageTestWindows]::SendTerminalText($window, $process.Id, "$sample`r")) {
        throw "Could not send Unicode text to the embedded test terminal ($stage)."
    }
    $expected = [Convert]::ToHexString([Text.Encoding]::UTF8.GetBytes("$pty`n$sample"))
    Wait-For {
        Use-Docker exec $fixture sh -c 'if test -f "$1.done"; then printf ready; fi' sh $remotePath
    } "the response from the $stage SSH terminal"
    $bytes = Use-Docker exec $fixture od -An -v -tx1 $remotePath
    $actual = ($bytes -join '') -replace '\s', ''
    if ($actual -ne $expected) {
        throw "Unexpected terminal bytes ($stage). Expected $expected, received $actual."
    }
    Write-Output "PASS Unicode text arrived as the expected UTF-8 bytes from $pty ($stage)"
}

function Focus-Terminal([string]$tab) {
    $terminalSurface = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '终端画面')
    $bounds = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $terminalSurface).Current.BoundingRectangle
    if (-not [PackageTestWindows]::DoubleClick($window, [int]($bounds.Left + $bounds.Width / 2), [int]($bounds.Top + $bounds.Height / 2))) {
        throw 'Could not click the terminal viewport.'
    }
    Wait-For {
        $surface = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $terminalSurface)
        $surface -and $surface.Current.HasKeyboardFocus
    } "the focused AwAUI terminal on $tab" 8
}

function Test-TerminalClipboard([string]$pty) {
    Add-Type -AssemblyName PresentationCore
    $savedClipboard = [Windows.Clipboard]::GetDataObject()
    $sequence = [PackageTestWindows]::GetClipboardSequenceNumber()
    $surfaceName = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '终端画面')
    $surface = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $surfaceName)
    $bounds = $surface.Current.BoundingRectangle
    try {
        Focus-Terminal '终端 · Fixture SSH'
        $sample = '粘贴 café ' + [char]::ConvertFromUtf32(0x20000)
        foreach ($method in 'Ctrl+V', 'Ctrl+Shift+V', 'Shift+Insert', 'menu') {
            $path = "/home/probe/clipboard-" + ($method -replace '\+', '-')
            $reader = 'printf ''%s\n'' "$(tty)" > {0}; touch {0}.ready; IFS= read -r first; IFS= read -r second; printf ''%s\n%s'' "$first" "$second" >> {0}; touch {0}.done' -f $path
            if (-not [PackageTestWindows]::SendTerminalText($window, 0, "$reader`r")) { throw 'Could not start the clipboard line reader.' }
            Wait-For { Use-Docker exec $fixture sh -c 'if test -f "$1.ready"; then printf ready; fi' sh $path } "the $method clipboard reader"
            if ([PackageTestWindows]::GetClipboardSequenceNumber() -ne $sequence) { throw 'The desktop clipboard changed during the test.' }
            [Windows.Clipboard]::SetText("$sample`r`nsecond line")
            $sequence = [PackageTestWindows]::GetClipboardSequenceNumber()
            if ($method -eq 'menu') {
                if (-not [PackageTestWindows]::RightClick($window, [int]($bounds.Left + 100), [int]($bounds.Top + 100))) {
                    throw 'Could not open the terminal menu.'
                }
                Invoke-MenuItem '粘贴'
            } else {
                $key = if ($method -eq 'Shift+Insert') { 0x2D } else { 0x56 }
                Wait-For { [PackageTestWindows]::TerminalShortcut($window, $key, $method -ne 'Shift+Insert', $method -ne 'Ctrl+V') } "the foreground terminal for $method" 5
            }
            Start-Sleep -Milliseconds 200
            if (-not [PackageTestWindows]::SendTerminalEnter($window, 0)) { throw 'Could not submit the pasted text.' }
            Wait-For { Use-Docker exec $fixture sh -c 'if test -f "$1.done"; then printf ready; fi' sh $path } "complete multiline input via $method" 9
            $actual = ((Use-Docker exec $fixture od -An -v -tx1 $path) -join '') -replace '\s', ''
            $expected = [Convert]::ToHexString([Text.Encoding]::UTF8.GetBytes("$pty`n$sample`nsecond line"))
            if ($actual -ne $expected) { throw "Unexpected Unicode or line endings via $method." }
            Write-Output "PASS $method pasted exact multiline Unicode into the OpenSSH session"
        }

    } finally {
        if ([PackageTestWindows]::GetClipboardSequenceNumber() -eq $sequence) {
            if ($savedClipboard) { [Windows.Clipboard]::SetDataObject($savedClipboard, $true) }
            else { [Windows.Clipboard]::Clear() }
        }
    }
}

function Test-TerminalZoom {
    function Read-Columns([string]$stage) {
        $sizeFile = "zoom-$stage.txt"
        if (-not [PackageTestWindows]::SendTerminalText($window, 0, "[Console]::WindowWidth | Set-Content $sizeFile`r")) {
            throw 'Could not query the PowerShell console width.'
        }
        $path = Join-Path $work $sizeFile
        Wait-For { (Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Length -gt 0) } "the console width $stage"
        [int](Get-Content -LiteralPath $path -Raw)
    }
    function Scroll-Terminal([bool]$up) {
        $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '终端画面')
        $bounds = [Windows.Automation.AutomationElement]::FromHandle($window).FindFirst('Descendants', $condition).Current.BoundingRectangle
        if (-not [PackageTestWindows]::ControlWheel($window, [int]($bounds.Left + $bounds.Width / 2), [int]($bounds.Top + $bounds.Height / 2), $up)) {
            throw 'Could not send Ctrl+wheel to the foreground terminal fixture.'
        }
    }

    $before = Read-Columns 'before'
    Scroll-Terminal $true
    $larger = Read-Columns 'in'
    if ($larger -ge $before) { throw "Zoom in did not reduce the ConPTY column count ($before -> $larger)." }
    Invoke-Button '终端 · Fixture SSH'
    Invoke-Button '终端 · Fixture PowerShell'
    Focus-Terminal '终端 · Fixture PowerShell'
    if ((Read-Columns 'after-tab-switch') -ne $larger) { throw 'Switching tabs discarded the terminal font size.' }
    Scroll-Terminal $false
    $restored = Read-Columns 'out'
    if ($restored -ne $before) { throw "Zoom out did not restore the original column count ($larger -> $restored; expected $before)." }
    Write-Output "PASS Ctrl+wheel changed the live PowerShell columns ($before -> $larger -> $restored) and survived switching tabs"
}

function Write-MemorySample([string]$stage) {
    $app.Refresh()
    Write-Output "METRIC $stage startup_ms=$($clock.ElapsedMilliseconds) app_working_MiB=$([Math]::Round($app.WorkingSet64 / 1MB,1))"
}

function Test-WindowPlacement {
    $geometryPath = Join-Path $config 'window.json'
    if (-not (Get-Content -LiteralPath $geometryPath -Raw | ConvertFrom-Json).Maximized) {
        throw 'Closing the maximized window did not save that state.'
    }
    $placementApp = Start-Process -FilePath $executable -PassThru
    try {
        Wait-For { $placementApp.Refresh(); $placementApp.MainWindowHandle -ne 0 -and [PackageTestWindows]::IsZoomed($placementApp.MainWindowHandle) } 'the restored maximized window' 12
        $caption = [Windows.Automation.AutomationElement]::FromHandle($placementApp.MainWindowHandle)
        $close = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '关闭窗口')
        Wait-For { $caption.FindFirst('Descendants', $close) } 'the restored caption'
        $caption.FindFirst('Descendants', $close).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-For { $placementApp.HasExited } 'the maximized fixture to close' 10
    } finally {
        if (-not $placementApp.HasExited) { $placementApp.Kill() }
    }
    Set-Content -LiteralPath $geometryPath -Encoding utf8 -Value '{"X":-50000,"Y":50000,"Width":30000,"Height":30000,"Maximized":false}'
    $placementApp = Start-Process -FilePath $executable -PassThru
    try {
        Wait-For { $placementApp.Refresh(); $placementApp.MainWindowHandle -ne 0 -and [PackageTestWindows]::FitsMonitorWorkArea($placementApp.MainWindowHandle) } 'off-screen saved bounds to be clamped into the work area' 12
        Write-Output 'PASS maximized state restored and stale off-screen window bounds clamped'
    } finally {
        if (-not $placementApp.HasExited) { $placementApp.Kill() }
        Remove-Item -LiteralPath $geometryPath -ErrorAction SilentlyContinue
    }
}

function Test-StartupConnections {
    $data = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json -AsHashtable
    $entries = @{}
    foreach ($entry in $data.Entries) { $entries[$entry.Name] = $entry }
    $autoOpen = @('Fixture CMD', 'Refused RDP', 'Fixture RDP', 'Fixture PowerShell')
    $data.Entries = @(
        foreach ($name in $autoOpen) {
            $entries[$name].OpenOnStartup = $true
            $entries[$name]
        }
        $entries['Fixture SSH']['Parent'] = $null
        $entries['Fixture SSH']
    )
    $data | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $settingsPath -Encoding utf8
    $rdpBefore = Get-RdpCount
    $sshBefore = Get-SshCount
    $app = Start-Process -FilePath $executable -PassThru
    try {
        Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the restarted workspace'
        $window = $app.MainWindowHandle
        Wait-For { (Has-Label '输入 RDP 密码') -and (Find-Buttons '终端 · Fixture CMD') } 'CMD and the startup RDP password prompt'
        if ((Get-SessionCount) -ne 1) { throw 'The startup queue should pause at the RDP password prompt.' }
        Invoke-Button '取消'
        $warning = 'Do you want to connect|是否仍要连接|仍然连接'
        Wait-For { (Find-CertificateDialog $warning) -or (Has-Label 'Fixture PowerShell · 终端已打开') } 'the next startup connections'
        if ($dialog = Find-CertificateDialog $warning) { Confirm-FixtureCertificate $dialog $fixtureThumbprint }
        Wait-For { (Has-Label 'Fixture PowerShell · 终端已打开') -and (Get-SessionCount) -eq 3 } 'the three opted-in sessions'
        Invoke-Button 'RDP · Fixture RDP'
        Wait-For { (Has-Label "127.0.0.1:$rdpPort · 已连接") -and (Get-RdpCount) -eq ($rdpBefore + 1) } 'the automatically opened RDP login'
        if ((Find-Buttons 'RDP · Refused RDP') -or (Get-SshCount) -ne $sshBefore) { throw 'Canceled or disabled connections opened during startup.' }
        Open-TreeConnection 'Fixture CMD'
        Focus-Terminal '终端 · Fixture CMD'
        $proof = Join-Path $work 'startup-proof.txt'
        if (-not [PackageTestWindows]::SendTerminalText($window, 0, "echo startup>startup-proof.txt`rexit 0`r")) {
            throw 'Could not send commands to the automatically opened CMD.'
        }
        Wait-For { (Test-Path -LiteralPath $proof) -and (Has-Label 'Fixture CMD · 终端已退出') } 'the original CMD accepting input after automatic tab switches'
        if ((Get-SessionCount) -ne 3) { throw 'Manually opening a startup entry duplicated its tab.' }
        Invoke-SessionAction '终端 · Fixture CMD' '关闭会话'
        Wait-For { (Get-SessionCount) -eq 2 } 'the automatically opened tab to close normally'
        Invoke-Button '关闭窗口'
        Wait-For { $app.HasExited } 'the startup fixture to close'
        Write-Output 'PASS startup CMD, PowerShell and saved RDP, canceling a password prompt, disabled SSH, and tab reuse'
    } finally {
        if (-not $app.HasExited) { $app.Kill() }
    }
}

function Test-TreeOrganization {
    function Read-Entries { (Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json).Entries }
    function Drag-TreeRow([string]$source, [string]$destination, [double]$spot) {
        $from = (Find-TreeConnection $source).Current.BoundingRectangle
        $to = (Find-TreeConnection $destination).Current.BoundingRectangle
        if ($from.IsEmpty -or $to.IsEmpty -or -not [PackageTestWindows]::Drag($window,
                [int]($from.Left + $from.Width / 2), [int]($from.Top + $from.Height / 2),
                [int]($to.Left + $to.Width / 2), [int]($to.Top + $to.Height * $spot))) {
            throw "Could not drag $source onto $destination."
        }
    }
    function Click-TreeRow([string]$name, [bool]$control) {
        $bounds = (Find-TreeConnection $name).Current.BoundingRectangle
        Wait-For {
            [PackageTestWindows]::ClickAt($window, [int]($bounds.Left + $bounds.Width / 2),
                [int]($bounds.Top + $bounds.Height / 2), $control)
        } "foreground tree selection of $name" 4
    }

    Drag-TreeRow 'Arrange B' 'Arrange A' 0.2
    Wait-For { ((Read-Entries | Where-Object Parent -eq $arrangeSource | Select-Object -ExpandProperty Name) -join ',') -eq 'Arrange B,Arrange A,Arrange Inner' } 'the reordered folder'
    Click-TreeRow 'Arrange B' $false
    Click-TreeRow 'Arrange A' $true
    Wait-For { Has-Label '已选 2 项' } 'the two selected rows'
    Drag-TreeRow 'Arrange B' 'Arrange Target' 0.5
    Wait-For { ((Read-Entries | Where-Object Parent -eq $arrangeTarget | Select-Object -ExpandProperty Name) -join ',') -eq 'Arrange B,Arrange A' } 'both entries in the target folder in order'
    Drag-TreeRow 'Arrange Inner' 'Arrange Target' 0.5
    Wait-For { ((Read-Entries | Where-Object Id -eq $arrangeInner).Parent -eq $arrangeTarget) } 'the nested folder moving under its target'
    if ((Read-Entries | Where-Object Name -eq 'Arrange Child').Parent -ne $arrangeInner) { throw 'Moving the folder detached its child.' }
    Drag-TreeRow 'Arrange Target' 'Arrange Inner' 0.5
    Wait-For { -not (Has-Label '移到根目录') } 'the invalid drag ending'
    if ((Read-Entries | Where-Object Id -eq $arrangeTarget).Parent) { throw 'Dragging a folder into its own child changed the hierarchy.' }
    Drag-TreeRow 'Arrange Target' 'Arrange Source' 0.15
    Wait-For { ((Read-Entries | Where-Object { $_.Name -like 'Arrange*' -and -not $_.Parent } | Select-Object -ExpandProperty Name) -join ',') -eq 'Arrange Target,Arrange Source' } 'the reordered root folders'

    Invoke-TreeAction 'Arrange A' '编辑'
    $editorName = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::NameProperty, '连接属性')
    Wait-For { $root.FindFirst('Descendants', $editorName) } 'the editor dialog'
    $bounds = $root.FindFirst('Descendants', $editorName).Current.BoundingRectangle
    $x = [int]($bounds.Left + $bounds.Width * 0.12)
    $y = [int]($bounds.Top + $bounds.Width * 0.06)
    if (-not [PackageTestWindows]::Drag($window, $x, $y, ($x + 80), ($y + 35))) { throw 'Could not drag the editor.' }
    Wait-For { $root.FindFirst('Descendants', $editorName).Current.BoundingRectangle.Left -gt ($bounds.Left + 40) } 'the translated editor dialog'
    Invoke-Button '取消'
    Write-Output 'PASS reordered connections and folders, moved a multi-selection and a subtree, rejected a cycle, and dragged the editor heading'
}

$image = 'modernremote-validation:bookworm'
$fixture = "modernremote-test-$runId"
$credential = [Guid]::NewGuid()
$credentialName = "ModernRemote/$($credential.ToString('N'))"
$settingsPath = Join-Path $config 'connections.json'
$oldDataDirectory = $env:MODERNREMOTE_DATA_DIR
$oldPassword = $env:MODERNREMOTE_FIXTURE_PASSWORD
$oldPlatform = $env:AWAUI_PLATFORM
$rdpAuthentication = if ($RejectUntrustedRdp) { 'Require' } else { 'Warn' }
$closedPort = [Net.Sockets.Socket]::new('InterNetwork', 'Stream', 'Tcp')
$app = $ssh = $secondSsh = $root = $null
$driveLetter = $driveSource = $null
$driveMounted = $false
try {
    Use-Docker build --tag $image (Join-Path $PSScriptRoot 'package-fixture') | Out-Host
    $closedPort.ExclusiveAddressUse = $true
    $closedPort.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, 0))
    $refusedPort = $closedPort.LocalEndPoint.Port
    $fixturePassword = 'MR6!' + [Guid]::NewGuid().ToString('N')
    $env:MODERNREMOTE_FIXTURE_PASSWORD = $fixturePassword
    $recordRdp = if ($VerifyRdpKeyboard) { 1 } else { 0 }
    $singleAttempt = if ($VerifySshFailure) { 1 } else { 0 }
    $dockerDevices = @()
    if ($VerifyRdpDrives) {
        $existingDrives = [IO.DriveInfo]::GetDrives().Name
        $driveLetter = 'Z', 'Y', 'X', 'W', 'V' | Where-Object { "${_}:\" -notin $existingDrives } | Select-Object -First 1
        if (-not $driveLetter) { throw 'No free drive letter is available for the disposable RDP fixture.' }
        $driveSource = (New-Item -ItemType Directory -Path (Join-Path $work 'drive-source')).FullName
        $driveMarker = "modernremote-$runId"
        [IO.File]::WriteAllText((Join-Path $driveSource 'readback.txt'), $driveMarker)
        & subst.exe "${driveLetter}:" $driveSource
        if ($LASTEXITCODE) { throw 'Could not map the disposable RDP fixture directory.' }
        $driveMounted = $true
        $dockerDevices = @('--device', '/dev/fuse', '--cap-add', 'SYS_ADMIN')
    }
    Use-Docker run --rm --detach --name $fixture --env MODERNREMOTE_FIXTURE_PASSWORD --env "MODERNREMOTE_FIXTURE_RECORD_RDP=$recordRdp" --env "MODERNREMOTE_FIXTURE_SSH_SINGLE_ATTEMPT=$singleAttempt" --publish 127.0.0.1::3389 --publish 127.0.0.1::22 @dockerDevices $image | Out-Null
    $started = $true
    $rdpPort = [int]((Use-Docker port $fixture '3389/tcp') -split ':')[-1]
    $sshPort = [int]((Use-Docker port $fixture '22/tcp') -split ':')[-1]
    Wait-For { Use-Docker exec $fixture sh -c 'pgrep -x xrdp > /dev/null && pgrep -x sshd > /dev/null && echo ready || :' } 'the isolated servers'
    & cmdkey.exe "/generic:$credentialName" /user:probe "/pass:$env:MODERNREMOTE_FIXTURE_PASSWORD" | Out-Null
    if ($LASTEXITCODE) { throw 'Could not store the disposable test credential.' }
    $saved = $true
    $env:MODERNREMOTE_FIXTURE_PASSWORD = $oldPassword
    $sshKeygen = Join-Path (Split-Path $terminal) 'ssh-keygen.exe'
    $identity = Join-Path $work 'fixture identity'
    & $sshKeygen -q -t ed25519 -N '' -f $identity
    if ($LASTEXITCODE) { throw 'Could not create a disposable SSH client key.' }
    Use-Docker exec $fixture install -d -m 0700 -o probe -g probe /home/probe/.ssh
    Use-Docker cp ($identity + '.pub') "${fixture}:/home/probe/.ssh/authorized_keys"
    Use-Docker exec $fixture chown probe:probe /home/probe/.ssh/authorized_keys
    Use-Docker exec $fixture chmod 600 /home/probe/.ssh/authorized_keys
    $knownHosts = Join-Path $work 'fixture_known_hosts'
    $wrongHosts = Join-Path $work 'wrong_known_hosts'
    $hostKey = (Use-Docker exec $fixture cat /etc/ssh/ssh_host_ed25519_key.pub) -split ' '
    $clientKey = (Get-Content -LiteralPath ($identity + '.pub') -Raw) -split ' '
    Set-Content -LiteralPath $knownHosts -Encoding ascii -Value "[127.0.0.1]:$sshPort $($hostKey[0]) $($hostKey[1])"
    Set-Content -LiteralPath $wrongHosts -Encoding ascii -Value "[127.0.0.1]:$sshPort $($clientKey[0]) $($clientKey[1])"
    $baseCommand = 'ssh -F NUL -tt -o BatchMode=yes -o StrictHostKeyChecking=yes -o IdentitiesOnly=yes -i "{0}"' -f $identity
    $sshCommand = '{0} -o "UserKnownHostsFile={1}" -p {2} probe@127.0.0.1' -f $baseCommand, $knownHosts.Replace('\','/'), $sshPort
    $refusedCommand = 'ssh -F NUL -o BatchMode=yes -p {0} probe@127.0.0.1' -f $refusedPort
    $rejectedCommand = '{0} -o "UserKnownHostsFile={1}" -p {2} probe@127.0.0.1' -f $baseCommand, $wrongHosts.Replace('\','/'), $sshPort
    $localProof = Join-Path $work 'local-proof.txt'
    $moveFolder = [Guid]::NewGuid()
    $arrangeSource = [Guid]::NewGuid()
    $arrangeTarget = [Guid]::NewGuid()
    $arrangeInner = [Guid]::NewGuid()
    @{
        Entries = @(
            @{
                Id = [Guid]::NewGuid(); Name = 'Fixture RDP'; Host = '127.0.0.1'; Port = $rdpPort; Protocol = 'RDP'
                User = 'probe'; RedirectClipboard = $false; RdpLoadBalanceInfo = 'tsv://fixture'
                Description = "Loopback fixture`nInitial note"
                Tags = @(@{ Name = 'Native test'; Color = 'violet' })
                RedirectDriveLetters = $driveLetter
                RdpServerAuthentication = $rdpAuthentication; RdpPerformance = @{ ColorDepth = 24; CacheBitmaps = $false; Wallpaper = $false }
            }
            @{ Id = [Guid]::NewGuid(); Name = 'Fixture SSH'; Protocol = 'TERMINAL'; TerminalCommand = $sshCommand }
            @{ Id = [Guid]::NewGuid(); Name = 'Fixture CMD'; Protocol = 'TERMINAL'; TerminalCommand = 'cmd /d /q'; TerminalWorkingDirectory = $work }
            @{ Id = [Guid]::NewGuid(); Name = 'Fixture PowerShell'; Protocol = 'TERMINAL'; TerminalCommand = 'powershell -NoLogo -NoProfile'; TerminalWorkingDirectory = $work }
            @{ Id = $moveFolder; Name = 'Drag test folder'; Folder = $true; Collapsed = $true }
            @{ Id = [Guid]::NewGuid(); Name = 'Refused RDP'; Host = '127.0.0.1'; Port = $refusedPort; Protocol = 'RDP'; RedirectClipboard = $false }
            if ($VerifySshFailure) {
                @{ Id = [Guid]::NewGuid(); Name = 'Refused SSH'; Protocol = 'TERMINAL'; TerminalCommand = $refusedCommand }
                @{ Id = [Guid]::NewGuid(); Name = 'Rejected SSH'; Protocol = 'TERMINAL'; TerminalCommand = $rejectedCommand }
            }
            if ($VerifyRdpIdle) {
                @{
                    Id = [Guid]::NewGuid(); Name = 'Idle fixture RDP'; Host = '127.0.0.1'; Port = $rdpPort; Protocol = 'RDP'
                    User = 'probe'; Credential = $credential; RdpIdleMinutes = 1; RdpAlertOnIdle = $true
                }
            }
            if ($RejectUntrustedRdp) {
                @{ Id = [Guid]::NewGuid(); Name = 'Default RDP'; Host = '127.0.0.1'; Port = $rdpPort; Protocol = 'RDP'; User = 'probe'; Credential = $credential; RedirectClipboard = $false }
                @{ Id = [Guid]::NewGuid(); Name = $longSshName; Protocol = 'TERMINAL'; TerminalCommand = $sshCommand }
            }
            if ($VerifyTerminalCrashCleanup) {
                @{ Id = [Guid]::NewGuid(); Name = 'Crash fixture SSH'; Protocol = 'TERMINAL'; TerminalCommand = $sshCommand }
            }
            if ($VerifyTreeOrganization) {
                @{ Id = $arrangeSource; Name = 'Arrange Source'; Folder = $true }
                @{ Id = [Guid]::NewGuid(); Parent = $arrangeSource; Name = 'Arrange A'; Protocol = 'TERMINAL'; TerminalCommand = 'cmd' }
                @{ Id = [Guid]::NewGuid(); Parent = $arrangeSource; Name = 'Arrange B'; Protocol = 'TERMINAL'; TerminalCommand = 'cmd' }
                @{ Id = $arrangeInner; Parent = $arrangeSource; Name = 'Arrange Inner'; Folder = $true }
                @{ Id = [Guid]::NewGuid(); Parent = $arrangeInner; Name = 'Arrange Child'; Protocol = 'TERMINAL'; TerminalCommand = 'cmd' }
                @{ Id = $arrangeTarget; Name = 'Arrange Target'; Folder = $true; Collapsed = $true }
            }
        )
    } | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 -LiteralPath $settingsPath
    $env:MODERNREMOTE_DATA_DIR = $config
    $env:AWAUI_PLATFORM = $null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $executable -PassThru
    Wait-For { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'the unpacked ModernRemote window'
    $window = $app.MainWindowHandle
    $root = [Windows.Automation.AutomationElement]::FromHandle($window)
    Wait-For { Has-Label '添加连接、目录或临时连接' } 'the workspace'
    $clock.Stop()
    Write-MemorySample 'empty'
    Test-WindowCaption
    if ($VerifyTreeOrganization) { Test-TreeOrganization }

    if (-not $RejectUntrustedRdp) {
        Use-Docker exec $fixture openssl x509 -in /etc/xrdp/fixture-cert.pem -noout -fingerprint -sha256 | Out-Host
        $fingerprintLine = Use-Docker exec $fixture openssl x509 -in /etc/xrdp/fixture-cert.pem -noout -fingerprint -sha1
        $fingerprintLine | Out-Host
        $fixtureThumbprint = ConvertTo-Thumbprint ($fingerprintLine -replace '^.*=', '')
        if (-not $fixtureThumbprint) { throw 'Could not read the new xrdp certificate thumbprint.' }
        if (-not $ConfirmLoopbackCertificate) {
            Write-Host '如 Windows 显示证书提示，请核对本轮回环测试端点的证书指纹。只需确认这一次测试连接。'
        }
    }
    Invoke-TreeAction 'Fixture RDP' '打开'
    Wait-For { Has-Label '输入 RDP 密码' } 'the password dialog for a saved RDP entry without credentials'
    Wait-For { Has-Label '用户名 · probe' } 'the account shown in the password dialog'
    Invoke-Button '取消'
    if ((Get-SessionCount) -ne 0 -or (Get-RdpCount) -ne 0) { throw 'Canceling the RDP password opened a session.' }
    Invoke-TreeAction 'Fixture RDP' '打开'
    Wait-For { Has-Label 'RDP 登录密码' } 'the password field'
    $byName = [Windows.Automation.AutomationElement]::NameProperty
    $passwordField = $root.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new($byName, 'RDP 登录密码'))
    $passwordField.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($fixturePassword)
    $rememberLogin = $root.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new($byName, '记住密码'))
    $toggleLogin = $null
    if ($rememberLogin.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$toggleLogin)) { $toggleLogin.Toggle() }
    else { $rememberLogin.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Invoke-Button '连接'
    Wait-For {
        $profileText = Get-Content -Raw -LiteralPath $settingsPath
        $entry = ($profileText | ConvertFrom-Json).Entries | Where-Object Name -CEQ 'Fixture RDP'
        $entry.Credential -and -not $profileText.Contains($fixturePassword)
    } 'the saved credential reference without plaintext'
    $storedLogin = (((Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json).Entries | Where-Object Name -CEQ 'Fixture RDP').Credential)
    if (-not [PackageTestWindows]::CredentialExists("ModernRemote/$(([guid]$storedLogin).ToString('N'))")) { throw 'The RDP login credential was not stored.' }
    Write-Output 'PASS RDP password prompt, cancel, and remember via Credential Manager'
    if ($RejectUntrustedRdp) {
        $rejection = 'You cannot proceed because authentication is required|因为需要身份验证|因为要求身份验证'
        Wait-For { Find-CertificateDialog $rejection } 'the Windows certificate rejection dialog'
        $notice = Find-CertificateDialog $rejection
        $label = [Windows.Automation.AutomationElement]::NameProperty
        $confirmation = [Windows.Automation.OrCondition]::new(
            [Windows.Automation.PropertyCondition]::new($label, 'OK'),
            [Windows.Automation.PropertyCondition]::new($label, '确定')
        )
        $acknowledged = $false
        foreach ($dismiss in $notice.FindAll('Descendants', $confirmation)) {
            $invoke = $null
            if ($dismiss.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) {
                $invoke.Invoke()
                $acknowledged = $true
                break
            }
        }
        if (-not $acknowledged -and -not [PackageTestWindows]::CloseOwnedDialog($notice.Current.NativeWindowHandle, $app.Id)) {
            throw 'Could not close the certificate rejection dialog.'
        }
        Wait-For { Has-Label "127.0.0.1:$rdpPort · 连接失败" } 'strict authentication to refuse the untrusted certificate'
        if ((Get-RdpCount) -ne 0) { throw 'The untrusted RDP server logged in a user.' }
        $reason = Has-Label 'RDP 连接已断开（'
        $protocol = Use-Docker exec $fixture grep 'requested.*HYBRID.*selected.*SSL' /var/log/xrdp.log
        if (-not $reason -or -not $protocol) { throw 'Missing RDP disconnect or TLS/NLA negotiation diagnostics.' }
        Write-Output "PASS untrusted RDP refused before login ($reason)"
        Write-Output $protocol
        Wait-For { Has-Label '无法打开连接' } 'the failed RDP connection dialog'
        Invoke-Button '确定'
        Invoke-SessionAction 'RDP · Fixture RDP' '关闭会话'
        Invoke-TreeAction 'Default RDP' '打开'
        $warning = 'Do you want to connect|是否仍要连接|仍然连接'
        Wait-For { Find-CertificateDialog $warning } 'the default policy to warn about the untrusted certificate'
        $notice = Find-CertificateDialog $warning
        if (-not [PackageTestWindows]::CloseOwnedDialog($notice.Current.NativeWindowHandle, $app.Id)) {
            throw 'Could not close the default RDP certificate warning without accepting it.'
        }
        Wait-For { Has-Label "127.0.0.1:$rdpPort · 连接失败" } 'the canceled connection under the default policy'
        Wait-For { Has-Label '无法打开连接' } 'the canceled RDP connection dialog'
        Invoke-Button '确定'
        if ((Get-RdpCount) -ne 0) { throw 'RDP reached the server login without certificate approval.' }
        Write-Output 'PASS default RDP prompts for an untrusted certificate and does not log in when canceled'
        Invoke-SessionAction 'RDP · Default RDP' '关闭会话'
    } else {
        Wait-ForFixtureRdpLogin 'the xrdp session' 1
        if ($VerifyRdpMenuRendering) { Test-RdpMenuRendering }
        if ($VerifyRdpKeyboard) { Test-RdpLocalKeyboardFocus 'first login' }
        Write-MemorySample 'rdp'
        if ($VerifyRdpDrives) { Test-RdpDriveRedirection 'initial' }
    }
    Open-TreeConnection 'Fixture SSH'
    Wait-For {
        Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'"
    } 'the system OpenSSH process'
    $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'")
    if ($children.Count -ne 1 -or $children[0].ExecutablePath -ne $terminal) { throw 'Expected one process running the system OpenSSH.' }
    $child = $children[0]
    $ssh = Get-Process -Id $child.ProcessId
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') -and (Get-SshCount) -eq 1 } 'the OpenSSH interactive shell'
    Write-Output 'PASS double-click opened a single embedded SSH session'
    if ((Use-Docker exec $fixture cat /home/probe/shell.log) -notmatch '^xterm-256color /dev/pts/\d+$') {
        throw 'SSH did not open an interactive xterm-256color PTY.'
    }
    $app.Refresh()
    if ('mstscax.dll' -notin $app.Modules.ModuleName) { throw 'The Windows RDP ActiveX module is missing.' }
    $unexpectedModules = ($app.Modules.ModuleName + $ssh.Modules.ModuleName) |
        Where-Object { $_ -match "$browser|^(coreclr|hostfxr|hostpolicy)\.dll$" }
    if ($unexpectedModules) { throw "Unexpected runtime modules: $($unexpectedModules -join ', ')" }
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'the visible embedded terminal'
    $initialPty = Get-SshPtys | Select-Object -First 1
    Test-TerminalText $ssh $initialPty 'initial'
    if ($VerifyTerminalClipboard) { Test-TerminalClipboard $initialPty }
    if ($VerifySshFailure) {
        Test-SshFailure 'Refused SSH'
        Test-SshFailure 'Rejected SSH'
        Test-TerminalText $ssh $initialPty 'after-ssh-failures'
    }
    Open-TreeConnection 'Fixture CMD'
    Wait-For { Has-Label 'Fixture CMD · 终端已打开' } 'the native CMD shell'
    Focus-Terminal '终端 · Fixture CMD'
    if (-not [PackageTestWindows]::SendTerminalText($window, 0, "cd >local-proof.txt`rexit 7`r")) {
        throw 'Could not send commands to the native CMD shell.'
    }
    Wait-For { (Test-Path -LiteralPath $localProof) -and (Has-Label 'Fixture CMD · 终端已退出（7）') } 'the local working directory and exit'
    if ((Get-Content -LiteralPath $localProof -Raw).Trim() -ne $work) { throw 'CMD used the wrong working directory.' }
    Invoke-SessionAction '终端 · Fixture CMD' '关闭会话'
    Wait-For { Has-Label 'Fixture SSH · 终端已打开' } 'the SSH terminal after closing CMD'
    Open-TreeConnection 'Fixture PowerShell'
    Wait-For { Has-Label 'Fixture PowerShell · 终端已打开' } 'the native PowerShell shell'
    Focus-Terminal '终端 · Fixture PowerShell'
    if ($VerifyTerminalZoom) { Test-TerminalZoom }
    if (-not [PackageTestWindows]::SendTerminalText($window, 0, "'ok' | Set-Content powershell-proof.txt`rexit`r")) {
        throw 'Could not send commands to the native PowerShell shell.'
    }
    $powershellProof = Join-Path $work 'powershell-proof.txt'
    Wait-For { (Test-Path -LiteralPath $powershellProof) -and (Has-Label 'Fixture PowerShell · 终端已退出') } 'PowerShell reading commands and exiting'
    if ((Get-Content -LiteralPath $powershellProof -Raw).Trim() -ne 'ok') { throw 'PowerShell wrote unexpected terminal output.' }
    Invoke-SessionAction '终端 · Fixture PowerShell' '关闭会话'
    Wait-For { Has-Label 'Fixture SSH · 终端已打开' } 'the SSH terminal after closing PowerShell'
    Write-Output 'PASS the local CMD and SSH terminal share the view and keep independent processes'
    Write-Output 'PASS native PowerShell accepted commands and exited from its own terminal tab'
    $windowSize = [PackageTestWindows]::WindowSize($window)
    if (-not [PackageTestWindows]::Resize($window, 820, 590)) { throw 'Could not resize the test workspace.' }
    Invoke-TreeAction 'Fixture RDP' '编辑' -RightClick
    Wait-For { (Has-Label '连接属性') } 'the connection editor above the terminal'
    Wait-For { Has-Label '备注' } 'the connection notes'
    $noteName = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, '备注')
    $notes = [Windows.Automation.AutomationElement]::FromHandle($window).FindAll('Descendants', $noteName) |
        Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Edit } | Select-Object -First 1
    $noteValue = $notes.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    if ($noteValue.Current.Value -cne "Loopback fixture`nInitial note") { throw 'The packaged app did not load the multiline note.' }
    $updatedNote = "Loopback fixture`nUpdated note"
    $noteValue.SetValue($updatedNote)
    Invoke-Button '高级选项'
    Wait-For { Has-Label '返回基本设置' } 'the expanded editor'
    $windowBounds = [Windows.Automation.AutomationElement]::FromHandle($window).Current.BoundingRectangle
    foreach ($action in @('取消', '保存')) {
        $button = Find-Buttons $action | Select-Object -First 1
        if (-not $button -or -not $windowBounds.Contains($button.Current.BoundingRectangle) -or
            $button.Current.BoundingRectangle.IsEmpty) {
            throw "The compact connection editor does not show $action."
        }
    }
    Invoke-Button '保存'
    Wait-For { (Has-Label '已保存连接') -and (Has-Label 'Fixture SSH · 终端已打开') } 'the same terminal after saving the connection'
    $savedRdp = (Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json).Entries |
        Where-Object Name -CEQ 'Fixture RDP'
    if ($savedRdp.Description -cne $updatedNote) { throw 'The multiline description did not survive a package UI save.' }
    if ($savedRdp.Tags.Count -ne 1 -or $savedRdp.Tags[0].Name -cne 'Native test' -or $savedRdp.Tags[0].Color -cne 'violet') {
        throw 'The connection tags did not survive a package UI save.'
    }
    Write-Output 'PASS NativeAOT connection note read and save'
    Write-Output 'PASS a saved tag survived editing the connection in the NativeAOT package'
    if (-not [PackageTestWindows]::Resize($window, $windowSize[0], $windowSize[1])) { throw 'Could not restore the test workspace dimensions.' }
    Write-Output 'PASS native sidebar right-click opened the compact connection editor above an embedded terminal'
    # Wait for AwAUI to publish fresh UI Automation bounds after the native resize.
    Start-Sleep -Milliseconds 250
    $sourceBox = (Find-TreeConnection 'Fixture SSH').Current.BoundingRectangle
    $folderBox = (Find-TreeConnection 'Drag test folder').Current.BoundingRectangle
    if (-not [PackageTestWindows]::Drag($window, [int]($sourceBox.Left + $sourceBox.Width / 2), [int]($sourceBox.Top + $sourceBox.Height / 2),
            [int]($folderBox.Left + $folderBox.Width / 2), [int]($folderBox.Top + $folderBox.Height / 2))) {
        throw 'Could not drag the saved SSH connection.'
    }
    Wait-For {
        try { $entries = (Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json).Entries }
        catch [System.IO.IOException] { return $false }
        catch [System.Management.Automation.ItemNotFoundException] { return $false }
        $moved = $entries | Where-Object Name -CEQ 'Fixture SSH'
        $folder = $entries | Where-Object Id -eq $moveFolder
        $moved.Parent -eq $moveFolder -and -not $folder.Collapsed -and (Has-Label 'Fixture SSH · 终端已打开')
    } 'a persisted drop into the collapsed folder with the SSH session still visible'
    Write-Output 'PASS dragging the saved SSH connection moved it into a closed folder and kept the session running'


    if ($RejectUntrustedRdp) {
        Write-MemorySample 'ssh'
        Write-Output 'PASS SSH after RDP authentication failure, system OpenSSH'
        if (-not [PackageTestWindows]::Resize($window, 700, 520)) { throw 'Could not narrow the workspace for the session strip.' }
        Invoke-TreeAction $longSshName '创建副本'
        $copyName = "$longSshName（副本）"
        Wait-For { Find-TreeConnection $copyName } 'the duplicate SSH connection row'
        $entries = (Get-Content -LiteralPath (Join-Path $config 'connections.json') -Raw | ConvertFrom-Json).Entries
        $source = $entries | Where-Object Name -ceq $longSshName
        $copy = $entries | Where-Object Name -ceq $copyName
        if (-not $copy -or $copy.Id -eq $source.Id -or $copy.TerminalCommand -ne $source.TerminalCommand) {
            throw 'The duplicate must have its own connection ID and reuse the saved command.'
        }
        Open-TreeConnection $copyName
        Wait-For { (Get-SshCount) -eq 2 -and -not (Has-Label 'Fixture SSH · 终端已打开') } 'the second SSH session to be active'
        $second = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'" |
            Where-Object ProcessId -ne $ssh.Id
        $secondSsh = Get-Process -Id $second.ProcessId
        Wait-For { (Has-Label "$copyName · 终端已打开") } 'the visible second terminal'
        $secondPty = Get-SshPtys | Select-Object -Last 1
        if ($secondPty -eq $initialPty) { throw 'The two SSH connections did not open distinct PTYs.' }
        Test-TerminalText $secondSsh $secondPty 'second'
        Write-Output 'PASS duplicated SSH connection authenticated with its existing command'

        Wait-For {
            $button = Find-Buttons "终端 · ${copyName}的会话操作" | Select-Object -First 1
            $button -and -not $button.Current.IsOffscreen
        } 'the active tab menu inside the narrow strip'
        Invoke-SessionAction "终端 · $copyName" '关闭会话'
        Wait-For { $secondSsh.HasExited -and (Has-Label 'Fixture SSH · 终端已打开') } 'the original SSH terminal to return'
        if ((Get-SshCount) -ne 2) { throw 'Restoring the original terminal restarted an SSH session.' }
        Test-TerminalText $ssh $initialPty 'restored'
        Write-Output 'PASS narrow active tab and close button, original SSH terminal restored without reconnecting'
        Invoke-Button '关闭窗口'
        Wait-For { $app.HasExited -and $ssh.HasExited } 'ModernRemote and OpenSSH to exit'
        Write-Output 'PASS native process cleanup'
        if ($VerifyTerminalCrashCleanup) { Test-TerminalCrashCleanup }
        return
    }
    Invoke-TreeAction 'Fixture RDP' '打开'
    Wait-For { (Has-Label "127.0.0.1:$rdpPort · 已连接") -and [PackageTestWindows]::RdpViewportSize($window) } 'reopening the saved RDP activates the same tab'
    Invoke-TreeAction 'Fixture SSH' '打开'
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'reopening saved SSH restores its original terminal'
    if ((Get-SessionCount) -ne 2 -or (Get-RdpCount) -ne 1 -or (Get-SshCount) -ne 1) { throw 'Reopening a saved entry duplicated its session.' }
    Write-Output 'PASS opening already connected RDP and SSH entries activated their original tabs without new logins'
    Write-MemorySample 'rdp+ssh'
    Write-Output 'PASS native dual session, system OpenSSH'
    if ($VerifyRdpKeyboard) { Test-RdpShortcut 'initial' }

    Invoke-Button '添加连接、目录或临时连接'
    Invoke-MenuItem '临时连接'
    Wait-For { (Has-Label '主机地址，可附加端口') } 'the dialog above the terminal'
    Invoke-Button '取消'
    Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'the terminal after canceling the dialog'
    for ($round = 0; $round -lt 3; $round++) {
        Invoke-Button 'RDP · Fixture RDP'
        Wait-For { (Has-Label "127.0.0.1:$rdpPort · 已连接") -and -not (Has-Label 'Fixture SSH · 终端已打开') } 'the RDP tab'
        Invoke-Button '终端 · Fixture SSH'
        Wait-For { (Has-Label 'Fixture SSH · 终端已打开') } 'the SSH tab'
    }
    if ((Get-RdpCount) -ne 1 -or (Get-SshCount) -ne 1) { throw 'Changing tabs restarted a session.' }
    Write-Output 'PASS dialog and three tab round trips without reconnecting'
    if ($VerifyRdpDisplay) { Test-RdpDisplayUpdate }

    Invoke-TreeAction 'Refused RDP' '打开'
    Wait-For { Has-Label '输入 RDP 密码' } 'the refused RDP password dialog'
    Invoke-Button '使用 Windows 登录'
    Wait-For { Has-Label "127.0.0.1:$refusedPort · 连接失败" } 'connection failure against a closed loopback port'
    Wait-For { Has-Label 'RDP 连接已断开（' } 'the failed session diagnostics'
    Wait-For { Has-Label '无法打开连接' } 'the refused RDP connection dialog'
    Invoke-Button '确定'
    Invoke-SessionAction 'RDP · Refused RDP' '关闭会话'
    Invoke-Button 'RDP · Fixture RDP'
    Use-Docker exec $fixture pkill -TERM -x -P 1 xrdp
    Wait-For { Has-Label "127.0.0.1:$rdpPort · 已关闭" } 'the server-initiated RDP disconnect'
    Invoke-SessionAction 'RDP · Fixture RDP' '重连'
    Wait-ForFixtureRdpLogin 'the RDP reconnect' 2
    if ($ssh.HasExited -or (Get-SshCount) -ne 1) { throw 'RDP reconnection disrupted SSH.' }
    if ($VerifyRdpDrives) { Test-RdpDriveRedirection 'reconnect' }
    if ($VerifyRdpKeyboard) {
        Test-RdpShortcut 'after reconnect'
        Read-RdpKeyLog | Set-Content -LiteralPath (Join-Path $work 'rdp-key-events.log') -Encoding utf8
    }
    Invoke-Button '终端 · Fixture SSH'
    Close-SessionByDoubleClick 'RDP · Fixture RDP'
    if ($ssh.HasExited -or -not (Has-Label 'Fixture SSH · 终端已打开')) {
        throw 'Double-clicking the RDP tab closed or disrupted the SSH session.'
    }
    Write-Output 'PASS double-click closed the inactive RDP tab and kept the SSH session live'
    Wait-For { Use-Docker exec $fixture sh -c 'pgrep -x -P 1 xrdp > /dev/null || echo closed' } 'the RDP server connection to close'
    if ($VerifyRdpIdle) {
        $sshLoginsBeforeIdle = Get-SshCount
        Open-TreeConnection 'Idle fixture RDP'
        Wait-ForFixtureRdpLogin 'the idle RDP fixture login' 3
        Invoke-Button '终端 · Fixture SSH'
        Wait-For { Has-Label '空闲断开 · Idle fixture RDP' } 'the background RDP idle notice' 150
        Wait-For { Use-Docker exec $fixture sh -c 'pgrep -x -P 1 xrdp > /dev/null || echo closed' } 'the idle RDP connection to close'
        if ($ssh.HasExited -or (Get-SshCount) -ne $sshLoginsBeforeIdle -or -not (Has-Label 'Fixture SSH · 终端已打开')) {
            throw 'The background RDP idle timeout disrupted SSH.'
        }
        Invoke-Button 'RDP · Idle fixture RDP'
        Wait-For { (Has-Label "127.0.0.1:$rdpPort · 空闲断开") -and (Has-Label 'RDP 会话已空闲 1 分钟') } 'the closed RDP tab and its idle reason'
        Write-Output 'PASS background RDP idle timeout, server disconnect, tab details, and uninterrupted SSH'
    }
    Invoke-Button '最大化'
    Wait-For { [PackageTestWindows]::IsZoomed($window) } 'the maximized window before exit'
    Invoke-Button '关闭窗口'
    Wait-For { $app.HasExited -and $ssh.HasExited } 'ModernRemote and OpenSSH to exit'
    Write-Output 'PASS refused RDP, disconnect and reconnect, independent tab close and process cleanup'
    Test-WindowPlacement
    if ($VerifyTerminalCrashCleanup) { Test-TerminalCrashCleanup }
    if ($VerifyStartupConnections) { Test-StartupConnections }
} catch {
    if ($started) {
        & docker logs $fixture 2>&1 | Set-Content -LiteralPath (Join-Path $work 'servers.log') -Encoding utf8
        & docker exec $fixture cat /home/probe/shell.log 2>&1 | Set-Content -LiteralPath (Join-Path $work 'ssh-shell.log') -Encoding utf8
        if ($VerifyRdpKeyboard) { Read-RdpKeyLog | Set-Content -LiteralPath (Join-Path $work 'rdp-key-events.log') -Encoding utf8 }
    }
    if ($root -and -not $app.HasExited) {
        $root.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) |
            ForEach-Object { $_.Current.Name } | Where-Object { $_ } |
            Set-Content -LiteralPath (Join-Path $work 'workspace.log') -Encoding utf8
    }
    throw
} finally {
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
    if ($ssh -and -not $ssh.HasExited) { Stop-Process -Id $ssh.Id -ErrorAction SilentlyContinue }
    if ($secondSsh -and -not $secondSsh.HasExited) { Stop-Process -Id $secondSsh.Id -ErrorAction SilentlyContinue }
    if ($saved) { & cmdkey.exe "/delete:$credentialName" | Out-Null }
    if ($storedLogin) { & cmdkey.exe "/delete:ModernRemote/$(([guid]$storedLogin).ToString('N'))" | Out-Null }
    if ($identity) { Remove-Item -LiteralPath $identity -ErrorAction SilentlyContinue }
    if ($started) { & docker stop $fixture | Out-Null }
    if ($driveMounted) { & subst.exe "${driveLetter}:" /D | Out-Null }
    $closedPort.Dispose()
    $env:MODERNREMOTE_DATA_DIR = $oldDataDirectory
    $env:MODERNREMOTE_FIXTURE_PASSWORD = $oldPassword
    $env:AWAUI_PLATFORM = $oldPlatform
}
