using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using ModernRemote.Storage;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly Ref<Element> _connectionTree = new();
    private readonly Ref<Element> _treeRootDrop = new();
    private readonly HashSet<Guid> _treeSelection = [];
    private Guid? _treeSelectionAnchor;
    private TreeDrag? _treeDrag;

    private enum TreeDropPosition { Before, Inside, After }
    private sealed record TreeDrop(Guid? Target, Guid? Parent, TreeDropPosition Position, Guid? Marker);
    private sealed record TreeDrag(Guid Source, long PointerId, Point Start, Guid[] Entries, TreeDrop? Drop = null)
    {
        internal bool Active => Entries.Length != 0;
    }

    private void SelectTreeItem(Guid? id)
    {
        _treeSelection.Clear();
        if (id is { } selected)
            _treeSelection.Add(selected);
        _treeSelectionAnchor = _selected = id;
    }

    private void ExtendTreeSelection(Guid id, KeyModifiers modifiers)
    {
        _notice = "";
        var control = modifiers.HasFlag(KeyModifiers.Control);
        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            var rows = GetVisibleRows().Select(row => row.Entry.Id).ToList();
            var from = _treeSelectionAnchor is { } anchor ? rows.IndexOf(anchor) : -1;
            var to = rows.IndexOf(id);
            if (from < 0 || to < 0)
            {
                SelectTreeItem(id);
                return;
            }

            if (!control)
                _treeSelection.Clear();
            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                _treeSelection.Add(rows[i]);
            _selected = id;
        }
        else
        {
            _treeSelectionAnchor = id;
            if (_treeSelection.Add(id))
                _selected = id;
            else
            {
                _treeSelection.Remove(id);
                _selected = _treeSelection.Count > 0 ? _treeSelection.First() : null;
            }
        }
    }

    private Guid[] GetTreeDragEntries()
    {
        var children = _data.Entries.ToLookup(entry => entry.Parent);
        var roots = new List<Guid>();
        void Visit(Guid? parent)
        {
            foreach (var entry in children[parent])
            {
                if (_treeSelection.Contains(entry.Id))
                    roots.Add(entry.Id);
                else if (entry.Folder)
                    Visit(entry.Id);
            }
        }

        Visit(null);
        return [.. roots];
    }

    private void StartTreeDrag(ConnectionEntry entry, PointerEvent pointer)
    {
        if (pointer.Button == PointerButtons.Left && !DialogOpen)
            _treeDrag = new(entry.Id, pointer.PointerId, pointer.Position, []);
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
            _notice = "";
            if (!_treeSelection.Contains(drag.Source))
                SelectTreeItem(drag.Source);
            drag = drag with { Entries = GetTreeDragEntries() };
        }
        var updated = drag with { Drop = FindTreeDrop(drag, pointer.Position) };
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
        var drop = drag.Active ? FindTreeDrop(drag, pointer.Position) : null;
        _treeDrag = null; // Pointer-up releases the capture after the framework resolves the click target.
        if (drop is not null)
            Perform(() => MoveTreeEntries(drag.Entries, drop));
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

    private string? TreeDropIndicator(Guid? id) => _treeDrag?.Drop is { } drop && drop.Marker == id
        ? drop.Position.ToString().ToLowerInvariant() : null;

    private TreeDrop? FindTreeDrop(TreeDrag drag, Point point)
    {
        if (_treeRootDrop.Current?.GetBoundingClientRect().Contains(point) == true)
            return new(null, null, TreeDropPosition.Inside, null);
        if (_connectionTree.Current is not { } tree || !tree.GetBoundingClientRect().Contains(point))
            return null;

        foreach (var row in tree.ElementChildren)
        {
            var bounds = row.GetBoundingClientRect();
            if (!bounds.Contains(point) || !Guid.TryParse(row.GetAttribute("data-entry-id"), out var id)
                || _data.Entries.Find(item => item.Id == id) is not { } entry)
                continue;
            if (drag.Entries.Contains(id))
                return null;

            var portion = (point.Y - bounds.Y) / bounds.Height;
            var position = entry.Folder && portion >= 0.25f && portion <= 0.75f
                ? TreeDropPosition.Inside : portion < 0.5f ? TreeDropPosition.Before : TreeDropPosition.After;
            var parent = position == TreeDropPosition.Inside ? id : entry.Parent;
            if (parent is { } folder && _data.Entries.FindFolder(folder) is { } destination
                && _data.Entries.Lineage(destination).Any(ancestor => drag.Entries.Contains(ancestor.Id)))
                return null;

            var marker = position == TreeDropPosition.After && entry.Folder ? LastVisibleDescendant(row, id) : id;
            return new(id, parent, position, marker);
        }
        return null;
    }

    private static Guid LastVisibleDescendant(Element row, Guid id)
    {
        if (int.TryParse(row.GetAttribute("data-entry-depth"), out var depth))
            for (var next = row.NextElementSibling; next is not null
                && int.TryParse(next.GetAttribute("data-entry-depth"), out var nextDepth) && nextDepth > depth;
                next = next.NextElementSibling)
                if (Guid.TryParse(next.GetAttribute("data-entry-id"), out var descendant))
                    id = descendant;
        return id;
    }

    private void MoveTreeEntries(Guid[] sources, TreeDrop drop)
    {
        var ids = sources.ToHashSet();
        var original = _data.Entries;
        var byId = original.ToDictionary(entry => entry.Id);
        var moved = sources.Select(id => byId[id] with { Parent = drop.Parent }).ToList();
        var entries = original.Where(entry => !ids.Contains(entry.Id)).ToList();
        var insertion = drop.Position == TreeDropPosition.Inside
            ? entries.FindLastIndex(entry => entry.Parent == drop.Parent)
            : entries.FindIndex(entry => entry.Id == drop.Target);
        if (insertion < 0)
            insertion = entries.Count;
        else if (drop.Position != TreeDropPosition.Before)
            insertion++;

        entries.InsertRange(insertion, moved);
        if (sources.All(id => byId[id].Parent == drop.Parent) &&
            original.Where(entry => entry.Parent == drop.Parent).SequenceEqual(entries.Where(entry => entry.Parent == drop.Parent)))
            return;

        ExpandAncestors(entries, moved[0]);
        Commit(_data with { Entries = entries });
        var destination = entries.FolderPath(drop.Parent);
        _notice = moved.Count == 1 ? $"已移动到「{destination}」。" : $"已将 {moved.Count} 项移动到「{destination}」。";
    }
}
