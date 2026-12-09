namespace Snaplume.Capturing;

/// <summary>Zoom and opacity of a capture pinned on the screen (wheel, Ctrl+wheel).</summary>
public static class PinView
{
    public const double MinZoom = 0.1, MaxZoom = 4;
    public const double MinOpacity = 0.2;

    /// <summary>The next zoom, 10 % larger or smaller; crossing 100 % stops there (the size of the capture, pixel for pixel).</summary>
    public static double NextZoom(double zoom, int direction)
    {
        if (direction == 0) return zoom;
        double next = direction > 0 ? zoom * 1.1 : zoom / 1.1;
        if ((zoom < 1 && next > 1) || (zoom > 1 && next < 1)) next = 1;
        return Math.Round(Math.Clamp(next, MinZoom, MaxZoom), 4);
    }

    /// <summary>The next opacity, by tenths, never so low that the pin could be lost.</summary>
    public static double NextOpacity(double opacity, int direction) =>
        direction == 0 ? opacity : Math.Round(Math.Clamp(opacity + 0.1 * Math.Sign(direction), MinOpacity, 1), 2);
}
