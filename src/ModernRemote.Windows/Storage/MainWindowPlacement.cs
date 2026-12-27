using System.Text.Json;
using System.Text.Json.Serialization;
using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace ModernRemote.Storage;

internal sealed record WindowGeometry(float X, float Y, float Width, float Height, bool Maximized);

[JsonSerializable(typeof(WindowGeometry))]
internal sealed partial class WindowGeometryJson : JsonSerializerContext;

internal sealed class MainWindowPlacement(string directory)
{
    private readonly string _path = Path.Combine(directory, "window.json");
    private bool _maximized;

    internal void Restore(Window window)
    {
        try
        {
            using var file = File.OpenRead(_path);
            if (JsonSerializer.Deserialize(file, WindowGeometryJson.Default.WindowGeometry) is not { } saved
                || !float.IsFinite(saved.X) || !float.IsFinite(saved.Y) || !float.IsFinite(saved.Width) || !float.IsFinite(saved.Height)
                || saved.Width <= 0 || saved.Height <= 0 || window.Screens is not { } screens)
                return;

            var center = new Point(saved.X + saved.Width / 2, saved.Y + saved.Height / 2);
            var screen = screens.FromPoint(center) ?? screens.Primary;
            if (screen is null || screen.WorkingArea.Width <= 0 || screen.WorkingArea.Height <= 0)
                return;
            var area = screen.WorkingArea;
            var minWidth = Math.Min((float)(window.MinWidth ?? 0), area.Width);
            var minHeight = Math.Min((float)(window.MinHeight ?? 0), area.Height);
            window.MinWidth = minWidth;
            window.MinHeight = minHeight;
            var width = Math.Clamp(saved.Width, minWidth, area.Width);
            var height = Math.Clamp(saved.Height, minHeight, area.Height);
            var position = new Point(Math.Clamp(saved.X, area.X, Math.Max(area.X, area.Right - width)),
                Math.Clamp(saved.Y, area.Y, Math.Max(area.Y, area.Bottom - height)));
            window.ApplyPlacement(new(position, new Size(width, height), saved.Maximized ? WindowState.Maximized : WindowState.Normal), ensureOnScreen: false);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
    }

    internal void Observe(WindowState state)
    {
        if (state is WindowState.Normal or WindowState.Maximized)
            _maximized = state == WindowState.Maximized;
    }

    internal void Save(Window window, WindowState? beforeFullscreen)
    {
        var placement = window.GetPlacement();
        var state = beforeFullscreen ?? placement.State;
        var geometry = new WindowGeometry(placement.Position.X, placement.Position.Y, placement.Size.Width, placement.Size.Height,
            state == WindowState.Maximized || state == WindowState.Minimized && _maximized);
        var temp = _path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(directory);
            using (var file = File.Create(temp))
                JsonSerializer.Serialize(file, geometry, WindowGeometryJson.Default.WindowGeometry);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }
}
