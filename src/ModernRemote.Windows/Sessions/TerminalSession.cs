using System.ComponentModel;
using System.Text;
using ModernRemote.Storage;
using XTerm;
using XTerm.Options;

namespace ModernRemote.Sessions;

internal sealed class TerminalSession : RemoteSession
{
    internal const int DefaultFontSize = 14;
    private TerminalLaunch? _launch;
    private ConPtyProcess? _process;
    private bool _disposed;
    private bool? _dark;

    internal TerminalSession(ConnectionTarget target, TerminalLaunch launch, bool preview) : base(target)
    {
        Model = new(new TerminalOptions
        {
            TermName = "xterm-256color",
            Scrollback = HistoryCapacity(80),
            ClipboardReadEnabled = false,
            ClipboardWriteEnabled = false,
            ChecksumReportsEnabled = false,
            SixelEnabled = false,
            KittyGraphicsEnabled = false,
            ITerm2ImagesEnabled = false,
            KittyKeyboardEnabled = false,
        });
        Model.DataReceived += (_, data) => Send(data.Data);
        Model.BufferChanged += (_, _) => LimitHistory();
        if (preview)
        {
            Phase = SessionPhase.Terminal;
            Model.WriteLine("\x1b[32mModernRemote\x1b[0m  终端预览");
            for (var line = 1; line <= 42; line++)
                Model.WriteLine($"\x1b[36m{line:00}\x1b[0m  预览输出  ·  PowerShell / SSH");
            Model.Write("\x1b[32mPS>\x1b[0m ");
        }
        else
        {
            Phase = SessionPhase.Starting;
            _launch = launch;
        }
    }

    internal override nint Handle => 0;
    internal Terminal Model { get; }
    internal int FontSize { get; set; } = DefaultFontSize;
    internal bool AcceptsInput => Phase == SessionPhase.Terminal && !_disposed;
    internal bool HasView => FocusRequested is not null;
    internal event Action? Changed;
    internal event Action? StateChanged;
    internal event Action? FocusRequested;
    internal override void Focus() => FocusRequested?.Invoke();

    private static int HistoryCapacity(int columns) => Math.Min(10_000, 8 * 1024 * 1024 / (columns * 64 + 128));

    private void LimitHistory()
    {
        if (!Model.IsAlternateBufferActive)
            Model.Buffer.SetScrollback(HistoryCapacity(Model.Cols));
    }

    internal void SetSize(int columns, int rows)
    {
        if (_disposed)
            return;
        if (Model.Cols != columns || Model.Rows != rows)
        {
            Model.Resize(columns, rows);
            LimitHistory();
            _process?.Resize(columns, rows);
        }
        if (_launch is { } launch)
        {
            _launch = null;
            try
            {
                _process = new(launch, columns, rows);
                Phase = SessionPhase.Terminal;
            }
            catch (Exception error) when (error is IOException or Win32Exception or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                Phase = SessionPhase.Failed;
                Message = error.Message;
                Model.WriteLine(error.Message);
            }
            StateChanged?.Invoke();
        }
        Changed?.Invoke();
    }

    internal bool IsDark => _dark != false;

    internal void SetTheme(bool dark)
    {
        if (_dark == dark)
            return;
        _dark = dark;
        Model.Colors.ApplyTheme(dark ? new()
        {
            Background = "#1E1E1E", Foreground = "#CCCCCC", Cursor = "#808080", Selection = "#FFFFFF",
            Black = "#000000", Red = "#CD3131", Green = "#0DBC79", Yellow = "#E5E510",
            Blue = "#2472C8", Magenta = "#BC3FBC", Cyan = "#11A8CD", White = "#E5E5E5",
            BrightBlack = "#666666", BrightRed = "#F14C4C", BrightGreen = "#23D18B", BrightYellow = "#F5F543",
            BrightBlue = "#3B8EEA", BrightMagenta = "#D670D6", BrightCyan = "#29B8DB", BrightWhite = "#E5E5E5",
        } : new()
        {
            Background = "#FAFAFA", Foreground = "#383A42", Cursor = "#4F525D", Selection = "#383A42",
            Black = "#383A42", Red = "#E45649", Green = "#50A14F", Yellow = "#C18301",
            Blue = "#0184BC", Magenta = "#A626A4", Cyan = "#0997B3", White = "#FAFAFA",
            BrightBlack = "#4F525D", BrightRed = "#DF6C75", BrightGreen = "#98C379", BrightYellow = "#E4C07A",
            BrightBlue = "#61AFEF", BrightMagenta = "#C577DD", BrightCyan = "#56B5C1", BrightWhite = "#FFFFFF",
        });
        Changed?.Invoke();
    }

    internal bool Send(string text)
    {
        if (!AcceptsInput || text.Length == 0)
            return false;
        if (_process is { } process)
            return process.Write(Encoding.UTF8.GetBytes(text));
        Model.Print(text);
        Changed?.Invoke();
        return true;
    }

    internal override void Tick()
    {
        if (_process is not { } process)
            return;
        var changed = false;
        for (var chunk = 0; chunk < 32 && process.Output.TryRead(out var bytes); chunk++)
        {
            Model.Write(bytes);
            changed = true;
        }

        if (process.Completion.IsCompleted && process.Output.Completion.IsCompleted)
        {
            var code = process.Completion.IsCompletedSuccessfully ? process.Completion.Result : -1;
            Phase = SessionPhase.TerminalExited;
            Message = code == 0 ? "终端已退出。" : $"终端已退出（{code}）。";
            Model.Write($"\r\n{Message}\r\n");
            process.Dispose();
            _process = null;
            changed = true;
        }
        if (changed)
            Changed?.Invoke();
    }

    public override void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _process?.Dispose();
        _process = null;
        Model.Dispose();
    }
}
