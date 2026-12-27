using AwAUI.Platform;
using ModernRemote.Sessions;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private Queue<Guid>? _startupConnections;
    private Guid? _startingConnection;
    private readonly List<string> _startupErrors = [];

    private void AdvanceStartupConnections()
    {
        _startupConnections ??= new(_data.Entries.Where(entry => !entry.Folder && entry.OpenOnStartup).Select(entry => entry.Id));
        if (_startupConnections.Count == 0 && _startingConnection is null)
            return;
        if (_closed || DialogOpen || SessionAuthenticationPending || _window.WindowState == WindowState.Minimized)
            return;

        if (_startingConnection is { } starting && _sessions.Find(tab => tab.EntryId == starting) is { } opening)
        {
            // ConPTY needs a measured viewport, and ActiveX starts once its native pane is visible.
            if (opening.Session.Phase == SessionPhase.Starting)
            {
                if (Active != opening)
                {
                    ActivateTab(opening);
                    Refresh();
                }
                return;
            }
            if (opening.Session.Phase == SessionPhase.Connecting)
                return;
        }

        _startingConnection = null;
        while (_startupConnections.TryDequeue(out var id))
        {
            if (_data.Entries.Find(entry => entry.Id == id && !entry.Folder && entry.OpenOnStartup) is not { } entry
                || _sessions.Exists(tab => tab.EntryId == id))
                continue;

            _startingConnection = id;
            Perform(() => Open(entry));
            if (_notice.Length > 0)
                _startupErrors.Add($"{entry.Name}：{_notice}");
            return;
        }

        if (_startupErrors.Count > 0)
        {
            _notice = $"启动时未能打开 · {string.Join("；", _startupErrors)}";
            _startupErrors.Clear();
            Refresh();
        }
    }
}
