using System.Runtime.InteropServices;
using Snaplume.Capturing;
using static Snaplume.Platform.Windows.Native.NativeMethods;

namespace Snaplume.Platform.Windows.Capturing;

public sealed class WindowLocator : IWindowLocator
{
    /// <param name="virtualBounds">Virtual screen, absolute physical coordinates.</param>
    /// <param name="monitors">Monitors, relative to the top-left corner of <paramref name="virtualBounds"/>.</param>
    /// <returns>A snapshot answering in coordinates relative to <paramref name="virtualBounds"/>, like the overlay image.</returns>
    public IWindowSnapshot Snapshot(PixelRect virtualBounds, IReadOnlyList<PixelRect> monitors) =>
        WindowFinder.Create(virtualBounds, monitors);

    /// <summary>Visible bounds of the active window clipped to the virtual screen, absolute physical coordinates.</summary>
    /// <remarks>
    /// Chosen from the tray menu, the taskbar, its menu or Snaplume's hidden window is in front: the window the user was
    /// working in is then the first one below it.
    /// </remarks>
    public PixelRect? ForegroundWindowBounds()
    {
        var window = ActiveWindow();
        if (window == IntPtr.Zero || WindowFinder.GetWindowBounds(window) is not PixelRect bounds) return null;
        var visible = bounds.Intersect(VirtualScreen());
        return visible.IsEmpty ? null : visible;
    }

    /// <summary>Title and program name of the active window (the same one as <see cref="ForegroundWindowBounds"/>).</summary>
    public ActiveWindowInfo? ForegroundWindowInfo()
    {
        var window = ActiveWindow();
        if (window == IntPtr.Zero) return null;
        var title = new System.Text.StringBuilder(512);
        GetWindowText(window, title, title.Capacity);
        string app = "";
        GetWindowThreadProcessId(window, out uint pid);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            app = process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The program ended meanwhile, or belongs to the system: no name.
        }
        return new ActiveWindowInfo(title.ToString(), app);
    }

    private static IntPtr ActiveWindow()
    {
        var window = GetForegroundWindow();
        if (window != IntPtr.Zero && (!IsWindowVisible(window) || ShellClasses.Contains(GetClassName(window)))) window = FirstUserWindow();
        return window;
    }

    /// <summary>The taskbars, their overflow area, the desktop and popup menus: never "the active window".</summary>
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "Progman", "WorkerW", "#32768",
    };

    /// <summary>The top-most window an application shows (Z-order), outside the shell; zero if none.</summary>
    private static IntPtr FirstUserWindow()
    {
        var found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if ((GetWindowLong(hWnd, GWL_EXSTYLE) & (WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW)) != 0) return true;
            if (ShellClasses.Contains(GetClassName(hWnd)) || WindowFinder.GetWindowBounds(hWnd) is not { Width: >= 8, Height: >= 8 }) return true;
            found = hWnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}

/// <summary>
/// Snapshot of the visible windows (in Z-order) used to highlight capturable areas
/// under the mouse: controls, windows and monitors.
/// </summary>
internal sealed class WindowFinder : IWindowSnapshot
{
    private sealed class Node
    {
        public required IntPtr Handle { get; init; }
        public required PixelRect Rect { get; init; }
        public List<PixelRect>? Children { get; set; }
    }

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", // desktop: the monitor rectangle is used instead
    };

    private const int MinSize = 8;
    private const int MaxChildren = 4000;

    private readonly List<Node> _windows = new();
    private readonly PixelRect _virtual;
    private readonly IReadOnlyList<PixelRect> _monitors;

    private WindowFinder(PixelRect virtualBounds, IReadOnlyList<PixelRect> monitors)
    {
        _virtual = virtualBounds;
        _monitors = monitors;
    }

    /// <param name="virtualBounds">Virtual screen, absolute coordinates.</param>
    /// <param name="monitors">Monitors, relative to the virtual screen origin.</param>
    public static WindowFinder Create(PixelRect virtualBounds, IReadOnlyList<PixelRect> monitors)
    {
        var finder = new WindowFinder(virtualBounds, monitors);
        EnumWindows((hWnd, _) =>
        {
            finder.TryAdd(hWnd);
            return true;
        }, IntPtr.Zero);
        return finder;
    }

    /// <summary>
    /// Candidate areas containing the point, from the smallest (deepest control)
    /// to the largest (monitor). Coordinates are relative to the virtual screen.
    /// </summary>
    /// <remarks>
    /// Child windows are listed on first use only: a window may have thousands of them and most
    /// windows are never hovered.
    /// </remarks>
    public IReadOnlyList<PixelRect> FindAt(int x, int y)
    {
        var result = new List<PixelRect>();
        var window = _windows.FirstOrDefault(n => n.Rect.Contains(x, y));
        if (window != null)
        {
            window.Children ??= LoadChildren(window);
            result.AddRange(window.Children.Where(c => c.Contains(x, y)));
            result.Add(window.Rect);
        }
        result.AddRange(_monitors.Where(m => m.Contains(x, y)));
        return result.Distinct().OrderBy(r => r.Area).ToList();
    }

    /// <summary>Visible bounds of a top-level window (without the invisible resize borders).</summary>
    public static PixelRect? GetWindowBounds(IntPtr hWnd)
    {
        if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf<RECT>()) != 0
            && !GetWindowRect(hWnd, out r))
        {
            return null;
        }
        var rect = PixelRect.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        return rect.IsEmpty ? null : rect;
    }

    private void TryAdd(IntPtr hWnd)
    {
        if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return;
        // Cloaked: windows of other virtual desktops, suspended UWP apps...
        if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return;
        // Click-through windows (Snaplume's recording frame, overlays of other applications).
        if ((GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TRANSPARENT) != 0) return;
        if (IgnoredClasses.Contains(GetClassName(hWnd))) return;
        if (GetWindowBounds(hWnd) is not PixelRect bounds) return;

        var rel = ToRelative(bounds);
        if (rel.Width < MinSize || rel.Height < MinSize) return;
        _windows.Add(new Node { Handle = hWnd, Rect = rel });
    }

    private List<PixelRect> LoadChildren(Node node)
    {
        var list = new List<PixelRect>();
        EnumChildWindows(node.Handle, (child, _) =>
        {
            if (list.Count >= MaxChildren) return false;
            if (!IsWindowVisible(child) || !GetWindowRect(child, out var r)) return true;
            var rel = ToRelative(PixelRect.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)).Intersect(node.Rect);
            if (rel.Width >= MinSize && rel.Height >= MinSize && rel != node.Rect) list.Add(rel);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private PixelRect ToRelative(PixelRect absolute) =>
        absolute.Offset(-_virtual.X, -_virtual.Y).Intersect(new PixelRect(0, 0, _virtual.Width, _virtual.Height));
}
