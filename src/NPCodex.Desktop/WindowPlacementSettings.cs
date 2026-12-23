using System.Drawing;
using System.Text.Json;

namespace NPCodex.Desktop;

/// <summary>Normal window bounds in desktop coordinates, plus the non-minimized state.</summary>
internal sealed record WindowPlacementSettings(int X, int Y, int Width, int Height, bool Maximized)
{
    internal Rectangle Bounds => new(X, Y, Width, Height);

    // Ignore malformed/unreasonable settings instead of propagating overflow
    // or trying to create a gigantic or invisible window.
    internal bool IsValid => X is >= -100_000 and <= 100_000 &&
        Y is >= -100_000 and <= 100_000 &&
        Width is > 0 and <= 100_000 && Height is > 0 and <= 100_000;

    internal static WindowPlacementSettings From(Rectangle bounds, bool maximized) =>
        new(bounds.X, bounds.Y, bounds.Width, bounds.Height, maximized);
}

/// <summary>Pure placement policy usable in platform-independent regression tests.</summary>
internal static class WindowPlacementGeometry
{
    internal static Rectangle Fit(Rectangle desired, Size minimum,
        IReadOnlyList<Rectangle> workingAreas, Rectangle fallbackArea)
    {
        desired.Width = Math.Max(desired.Width, minimum.Width);
        desired.Height = Math.Max(desired.Height, minimum.Height);

        static long Area(Rectangle rectangle) =>
            (long)rectangle.Width * rectangle.Height;

        var areas = workingAreas.Where(area => area.Width > 0 && area.Height > 0).ToArray();
        if (areas.Length == 0)
            areas = [fallbackArea];

        // Keep intentional multi-monitor spans (including negative coordinates)
        // and ordinary small border/taskbar overlaps. A usable caption and most
        // of the window must be visible; otherwise recover onto an active screen.
        var caption = new Rectangle(desired.X, desired.Y,
            desired.Width, Math.Min(32, desired.Height));
        var captionVisible = areas.Any(area =>
        {
            var visible = Rectangle.Intersect(caption, area);
            return visible.Width >= Math.Min(160, caption.Width) &&
                   visible.Height >= Math.Min(24, caption.Height);
        });
        var visibleArea = areas.Sum(area => Area(Rectangle.Intersect(desired, area)));
        if (captionVisible && visibleArea >= Area(desired) * 0.90)
            return desired;

        // Prefer the screen retaining the largest amount of the old window.
        // For a disconnected monitor, use the owner/primary monitor.
        var best = areas.OrderByDescending(area => Area(Rectangle.Intersect(desired, area))).First();
        if (Area(Rectangle.Intersect(desired, best)) == 0)
            best = fallbackArea;

        int width = Math.Max(minimum.Width, Math.Min(desired.Width, best.Width));
        int height = Math.Max(minimum.Height, Math.Min(desired.Height, best.Height));
        int x = Math.Clamp(desired.X, best.Left, best.Left + Math.Max(0, best.Width - width));
        int y = Math.Clamp(desired.Y, best.Top, best.Top + Math.Max(0, best.Height - height));
        return new Rectangle(x, y, width, height);
    }
}

/// <summary>
/// Best-effort local UI settings only. Separate files avoid overwriting one
/// dialog's position when another dialog closes; atomic replacement avoids
/// leaving a partial JSON file on interruption.
/// </summary>
internal sealed class WindowPlacementStore(string directory)
{
    private string FilePath(string windowKey) =>
        Path.Combine(directory, windowKey + ".json");

    internal WindowPlacementSettings? Load(string windowKey)
    {
        try
        {
            var path = FilePath(windowKey);
            if (!File.Exists(path)) return null;
            var result = JsonSerializer.Deserialize<WindowPlacementSettings>(File.ReadAllText(path));
            return result is { IsValid: true } ? result : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or JsonException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    internal void Save(string windowKey, WindowPlacementSettings placement)
    {
        if (!placement.IsValid) return;
        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(directory);
            temporaryPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(placement));
            File.Move(temporaryPath, FilePath(windowKey), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException)
        {
            // A local preferences failure must never prevent a form from closing.
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    or NotSupportedException or System.Security.SecurityException) { }
            }
        }
    }
}
