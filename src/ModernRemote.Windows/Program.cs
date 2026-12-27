using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Sessions;
using ModernRemote.Storage;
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
    private bool _closeAfterAuthentication;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is not DesktopApplicationLifetime desktop)
            return;

        var preview = Environment.GetEnvironmentVariable("AWAUI_PLATFORM") == "headless";
        using var iconResource = typeof(ModernRemoteApplication).Assembly.GetManifestResourceStream("ModernRemote.ico")!;
        using var iconBytes = new MemoryStream();
        iconResource.CopyTo(iconBytes);
        var icon = AwAUI.Imaging.ImageDecoder.Decode(iconBytes.ToArray());
        var window = new Window(new WindowOptions
        {
            Title = "ModernRemote",
            Icon = icon,
            Size = new Size(1180, 760),
            Decorations = WindowDecorations.ExtendClientArea,
            CornerPreference = WindowCornerPreference.Round,
        });
        var page = new WorkspacePage(window, preview);
        var placement = preview ? null : new MainWindowPlacement(WorkspacePage.DataDirectory);
        window.Content = page;
        window.MinWidth = 680;
        window.MinHeight = 460;
        window.StateChanged += changed => { placement?.Observe(changed.WindowState); page.WindowChanged(); };
        if (!preview)
        {
            window.Opened += opened =>
            {
                placement?.Restore(opened);
                _ = page.StartAutomaticUpdateCheckAsync();
                var hwnd = opened.TryGetPlatformHandle()?.Handle ?? 0;
                _timer = (_, _, _, _) =>
                {
                    if (_polling)
                        return;
                    _polling = true;
                    try
                    {
                        if (_closeAfterAuthentication && !page.SessionAuthenticationPending)
                            window.Close();
                        else
                            page.Tick();
                    }
                    finally { _polling = false; }
                };
                _timerId = Native.SetTimer(hwnd, 0x415, 33, _timer);
            };
        }
        window.Closing += () =>
        {
            // Destroying the owner does not cancel the system credential dialog's nested message loop.
            if (page.SessionAuthenticationPending)
            {
                _closeAfterAuthentication = true;
                page.ShowDeferredClose();
                return false;
            }
            if (_timerId != 0 && window.TryGetPlatformHandle() is { } handle)
            {
                Native.KillTimer(handle.Handle, _timerId);
                _timerId = 0;
            }
            placement?.Save(window, page.StateBeforeFullscreen);
            page.Shutdown();
            icon.Dispose();
            return true;
        };
        desktop.MainWindow = window;
    }
}
