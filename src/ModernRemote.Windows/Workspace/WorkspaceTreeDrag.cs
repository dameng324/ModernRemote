using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly Ref<Element> _connectionTree = new();
    private readonly Ref<Element> _treeRootDrop = new();
    private TreeDrag? _treeDrag;

    private sealed record TreeDrag(Guid Entry, long PointerId, Point Start, bool Active = false, bool HasDestination = false, Guid? Destination = null);

    private void StartTreeDrag(ConnectionEntry entry, PointerEvent pointer)
    {
        if (pointer.Button == PointerButtons.Left && !DialogOpen)
            _treeDrag = new(entry.Id, pointer.PointerId, pointer.Position);
    }

    private void TrackTreeDrag(PointerEvent pointer)
    {
        if (_treeDrag is not { } drag || drag.PointerId != pointer.PointerId || _connectionTree.Current is not { } tree)
            return;
        if ((pointer.Buttons & PointerButtons.Left) == 0)
        {
            ClearTreeDrag();
            return;
        }
        if (!drag.Active)
        {
            var dx = pointer.Position.X - drag.Start.X;
            var dy = pointer.Position.Y - drag.Start.Y;
            if (dx * dx + dy * dy < 36)
                return;
            // Capture on the tree, so releasing a drag does not click the original row.
            tree.SetPointerCapture(pointer.PointerId);
            _treeMenu = null;
            drag = drag with { Active = true };
        }
        var (valid, folder) = FindDropDestination(drag.Entry, pointer.Position);
        var updated = drag with { HasDestination = valid, Destination = folder };
        if (updated != _treeDrag)
        {
            _treeDrag = updated;
            Refresh();
        }
    }

    private void FinishTreeDrag(PointerEvent pointer)
    {
        if (_treeDrag is not { } drag || drag.PointerId != pointer.PointerId || pointer.Button != PointerButtons.Left)
            return;
        var (valid, folder) = drag.Active ? FindDropDestination(drag.Entry, pointer.Position) : default;
        _treeDrag = null; // Pointer-up releases the capture after the framework resolves the click target.
        if (valid)
            Perform(() => MoveTreeEntry(drag.Entry, folder));
        else if (drag.Active)
            Refresh();
    }

    private void CancelTreeDrag(PointerEvent pointer)
    {
        if (_treeDrag?.PointerId == pointer.PointerId)
            ClearTreeDrag();
    }

    private void ClearTreeDrag()
    {
        if (_treeDrag is not { } drag)
            return;
        _treeDrag = null;
        // Retain the tree capture until pointer-up to keep a canceled drag from activating a row.
        if (drag.Active)
            Refresh();
    }

    private string? IsTreeDropTarget(Guid? folder) => _treeDrag is { Active: true, HasDestination: true } drag
        && drag.Destination == folder ? "true" : null;

    private (bool Valid, Guid? Folder) FindDropDestination(Guid source, Point point)
    {
        if (_treeRootDrop.Current?.GetBoundingClientRect().Contains(point) == true)
            return (CanMoveTreeEntry(source, null), null);
        if (_connectionTree.Current is not { } tree || !tree.GetBoundingClientRect().Contains(point))
            return default;
        foreach (var item in tree.ElementChildren)
            if (item.GetBoundingClientRect().Contains(point))
                return Guid.TryParse(item.GetAttribute("data-folder-id"), out var folder) && CanMoveTreeEntry(source, folder)
                    ? (true, folder) : default;
        return default;
    }

    private bool CanMoveTreeEntry(Guid source, Guid? folder)
    {
        if (_data.Entries.Find(entry => entry.Id == source) is not { } entry || entry.Parent == folder)
            return false;
        return folder is null || (_data.Entries.Find(item => item.Id == folder && item.Folder) is { } destination
            && !_data.Entries.Lineage(destination).Any(ancestor => ancestor.Id == source));
    }

    private void MoveTreeEntry(Guid id, Guid? folder)
    {
        if (!CanMoveTreeEntry(id, folder))
            return;
        var entries = _data.Entries.ToList();
        var index = entries.FindIndex(entry => entry.Id == id);
        entries[index] = entries[index] with { Parent = folder };
        ExpandAncestors(entries, entries[index]);
        Commit(_data with { Entries = entries });
        _selected = id;
        _notice = $"已移动到{entries.FolderPath(folder)}。";
    }
}
