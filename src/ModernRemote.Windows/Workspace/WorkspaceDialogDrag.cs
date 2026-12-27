using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace ModernRemote.Workspace;

public sealed partial class WorkspacePage
{
    private readonly Ref<Element> _dialogPanel = new();
    private Point _dialogOffset;
    private (long Pointer, Point Start, Point Offset)? _dialogDrag;

    private string? DialogPosition => _dialogOffset == default ? null
        : FormattableString.Invariant($"left: {_dialogOffset.X}px; top: {_dialogOffset.Y}px");

    private void StartDialogDrag(PointerEvent pointer)
    {
        if (pointer.Button != PointerButtons.Left || _dialogPanel.Current is not { } panel)
            return;
        for (var target = pointer.Target; target is not null && target != panel; target = target.Parent)
        {
            if (target is ButtonElement)
                return;
            if (target.Id != "workspace-dialog-title" && !target.HasClass("dialog-grip"))
                continue;
            _dialogDrag = (pointer.PointerId, pointer.Position, _dialogOffset);
            panel.SetPointerCapture(pointer.PointerId);
            pointer.PreventDefault();
            return;
        }
    }

    private void TrackDialogDrag(PointerEvent pointer)
    {
        if (_dialogDrag is not { } drag || drag.Pointer != pointer.PointerId)
            return;
        SetDialogOffset(new(drag.Offset.X + pointer.Position.X - drag.Start.X, drag.Offset.Y + pointer.Position.Y - drag.Start.Y));
    }

    private void EndDialogDrag(PointerEvent pointer)
    {
        if (_dialogDrag?.Pointer == pointer.PointerId)
            _dialogDrag = null;
    }

    private void SetDialogOffset(Point offset)
    {
        if (_dialogPanel.Current is not { Parent: { } backdrop } panel)
            return;
        var area = backdrop.GetBoundingClientRect();
        var bounds = panel.GetBoundingClientRect();
        const float margin = 12;
        var left = area.X - bounds.X + _dialogOffset.X;
        var top = area.Y - bounds.Y + _dialogOffset.Y;
        var freeWidth = Math.Max(0, area.Width - bounds.Width);
        var freeHeight = Math.Max(0, area.Height - bounds.Height);
        var marginX = Math.Min(margin, freeWidth / 2);
        var marginY = Math.Min(margin, freeHeight / 2);
        var corrected = new Point(
            Math.Clamp(offset.X, left + marginX, left + freeWidth - marginX),
            Math.Clamp(offset.Y, top + marginY, top + freeHeight - marginY));
        if (_dialogOffset == corrected)
            return;
        _dialogOffset = corrected;
        Refresh();
    }

    private void ResetDialogPosition()
    {
        _dialogDrag = null;
        _dialogOffset = default;
    }
}
