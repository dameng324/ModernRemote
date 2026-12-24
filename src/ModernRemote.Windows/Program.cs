using AwAUI;
using AwAUI.Css;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Workspace;

namespace ModernRemote;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Native.Check(Native.OleInitialize(0));
        try { return AwAppBuilder.Create().Run<ModernRemoteApplication>(args); }
        finally { Native.OleUninitialize(); }
    }
}

public sealed class ModernRemoteApplication : Application
{
    private Native.TimerProc? _timer;
    private nuint _timerId;
    private bool _polling;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is not DesktopApplicationLifetime desktop)
            return;

        var preview = Environment.GetEnvironmentVariable("AWAUI_PLATFORM") == "headless";
        var window = new Window(new WindowOptions
        {
            Title = "ModernRemote",
            Size = new Size(1180, 760),
            Decorations = WindowDecorations.ExtendClientArea,
            CornerPreference = WindowCornerPreference.Round,
        });
        var page = new WorkspacePage(window, preview);
        window.Styles.Add(StyleSheet.Parse("""
            .caption-button { background-color: transparent; }
            .workspace-dark .caption-button { color: #e3ebf3; }
            .workspace-light .caption-button { color: #182738; }
            .workspace-dark .caption-button:hover { background-color: #2b3948; }
            .workspace-light .caption-button:hover { background-color: #dce5ee; }
            .workspace-dark .caption-close:hover, .workspace-light .caption-close:hover {
                background-color: #c42b1c;
                color: white;
            }
            """));
        window.Content = page;
        window.MinWidth = 680;
        window.MinHeight = 460;
        window.StateChanged += _ => page.WindowChanged();
        if (!preview)
        {
            window.Opened += opened =>
            {
                var hwnd = opened.TryGetPlatformHandle()?.Handle ?? 0;
                _timer = (_, _, _, _) =>
                {
                    if (_polling)
                        return;
                    _polling = true;
                    try { page.Tick(); }
                    finally { _polling = false; }
                };
                _timerId = Native.SetTimer(hwnd, 0x415, 100, _timer);
            };
        }
        window.Closing += () =>
        {
            if (_timerId != 0 && window.TryGetPlatformHandle() is { } handle)
            {
                Native.KillTimer(handle.Handle, _timerId);
                _timerId = 0;
            }
            page.Shutdown();
            return true;
        };
        desktop.MainWindow = window;
    }
}
