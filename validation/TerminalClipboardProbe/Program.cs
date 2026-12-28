using AwAUI;
using AwAUI.Headless;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Storage;
using ModernRemote.Workspace;

var platform = new HeadlessPlatform();
var options = new WindowOptions { Size = new Size(780, 480) };
var window = (HeadlessWindow)platform.CreateWindow(options);
using var host = new UIHost(window, new SoftwareRenderBackend(), new DefaultTextEngine(new FontCollection()), platform.Dispatcher);
var clipboard = platform.Clipboard;
const KeyModifiers controlShift = KeyModifiers.Control | KeyModifiers.Shift;
var launch = TerminalLaunch.Parse("cmd /d /q", null);
var target = new ConnectionTarget("Clipboard fixture", ConnectionTarget.TerminalProtocol, "", 0);

using (var terminal = new TerminalSession(target, launch, preview: true))
{
    host.Mount(new TerminalViewport { Session = terminal });
    window.Show();
    Frames();
    terminal.Focus();
    terminal.Model.Write("\u001bccopy-fixture\r\n第二行");
    terminal.Model.ScrollToBottom();
    Check(terminal.Model.Buffer.ViewportY > 0, "copy fixture has scrollback");

    var bounds = host.Root.FocusManager.FocusedElement!.GetBoundingClientRect();
    var width = terminal.Model.Options.CellWidthPixels;
    var height = terminal.Model.Options.CellHeightPixels;
    var start = new Point(bounds.X + 6 + width * 0.5f, bounds.Y + 6 + height * 0.5f);
    var end = new Point(bounds.X + 6 + width * 23.5f, bounds.Y + 6 + height * 1.5f);
    foreach (var modifiers in new[] { controlShift, KeyModifiers.Control, KeyModifiers.None })
    {
        Pointer(RawPointerEventType.Down, start, PointerButtons.Left, PointerButtons.Left);
        Pointer(RawPointerEventType.Move, end, PointerButtons.None, PointerButtons.Left);
        Pointer(RawPointerEventType.Up, end, PointerButtons.Left, PointerButtons.None);
        Check(terminal.Model.Selection.IsCellSelected(0, 0), "selection highlighting uses viewport rows");
        if (modifiers == KeyModifiers.None)
            InvokeFirstMenuItem();
        else
            window.TypeKey(PhysicalKey.KeyC, modifiers);
        var copied = clipboard.GetTextAsync().GetAwaiter().GetResult();
        Check(copied == "copy-fixture\n第二行", $"exact multiline copy via {modifiers}");
        Check(!terminal.Model.Selection.HasSelection, "successful copy clears the selection");
    }
    Console.WriteLine("PASS mouse selection with scrollback and exact Unicode copy via the keyboard and menu");
    var writes = platform.HeadlessClipboard.WriteCount;
    window.TypeKey(PhysicalKey.KeyC, KeyModifiers.Control);
    Check(platform.HeadlessClipboard.WriteCount == writes, "Ctrl+C with no selection leaves the clipboard untouched");

    var reads = platform.HeadlessClipboard.ReadCount;
    const string unicode = "多行 café 𠀀";
    clipboard.SetTextAsync($"{unicode}\r\n第二行").GetAwaiter().GetResult();
    string? transmitted = null;
    terminal.Model.DataReceived += (_, args) => transmitted = args.Data;
    window.TypeKey(PhysicalKey.KeyV, KeyModifiers.Control);
    Check(transmitted == $"{unicode}\r第二行", "Ctrl+V preserves Unicode and normalizes CRLF");
    terminal.Model.Write("\x1b[?2004h");
    window.TypeKey(PhysicalKey.KeyV, controlShift);
    Check(transmitted == $"\x1b[200~{unicode}\r第二行\x1b[201~", "Ctrl+Shift+V preserves bracketed paste framing");
    window.TypeKey(PhysicalKey.Insert, KeyModifiers.Shift);
    InvokeFirstMenuItem();
    Check(platform.HeadlessClipboard.ReadCount == reads + 4, "the three keyboard paste gestures and the menu read the clipboard");
    host.Mount(new Div());
    Frames();
}

var directory = Directory.CreateTempSubdirectory("ModernRemote-clipboard-");
const string name = "clipboard-proof.txt";
var proof = Path.Combine(directory.FullName, name);
try
{
    using var terminal = new TerminalSession(target, launch with { WorkingDirectory = directory.FullName }, preview: false);
    host.Mount(new TerminalViewport { Session = terminal });
    Frames();
    Check(terminal.AcceptsInput, "local CMD starts inside ConPTY");
    terminal.Focus();
    clipboard.SetTextAsync($"echo LocalClipboard>{name}").GetAwaiter().GetResult();
    window.TypeKey(PhysicalKey.KeyV, KeyModifiers.Control);
    Thread.Sleep(150);
    Check(!File.Exists(proof), "pasting a single line does not submit it");
    window.TypeKey(PhysicalKey.Enter);
    for (var attempt = 0; attempt < 200 && !File.Exists(proof); attempt++)
    {
        terminal.Tick();
        Thread.Sleep(10);
    }
    Check(File.Exists(proof) && File.ReadAllText(proof).Trim() == "LocalClipboard", "pasted command reaches real local CMD after Enter");
    window.TypeText("exit");
    window.TypeKey(PhysicalKey.Enter);
    for (var attempt = 0; attempt < 500 && terminal.AcceptsInput; attempt++)
    {
        terminal.Tick();
        Thread.Sleep(10);
    }
    Check(terminal.Phase == SessionPhase.TerminalExited, "the test shell exited");
    host.Mount(new Div());
    Frames();
}
finally
{
    File.Delete(proof);
    directory.Delete();
}

Console.WriteLine("PASS headless terminal clipboard and real local ConPTY, without a desktop window");

void Frames()
{
    for (var frame = 0; frame < 5; frame++)
        platform.RunFrame();
}

void Pointer(RawPointerEventType type, Point point, PointerButtons changed, PointerButtons buttons)
    => window.SendPointer(new RawPointerEvent(type, PointerType.Mouse, 1, point, changed, buttons, KeyModifiers.None, TimeSpan.Zero));

void InvokeFirstMenuItem()
{
    window.TypeKey(PhysicalKey.F10, KeyModifiers.Shift);
    Frames();
    window.TypeKey(PhysicalKey.Enter);
    Frames();
}

static void Check(bool condition, string expectation)
{
    if (!condition)
        throw new InvalidOperationException(expectation);
}
