using Win32Exception = System.ComponentModel.Win32Exception;
using System.Text;
using AwAUI;
using AwAUI.Controls;
using AwAUI.Graphics.Text;
using AwAUI.Platform;
using AwAUI.Text;
using AwAUI.UI;
using ModernRemote.Sessions;
using XTerm.Buffer;
using XTerm.Common;
using XTerm.Input;
using XTerm.Search;
using XTerm.Selection;
using Modifiers = AwAUI.Platform.KeyModifiers;
using TerminalModifiers = XTerm.Input.KeyModifiers;

namespace ModernRemote.Workspace;

internal sealed partial class TerminalViewport : Component, ITextInputClient
{
    private const float Padding = 6;
    private const int MinimumFontSize = 8, MaximumFontSize = 32;
    private const float PrecisionZoomStep = 48;
    private static readonly string[] Fonts = ["Cascadia Mono", "Consolas", "Microsoft YaHei UI", "Segoe UI Emoji"];
    private readonly Ref<Element> _surface = new();
    private TextInputRange _compositionSelection;
    private string _composition = "";
    private float _cellWidth = 8.4f, _cellHeight = 19;
    private Rect _viewportBox;
    private float _viewportScale = 1, _zoomDelta;
    private int _paintVersion;
    private long? _pointer;
    private MouseButton _remoteButton;
    private bool _dragged, _remoteMouse;
    private bool _contextMenuOpen;
    private (int X, int Y) _anchor;

    public TerminalSession Session { get; set; } = null!;

    protected override Node Build()
    {
        var surface = new DrawingSurface
        {
            Class = "terminal-viewport absolute inset-0 h-full w-full",
            Role = Role.Region,
            AriaLabel = "终端画面",
            TabIndex = 0,
            Ref = _surface,
            TextInputClient = this,
            OnContentBoxChanged = OnSize,
            Draw = Paint,
            PaintVersion = _paintVersion,
            OnKeyDown = OnKey,
            OnPointerDown = StartPointer,
            OnPointerMove = MovePointer,
            OnPointerUp = FinishPointer,
            OnPointerCancel = FinishPointer,
            OnWheel = OnWheel,
            OnFocus = _ => FocusChanged(true),
            OnBlur = _ => FocusChanged(false),
        };
        var panel = new Div { Class = "absolute inset-0 flex min-h-0 flex-col" };
        if (_find is not null)
            panel.Children.Add(new TerminalFindBar
            {
                Query = _findQuery,
                Status = _findStatus,
                SearchInput = _findInput,
                Change = ChangeFindQuery,
                Move = previous => MoveFind(previous),
                Close = CloseFind,
                HandleKey = OnFindKey,
            });
        var menuClass = Session.IsDark ? "terminal-menu-item terminal-menu-dark" : "terminal-menu-item";
        panel.Children.Add(new ContextMenu
        {
            IsOpen = _contextMenuOpen,
            IsOpenChanged = opened => { _contextMenuOpen = opened; Invalidate(); },
            AriaLabel = "终端操作",
            Children = [new Div { Class = "relative min-h-0 flex-1", Children = [surface] }],
            Items =
            [
                new MenuItem { Class = menuClass + " terminal-copy", Header = "复制所选文字", InputGesture = "Ctrl+C",
                    IsEnabled = Session.Model.Selection.HasSelection, OnClick = pointer => { _ = CopySelectionAsync(); Root?.RequestAfterLayout(Focus); } },
                new MenuItem { Class = menuClass + " terminal-paste", Header = "粘贴", InputGesture = "Ctrl+V",
                    IsEnabled = Session.AcceptsInput, OnClick = pointer => Root?.RequestAfterLayout(() => { Focus(); _ = PasteClipboardAsync(); }) },
                new MenuItem { Class = menuClass + " terminal-find", Header = "查找", InputGesture = "Ctrl+F", OnClick = _ => OpenFind() },
            ],
        });
        return panel;
    }

    protected override void OnMount()
    {
        Session.Changed += Redraw;
        Session.FocusRequested += Focus;
    }

    protected override void OnUnmount()
    {
        Session.Changed -= Redraw;
        Session.FocusRequested -= Focus;
        _find?.Dispose();
    }

    private void Redraw()
    {
        if (_surface.Current is DrawingSurfaceElement surface)
        {
            surface.InvalidatePaint();
            surface.NotifyTextInputStateChanged();
        }
        _paintVersion++;
    }

    private void Focus() => _surface.Current?.Focus();

    private void FocusChanged(bool focused)
    {
        if (!focused)
            _composition = "";
        Session.Send(Session.Model.GenerateFocusEvent(focused));
        Redraw();
    }

    private void OnSize(Rect box, float scale)
    {
        if (box.Width <= Padding * 2 || box.Height <= Padding * 2)
            return;
        _viewportBox = box;
        _viewportScale = scale;
        if (_surface.Current is DrawingSurfaceElement { TextEngine: { } engine })
        {
            var builder = engine.CreateParagraphBuilder(new ParagraphStyle { TextStyle = new TextStyle { FontFamilies = Fonts, FontSize = Session.FontSize } });
            builder.AddText("0000000000");
            var measurement = builder.Build();
            measurement.Layout(float.PositiveInfinity);
            _cellWidth = Math.Max(1, measurement.Width / 10);
            var minimumHeight = MathF.Ceiling(18f * Session.FontSize / TerminalSession.DefaultFontSize);
            _cellHeight = Math.Max(minimumHeight, MathF.Ceiling(measurement.Height) + 2);
        }
        Session.Model.Options.CellWidthPixels = Math.Max(1, (int)MathF.Round(_cellWidth * scale));
        Session.Model.Options.CellHeightPixels = Math.Max(1, (int)MathF.Round(_cellHeight * scale));
        var columns = Math.Clamp((int)((box.Width - Padding * 2) / _cellWidth), 2, 400);
        var rows = Math.Clamp((int)((box.Height - Padding * 2) / _cellHeight), 2, 180);
        var resized = columns != Session.Model.Cols || rows != Session.Model.Rows;
        Session.SetSize(columns, rows);
        if (resized && _findQuery.Length > 0)
            Root?.RequestAfterLayout(() => MoveFind(previous: true, reset: true));
    }

    private void Paint(DrawingSurfacePaintContext context)
    {
        var terminal = Session.Model;
        var buffer = terminal.Buffer;
        var baseBackground = terminal.ReverseVideo ? terminal.Colors.Foreground : terminal.Colors.Background;
        var baseForeground = terminal.ReverseVideo ? terminal.Colors.Background : terminal.Colors.Foreground;
        var origin = new Point(context.ContentBox.X + Padding, context.ContentBox.Y + Padding);
        context.DrawingContext.FillRect(context.ContentBox, ToColor(baseBackground));
        var run = new StringBuilder(terminal.Cols);
        for (var row = 0; row < terminal.Rows; row++)
        {
            var absoluteRow = buffer.ViewportY + row;
            if (buffer.GetLine(absoluteRow) is not { } line)
                continue;
            var hits = _findBuffer == buffer && _find is { } find
                ? find.HitsOnRow(absoluteRow) : ReadOnlySpan<SearchHit>.Empty;
            var columns = Math.Min(line.Length, terminal.Cols);
            for (var col = 0; col < columns;)
            {
                var cell = line[col];
                var width = Math.Max(1, cell.Width);
                var attr = cell.Attributes;
                var selected = terminal.Selection.IsCellSelected(col, row);
                var findMark = FindMark(hits, col, _findMatch?.MatchId ?? -1);
                var cursor = terminal.CursorVisible && terminal.Cols > buffer.X && col == buffer.X && absoluteRow == buffer.BaseY + buffer.Y
                    && _surface.Current?.IsFocused == true;
                run.Clear();
                run.Append(cell.Width == 0 || cell.IsEmpty() ? " " : cell.Content);
                if (cell.Width == 1 && cell.CodePoint < 128 && !cursor)
                {
                    while (col + width < columns)
                    {
                        var next = line[col + width];
                        if (next.Width != 1 || next.CodePoint >= 128 || !next.Attributes.Equals(attr)
                            || terminal.Selection.IsCellSelected(col + width, row) != selected
                            || FindMark(hits, col + width, _findMatch?.MatchId ?? -1) != findMark
                            || (col + width == buffer.X && absoluteRow == buffer.BaseY + buffer.Y))
                            break;
                        run.Append(next.IsEmpty() ? " " : next.Content);
                        width++;
                    }
                }
                var x = origin.X + col * _cellWidth;
                var y = origin.Y + row * _cellHeight;
                var fg = ResolveColor(attr.GetFgColorKind(), attr.GetFgColor(), baseForeground);
                var bg = ResolveColor(attr.GetBgColorKind(), attr.GetBgColor(), baseBackground);
                if (attr.IsInverse())
                    (fg, bg) = (bg, fg);
                if (selected)
                    (fg, bg) = Session.IsDark ? (0x1e1e1e, 0xffffff) : (0xfafafa, 0x383a42);
                else if (findMark != 0)
                    (fg, bg) = findMark == 2 ? (0x241802, 0xffd36a)
                        : Session.IsDark ? (0xffedc2, 0x654817) : (0x3d2e18, 0xfff0be);
                if (cursor && terminal.Options.CursorStyle == CursorStyle.Block)
                    (fg, bg) = (baseBackground, terminal.Colors.Cursor);
                if (bg != baseBackground)
                    context.DrawingContext.FillRect(new Rect(x, y, width * _cellWidth, _cellHeight), ToColor(bg));

                var text = run.ToString();
                if (!attr.IsInvisible() && !string.IsNullOrWhiteSpace(text))
                    DrawText(context, text, x, y, ToColor(fg), attr);

                if (cursor && terminal.Options.CursorStyle != CursorStyle.Block)
                {
                    var bar = terminal.Options.CursorStyle == CursorStyle.Bar;
                    context.DrawingContext.FillRect(bar ? new(x, y, 2, _cellHeight) : new(x, y + _cellHeight - 2, _cellWidth, 2),
                        ToColor(terminal.Colors.Cursor));
                }
                col += width;
            }
        }
        var caretRow = buffer.BaseY + buffer.Y - buffer.ViewportY;
        if (_composition.Length > 0 && caretRow >= 0 && caretRow < terminal.Rows)
            DrawText(context, _composition, origin.X + buffer.X * _cellWidth, origin.Y + caretRow * _cellHeight,
                ToColor(terminal.Colors.Cursor), AttributeData.Default, composition: true);
    }

    private int ResolveColor(ColorMode mode, int value, int fallback) => mode switch
    {
        ColorMode.RGB => value,
        ColorMode.Palette16 or ColorMode.Palette256 when value is >= 0 and < 256 => Session.Model.Colors[value],
        _ => fallback,
    };

    private static Color ToColor(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private void DrawText(DrawingSurfacePaintContext context, string text, float x, float y, Color color, AttributeData attributes, bool composition = false)
    {
        var decorations = (composition || attributes.IsUnderline() ? TextDecorationLine.Underline : TextDecorationLine.None)
            | (attributes.IsStrikethrough() ? TextDecorationLine.LineThrough : TextDecorationLine.None);
        var style = new TextStyle
        {
            FontFamilies = Fonts, FontSize = Session.FontSize,
            Color = attributes.IsDim() ? color.WithAlpha(0.65f) : color,
            FontWeight = attributes.IsBold() ? FontWeight.Bold : FontWeight.Normal,
            FontStyle = attributes.IsItalic() ? FontStyle.Italic : FontStyle.Normal,
            Decoration = decorations,
        };
        var builder = context.TextEngine.CreateParagraphBuilder(new ParagraphStyle { TextStyle = style, MaxLines = 1, WhiteSpace = WhiteSpace.Pre });
        builder.AddText(text);
        var layout = builder.Build();
        layout.Layout(float.PositiveInfinity);
        layout.Paint(context.DrawingContext, new Point(x, y));
    }

    private static TerminalModifiers ToTerminalModifiers(Modifiers mods)
    {
        var result = TerminalModifiers.None;
        if ((mods & Modifiers.Shift) != 0) result |= TerminalModifiers.Shift;
        if ((mods & Modifiers.Alt) != 0) result |= TerminalModifiers.Alt;
        if ((mods & Modifiers.Control) != 0) result |= TerminalModifiers.Control;
        return result;
    }

    private void OnKey(KeyEvent key)
    {
        if (key.DefaultPrevented || key.IsComposing || _composition.Length > 0)
            return;
        if (OnFindShortcut(key))
            return;
        if (key.Key == "ContextMenu" || (key.PhysicalKey == PhysicalKey.F10 && key.Modifiers == Modifiers.Shift))
            return; // Let the local context menu handle its keyboard gestures.
        var controlShift = key.Modifiers == (Modifiers.Control | Modifiers.Shift);
        var copy = key.PhysicalKey == PhysicalKey.KeyC && (controlShift
            || key.Modifiers == Modifiers.Control && Session.Model.Selection.HasSelection);
        var paste = key.PhysicalKey == PhysicalKey.KeyV && (key.Modifiers == Modifiers.Control || controlShift)
            || key.PhysicalKey == PhysicalKey.Insert && key.Modifiers == Modifiers.Shift;
        if (copy || paste)
        {
            key.PreventDefault();
            if (!key.IsRepeat)
                _ = copy ? CopySelectionAsync() : PasteClipboardAsync();
            return;
        }
        if (!Session.AcceptsInput || key.Modifiers.HasFlag(Modifiers.Meta)
            || (key.Modifiers == Modifiers.Control && key.Key is "PageUp" or "PageDown"))
            return;
        if (key.Modifiers == Modifiers.Shift && key.Key is "PageUp" or "PageDown")
        {
            Session.Model.ScrollLines(key.Key == "PageUp" ? -Session.Model.Rows : Session.Model.Rows);
            key.PreventDefault();
            Redraw();
            return;
        }
        var name = key.Key switch
        {
            "ArrowUp" => "UpArrow", "ArrowDown" => "DownArrow", "ArrowLeft" => "LeftArrow", "ArrowRight" => "RightArrow",
            " " when !key.Modifiers.HasFlag(Modifiers.Control) => "", " " => "Space", _ => key.Key,
        };
        var modifiers = ToTerminalModifiers(key.Modifiers);
        string input;
        if (Enum.TryParse<Key>(name, out var special) && name.Length > 1 && char.IsLetter(name[0]))
            input = Session.Model.GenerateKeyInput(special, modifiers);
        else if (name.Length == 1 && (modifiers & (TerminalModifiers.Control | TerminalModifiers.Alt)) != 0)
            input = Session.Model.GenerateCharInput(name[0], modifiers);
        else
            return; // Ordinary characters are delivered by the text input client.

        key.PreventDefault();
        if (input.Length > 0)
        {
            Session.Model.Selection.ClearSelection();
            Session.Model.ScrollToBottom();
            Session.Send(input);
            Redraw();
        }
    }

    private async Task CopySelectionAsync()
    {
        if (Root?.Input.Clipboard is not { } clipboard)
            return;
        var selected = Session.Model.Selection.GetSelectionText();
        if (selected.Length == 0)
            return;
        try
        {
            // XTerm returns the padding cells at the end of each row in a multiline selection.
            var text = selected.Contains('\n') ? string.Join('\n', selected.Split('\n').Select(line => line.TrimEnd(' '))) : selected;
            if (await clipboard.SetTextAsync(text).ConfigureAwait(false))
            {
                OnClipboardResult(() =>
                {
                    if (_surface.Current is not null && Session.Model.Selection.GetSelectionText() == selected)
                    {
                        Session.Model.Selection.ClearSelection();
                        Redraw();
                    }
                });
            }
        }
        catch (Exception error) when (IsClipboardError(error)) { }
    }

    private async Task PasteClipboardAsync()
    {
        if (_surface.Current is not { IsFocused: true } surface || !Session.AcceptsInput
            || Root?.Input.Clipboard is not { } clipboard)
            return;
        try
        {
            if (await clipboard.GetTextAsync().ConfigureAwait(false) is not { Length: > 0 and <= 262_144 } text)
                return;
            OnClipboardResult(() =>
            {
                if (_surface.Current != surface || !surface.IsFocused || !Session.AcceptsInput)
                    return;
                Session.Model.Selection.ClearSelection();
                Session.Model.ScrollToBottom();
                Session.Model.Paste(text);
                Redraw();
            });
        }
        catch (Exception error) when (IsClipboardError(error)) { }
    }

    private void OnClipboardResult(Action apply)
    {
        if (__NeedsStateMarshal(out var dispatcher) && dispatcher is not null)
            dispatcher.Post(apply);
        else
            apply();
    }

    private static bool IsClipboardError(Exception error)
        => error is IOException or InvalidOperationException or Win32Exception or System.Runtime.InteropServices.ExternalException;

    private (int X, int Y) CellAt(Point point)
    {
        var bounds = _surface.Current?.GetBoundingClientRect() ?? default;
        return (Math.Clamp((int)((point.X - bounds.X - Padding) / _cellWidth), 0, Session.Model.Cols - 1),
            Math.Clamp((int)((point.Y - bounds.Y - Padding) / _cellHeight), 0, Session.Model.Rows - 1));
    }

    private void StartPointer(PointerEvent pointer)
    {
        var mouse = pointer.Button switch
        {
            PointerButtons.Left => MouseButton.Left, PointerButtons.Middle => MouseButton.Middle,
            PointerButtons.Right => MouseButton.Right, _ => MouseButton.None,
        };
        if (mouse == MouseButton.None || _pointer is not null)
            return;
        Focus();
        var (x, y) = CellAt(pointer.Position);
        _remoteMouse = !pointer.Modifiers.HasFlag(Modifiers.Shift) && Session.Model.MouseTrackingMode != MouseTrackingMode.None && Session.AcceptsInput;
        if (!_remoteMouse && mouse != MouseButton.Left)
            return;
        _pointer = pointer.PointerId;
        _surface.Current?.SetPointerCapture(pointer.PointerId);
        _remoteButton = mouse;
        _dragged = false;
        _anchor = (x, y + Session.Model.Buffer.ViewportY);
        if (_remoteMouse)
            Session.Send(Session.Model.GenerateMouseEvent(mouse, x, y, MouseEventType.Down, ToTerminalModifiers(pointer.Modifiers)));
        else
            Session.Model.Selection.ClearSelection();
        pointer.PreventDefault();
        Redraw();
    }

    private void MovePointer(PointerEvent pointer)
    {
        var (x, y) = CellAt(pointer.Position);
        if (_pointer != pointer.PointerId)
        {
            if (!pointer.Modifiers.HasFlag(Modifiers.Shift) && Session.Model.MouseTrackingMode != MouseTrackingMode.None)
                Session.Send(Session.Model.GenerateMouseEvent(MouseButton.None, x, y, MouseEventType.Move, ToTerminalModifiers(pointer.Modifiers)));
            return;
        }
        if (_remoteMouse)
            Session.Send(Session.Model.GenerateMouseEvent(_remoteButton, x, y, MouseEventType.Drag, ToTerminalModifiers(pointer.Modifiers)));
        else
        {
            var viewport = Session.Model.Buffer.ViewportY;
            if (!_dragged)
            {
                if ((x, y + viewport) == _anchor)
                    return;
                _dragged = true;
                // XTerm takes viewport-relative rows for its selection API.
                Session.Model.Selection.StartSelection(_anchor.X, _anchor.Y - viewport, SelectionMode.Normal);
            }
            Session.Model.Selection.UpdateSelection(x, y);
        }
        Redraw();
    }

    private void FinishPointer(PointerEvent pointer)
    {
        if (_pointer != pointer.PointerId)
            return;
        if (_remoteMouse)
        {
            var (x, y) = CellAt(pointer.Position);
            Session.Send(Session.Model.GenerateMouseEvent(_remoteButton, x, y, MouseEventType.Up, ToTerminalModifiers(pointer.Modifiers)));
        }
        else if (_dragged)
            Session.Model.Selection.EndSelection();
        _pointer = null;
        _surface.Current?.ReleasePointerCapture(pointer.PointerId);
        Redraw();
    }

    private void OnWheel(WheelEvent wheel)
    {
        var delta = wheel.DeltaY == 0 ? wheel.DeltaX : wheel.DeltaY;
        if (delta == 0)
            return;
        wheel.PreventDefault();
        if (wheel.Modifiers == Modifiers.Control && wheel.DeltaY != 0)
        {
            Zoom(wheel);
            return;
        }
        _zoomDelta = 0;
        if (!wheel.Modifiers.HasFlag(Modifiers.Shift) && Session.Model.MouseTrackingMode != MouseTrackingMode.None)
        {
            var (x, y) = CellAt(wheel.Position);
            Session.Send(Session.Model.GenerateMouseEvent(delta < 0 ? MouseButton.WheelUp : MouseButton.WheelDown, x, y,
                delta < 0 ? MouseEventType.WheelUp : MouseEventType.WheelDown, ToTerminalModifiers(wheel.Modifiers)));
        }
        else if (Session.Model.IsAlternateBufferActive && !wheel.Modifiers.HasFlag(Modifiers.Shift))
        {
            var key = delta < 0 ? XTerm.Input.Key.UpArrow : XTerm.Input.Key.DownArrow;
            for (var i = 0; i < 3; i++) Session.Send(Session.Model.GenerateKeyInput(key, TerminalModifiers.None));
        }
        else
            Session.Model.ScrollLines(Math.Sign(delta) * Math.Max(1, (int)(Math.Abs(delta) / _cellHeight)));
        Redraw();
    }

    private void Zoom(WheelEvent wheel)
    {
        if (wheel.MomentumPhase != ScrollPhase.None)
            return;
        var steps = Math.Sign(wheel.DeltaY);
        if (wheel.IsPrecise)
        {
            if (Math.Sign(_zoomDelta) != steps)
                _zoomDelta = 0;
            _zoomDelta += wheel.DeltaY;
            steps = (int)(_zoomDelta / PrecisionZoomStep);
            _zoomDelta -= steps * PrecisionZoomStep;
        }
        else
            _zoomDelta = 0;

        var size = Math.Clamp(Session.FontSize - steps, MinimumFontSize, MaximumFontSize);
        if (size == Session.FontSize)
            return;
        Session.FontSize = size;
        OnSize(_viewportBox, _viewportScale);
    }

    TextInputOptions ITextInputClient.Options => new(autoCorrect: false) { IsReadOnly = !Session.AcceptsInput };
    int ITextInputClient.Length => _composition.Length;
    TextInputRange ITextInputClient.Selection { get => _compositionSelection; set => _compositionSelection = value.Clamp(_composition.Length); }
    TextInputRange? ITextInputClient.Composition => _composition.Length == 0 ? null : new(0, _composition.Length);
    string ITextInputClient.GetText(TextInputRange range) => _composition[range.Clamp(_composition.Length).Start..range.Clamp(_composition.Length).End];
    Rect ITextInputClient.GetCaretRect() => Caret(_compositionSelection.End);
    Rect ITextInputClient.GetTextBounds(TextInputRange range) => Caret(range.Start);

    private Rect Caret(int offset)
    {
        var bounds = _surface.Current?.GetBoundingClientRect() ?? default;
        var buffer = Session.Model.Buffer;
        var row = Math.Clamp(buffer.BaseY + buffer.Y - buffer.ViewportY, 0, Session.Model.Rows - 1);
        var col = Math.Clamp(buffer.X + offset, 0, Session.Model.Cols - 1);
        return new(bounds.X + Padding + col * _cellWidth, bounds.Y + Padding + row * _cellHeight, _cellWidth, _cellHeight);
    }

    void ITextInputClient.SetComposition(string text, TextInputRange selection)
    {
        _composition = text;
        _compositionSelection = selection.Clamp(text.Length);
        Session.Model.ScrollToBottom();
        Redraw();
    }

    void ITextInputClient.ReplaceRange(TextInputRange range, string text) => ((ITextInputClient)this).Commit(text);

    void ITextInputClient.Commit(string text)
    {
        _composition = "";
        _compositionSelection = default;
        if (Session.AcceptsInput && text.Length > 0 && text.All(character => !char.IsControl(character)))
        {
            Session.Model.Selection.ClearSelection();
            Session.Model.ScrollToBottom();
            Session.Send(text);
        }
        Redraw();
    }
}
