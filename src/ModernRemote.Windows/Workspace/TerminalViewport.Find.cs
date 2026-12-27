using AwAUI.Platform;
using AwAUI.UI;
using XTerm.Buffer;
using XTerm.Search;

namespace ModernRemote.Workspace;

internal sealed partial class TerminalViewport
{
    private readonly Ref<Element> _findInput = new();
    private BufferSearch? _find;
    private TerminalBuffer? _findBuffer;
    private SearchHit? _findMatch;
    private long _findTrim;
    private string _findQuery = "";
    private string _findStatus = "";

    private bool OnFindShortcut(KeyEvent key)
    {
        if (key.PhysicalKey == PhysicalKey.KeyF
            && key.Modifiers is KeyModifiers.Control or (KeyModifiers.Control | KeyModifiers.Shift))
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                OpenFind();
            return true;
        }
        if (_find is not null && key.PhysicalKey == PhysicalKey.Escape && key.Modifiers == KeyModifiers.None)
        {
            key.PreventDefault();
            CloseFind();
            return true;
        }
        return false;
    }

    private void OnFindKey(KeyEvent key)
    {
        if (key.DefaultPrevented || key.IsComposing || OnFindShortcut(key))
            return;
        if (key.Target == _findInput.Current && key.Key == "Enter" && key.Modifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            key.PreventDefault();
            MoveFind(previous: key.Modifiers == KeyModifiers.Shift);
        }
    }

    private void OpenFind()
    {
        _find ??= new(Session.Model);
        Invalidate();
        Root?.RequestAfterLayout(() => _findInput.Current?.Focus(new FocusOptions { SelectText = true }));
    }

    private void CloseFind()
    {
        _find?.Dispose();
        _find = null;
        _findBuffer = null;
        _findMatch = null;
        _findQuery = _findStatus = "";
        Invalidate();
        Focus();
        Redraw();
    }

    private void ChangeFindQuery(string query)
    {
        _findQuery = query;
        MoveFind(previous: true, reset: true);
    }

    private void MoveFind(bool previous, bool reset = false)
    {
        if (_find is not { } search)
            return;

        var model = Session.Model;
        var buffer = model.Buffer;
        var trim = buffer.TrimmedLines;
        var anchor = !reset && _findBuffer == buffer ? _findMatch : null;
        var anchorRow = anchor?.BufferRow - (trim - _findTrim);
        _findBuffer = buffer;
        _findTrim = trim;
        _findMatch = null;
        _findStatus = "";
        // Refresh on each jump so newly arrived output participates. The previous result
        // is tracked by its grid position and rebased when scrollback drops older rows.
        if (_findQuery.Length > 256)
        {
            search.Clear();
            _findStatus = "最多 256 字";
        }
        else if (search.Find(_findQuery) > 0)
        {
            (SearchHit Hit, int Number)? first = null, last = null, nearest = null;
            var count = 0;
            for (var row = 0; row < buffer.Lines.Length; row++)
            {
                foreach (var hit in search.HitsOnRow(row))
                {
                    if (last?.Hit.MatchId == hit.MatchId)
                        continue; // A match wrapped across rows is one navigation stop.
                    var result = (hit, ++count);
                    first ??= result;
                    last = result;
                    if (anchor is not { } position)
                        continue;
                    if (previous && (row < anchorRow || row == anchorRow && hit.Column < position.Column))
                        nearest = result;
                    else if (!previous && (row > anchorRow || row == anchorRow && hit.Column > position.Column))
                        nearest ??= result;
                }
            }
            if ((nearest ?? (previous ? last : first)) is { } match)
            {
                _findMatch = match.Hit;
                _findStatus = $"{match.Number} / {count}{(search.Truncated ? "+" : "")}";
                model.ScrollLines(Math.Max(0, match.Hit.BufferRow - model.Rows / 2) - buffer.ViewportY);
            }
        }
        else if (_findQuery.Length > 0)
            _findStatus = "未找到匹配项";

        Invalidate();
        Redraw();
    }

    private static int FindMark(ReadOnlySpan<SearchHit> hits, int column, int currentMatchId)
    {
        var lo = 0;
        var hi = hits.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            var hit = hits[mid];
            if (column < hit.Column)
                hi = mid;
            else if (column >= hit.EndColumn)
                lo = mid + 1;
            else
                return hit.MatchId == currentMatchId ? 2 : 1;
        }
        return 0;
    }
}
