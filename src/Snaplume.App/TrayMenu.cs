using Snaplume.Core;
using Snaplume.Platform;

namespace Snaplume;

/// <summary>What the tray menu runs; the application maps each one to its action (<see cref="TrayMenu.Build"/>).</summary>
public enum TrayCommand
{
    ShowPanel,
    CaptureRegion,
    CaptureScreen,
    CaptureWindow,
    CaptureAllScreens,
    RepeatLast,
    CaptureScrolling,
    Interval,
    StopInterval,
    CaptureText,
    ReadQr,
    PickColor,
    PinCapture,
    ClosePins,
    RecordRegion,
    RecordScreen,
    StopVideo,
    PauseVideo,
    EditLast,
    CopyLast,
    ShowLastInFolder,
    OpenClipboard,
    NewWorkspace,
    ShowWorkspaceWindow,
    OpenFolder,
    Settings,
    Quit,
}

/// <summary>The state the tray menu is built from, read when it opens.</summary>
public sealed record TrayState
{
    public bool WindowDetection { get; init; }
    public bool ActiveWindow { get; init; }
    public bool Scrolling { get; init; }
    public bool Recording { get; init; }
    public bool CanPause { get; init; }
    public bool Paused { get; init; }
    public bool IntervalRunning { get; init; }
    public int IntervalNumber { get; init; }
    public int IntervalCount { get; init; }
    public int Pins { get; init; }
    /// <summary>The timer delays offered, and the one chosen in the settings (checked).</summary>
    public IReadOnlyList<int> Delays { get; init; } = [];
    public int ChosenDelay { get; init; }
    /// <summary>The workspaces, the active one checked.</summary>
    public IReadOnlyList<TrayMenuItem> Workspaces { get; init; } = [];
}

/// <summary>
/// The tray menu: at most <see cref="MaxEntries"/> entries, the frequent ones first, the others in submenus ("Other
/// captures", "Video", "Last capture", "Workspace").
/// </summary>
public static class TrayMenu
{
    public const int MaxEntries = 10;

    /// <param name="command">The action of a command (posted to the UI thread by the caller).</param>
    /// <param name="delayed">The action of a capture with a timer of this many seconds.</param>
    public static List<TrayMenuItem> Build(TrayState state, Func<TrayCommand, Action> command, Func<int, Action> delayed)
    {
        TrayMenuItem Item(string key, TrayCommand id) => new(Loc.T(key), command(id));
        var items = new List<TrayMenuItem>();
        // During a series, where it is and how to stop it, first.
        if (state.IntervalRunning)
            items.Add(new(Loc.T("Tray.StopInterval", state.IntervalNumber, state.IntervalCount), command(TrayCommand.StopInterval)));
        items.Add(new(Loc.T("Tray.MyCaptures"), command(TrayCommand.ShowPanel), Bold: true));
        items.Add(TrayMenuItem.Separator);
        items.Add(Item(state.WindowDetection ? "Tray.CaptureRegion" : "Tray.CaptureArea", TrayCommand.CaptureRegion));
        items.Add(Item("Tray.CaptureScreen", TrayCommand.CaptureScreen));
        items.Add(new(Loc.T("Tray.OtherCaptures"), Children: OtherCaptures(state, command, delayed)));

        // During a recording, stopping it is one click; pausing too, unless a series is also running (the recording bar
        // pauses it all the same), so that the menu never grows past its limit.
        if (state.Recording)
        {
            items.Add(Item("Tray.StopVideo", TrayCommand.StopVideo));
            if (state.CanPause && !state.IntervalRunning)
                items.Add(Item(state.Paused ? "Tray.ResumeVideo" : "Tray.PauseVideo", TrayCommand.PauseVideo));
        }
        else
        {
            items.Add(new(Loc.T("Tray.Video"), Children:
            [
                Item("Tray.RecordVideo", TrayCommand.RecordRegion),
                Item("Tray.RecordScreenVideo", TrayCommand.RecordScreen),
            ]));
        }
        items.Add(new(Loc.T("Tray.LastCapture"), Children:
        [
            Item("Tray.EditLast", TrayCommand.EditLast),
            Item("Tray.CopyLast", TrayCommand.CopyLast),
            Item("Tray.ShowLastInFolder", TrayCommand.ShowLastInFolder),
            TrayMenuItem.Separator,
            Item("Tray.OpenClipboard", TrayCommand.OpenClipboard),
        ]));
        items.Add(TrayMenuItem.Separator);

        var workspaces = state.Workspaces.ToList();
        if (workspaces.Count > 0) workspaces.Add(TrayMenuItem.Separator);
        workspaces.Add(Item("Tray.NewWorkspace", TrayCommand.NewWorkspace));
        workspaces.Add(TrayMenuItem.Separator);
        workspaces.Add(Item("Tray.Workspace", TrayCommand.ShowWorkspaceWindow));
        workspaces.Add(Item("Tray.OpenFolder", TrayCommand.OpenFolder));
        items.Add(new(Loc.T("Tray.Workspaces"), Children: workspaces));
        items.Add(Item("Tray.Settings", TrayCommand.Settings));
        items.Add(Item("Tray.Quit", TrayCommand.Quit));
        return items;
    }

    /// <summary>The entries of a menu, separators aside.</summary>
    public static int Entries(IEnumerable<TrayMenuItem> items) => items.Count(i => i.Text != null);

    private static List<TrayMenuItem> OtherCaptures(TrayState state, Func<TrayCommand, Action> command, Func<int, Action> delayed)
    {
        TrayMenuItem Item(string key, TrayCommand id) => new(Loc.T(key), command(id));
        var items = new List<TrayMenuItem>();
        // The window the user was in before opening the menu (the platform looks past the taskbar or panel).
        if (state.ActiveWindow) items.Add(Item("Tray.CaptureActiveWindow", TrayCommand.CaptureWindow));
        items.Add(Item("Tray.CaptureAllScreens", TrayCommand.CaptureAllScreens));
        items.Add(Item("Tray.RepeatLast", TrayCommand.RepeatLast));
        if (state.Scrolling) items.Add(Item("Tray.CaptureScrolling", TrayCommand.CaptureScrolling));
        items.Add(new(Loc.T("Tray.CaptureDelayed"), Children: state.Delays
            .Select(seconds => new TrayMenuItem(Workspace.CaptureHostWindow.TimerLabel(seconds), delayed(seconds), Checked: seconds == state.ChosenDelay))
            .ToList()));
        if (!state.IntervalRunning) items.Add(Item("Tray.Interval", TrayCommand.Interval));
        items.Add(TrayMenuItem.Separator);
        items.Add(Item("Ocr.CaptureText", TrayCommand.CaptureText));
        items.Add(Item("Tray.ReadQr", TrayCommand.ReadQr));
        items.Add(Item("Tray.PickColor", TrayCommand.PickColor));
        items.Add(Item("Tray.PinCapture", TrayCommand.PinCapture));
        if (state.Pins > 0) items.Add(new(Loc.T("Tray.ClosePins", state.Pins), command(TrayCommand.ClosePins)));
        return items;
    }
}
