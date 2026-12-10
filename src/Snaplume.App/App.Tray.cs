using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Platform;
using Snaplume.Workspace;

namespace Snaplume;

/// <summary>Notification-area icon: its menu (rebuilt each time it opens), tooltip and click.</summary>
public partial class App
{
    private const string AppName = "Snaplume";
    /// <summary>Longest tooltip Windows accepts (others are shortened the same way).</summary>
    private const int MaxTooltipLength = 127;
    /// <summary>Status shown instead of the workspace name (e.g. the timer countdown), or null.</summary>
    private string? _trayStatus;

    /// <summary>
    /// The action, run on the UI thread: the platform may call tray menu items and notification clicks from its own thread.
    /// </summary>
    public static Action OnUi(Action action) => () => Dispatcher.UIThread.Post(action);

    private void CreateTray()
    {
        try
        {
            Tray = Platform.CreateTray(AppName);
        }
        catch (Exception ex)
        {
            // No notification area (some desktops): the windows and shortcuts still work.
            ErrorLog.Write("Icône de notification", ex);
            return;
        }
        Tray.MenuBuilder = BuildTrayMenu;
        // The platform may raise it on another thread.
        Tray.Activated += () => Dispatcher.UIThread.Post(ToggleQuickPanel);
        // The workspaces read off the UI thread: the tooltip and the menu never wait for an offline network share.
        WorkspaceListing.Updated += UpdateTrayTooltip;
        WorkspaceListing.Refresh();
        UpdateTrayTooltip();
    }

    /// <summary>
    /// Tooltip of the tray icon, e.g. the timer countdown ("Capture in 3 s"); null restores the default text
    /// (the application and its active workspace).
    /// </summary>
    public void SetTrayStatus(string? text)
    {
        _trayStatus = text;
        UpdateTrayTooltip();
    }

    private void UpdateTrayTooltip()
    {
        if (Tray == null) return;
        var text = _trayStatus;
        if (string.IsNullOrEmpty(text))
        {
            var workspace = WorkspaceListing.Current.ActiveName;
            text = workspace.Length == 0 ? AppName : Loc.T("Tray.TooltipWorkspace", Workspaces.DisplayName(workspace));
        }
        if (text.Length > MaxTooltipLength) text = text[..(MaxTooltipLength - 1)] + "…";
        try
        {
            Tray.SetTooltip(text);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Icône de notification", ex);
        }
    }

    /// <summary>
    /// The tray menu, built when it opens: the recording state and the workspaces are read then. Click actions are
    /// posted to the UI thread (some systems call them from their own thread).
    /// </summary>
    private IReadOnlyList<TrayMenuItem> BuildTrayMenu()
    {
        void Capture(CaptureKind mode, int delay = 0) => _ = Captures.CaptureAsync(mode, delay, settleMs: 200);
        var state = new TrayState
        {
            WindowDetection = Platform.Has(PlatformFeatures.WindowDetection),
            ActiveWindow = Platform.Has(PlatformFeatures.ActiveWindow),
            Scrolling = Platform.Has(PlatformFeatures.ScrollingCapture),
            Recording = Videos.IsBusy,
            CanPause = Videos.CanPause,
            Paused = Videos.IsPaused,
            IntervalRunning = Intervals.IsRunning,
            IntervalNumber = Intervals.Number,
            IntervalCount = Intervals.Count,
            Pins = Pin.PinWindow.All.Count,
            Delays = AppSettings.TimerChoices(Settings.DelaySeconds),
            ChosenDelay = Settings.DelaySeconds,
            Workspaces = BuildWorkspacesMenu(),
        };
        Action Run(TrayCommand command) => OnUi(command switch
        {
            TrayCommand.ShowPanel => ShowQuickPanel,
            TrayCommand.CaptureRegion => () => Capture(CaptureKind.Region),
            TrayCommand.CaptureScreen => () => Capture(CaptureKind.Screen),
            TrayCommand.CaptureWindow => () => Capture(CaptureKind.ActiveWindow),
            TrayCommand.CaptureAllScreens => () => Capture(CaptureKind.AllScreens),
            TrayCommand.RepeatLast => () => Capture(CaptureKind.RepeatLast),
            TrayCommand.CaptureScrolling => () => Capture(CaptureKind.Scrolling),
            TrayCommand.Interval => () => _ = ToggleIntervalAsync(),
            TrayCommand.StopInterval => Intervals.Stop,
            TrayCommand.CaptureText => () => _ = Captures.CaptureTextAsync(settleMs: 200),
            TrayCommand.ReadQr => () => _ = Captures.CaptureQrAsync(settleMs: 200),
            TrayCommand.PickColor => () => _ = Captures.PickColorAsync(settleMs: 200),
            TrayCommand.PinCapture => () => _ = Captures.PinCaptureAsync(settleMs: 200),
            TrayCommand.ClosePins => Pin.PinWindow.CloseAll,
            TrayCommand.RecordRegion or TrayCommand.StopVideo => () => _ = Videos.ToggleAsync(settleMs: 200),
            TrayCommand.RecordScreen => () => _ = Videos.ToggleAsync(fullScreen: true, settleMs: 200),
            TrayCommand.PauseVideo => Videos.TogglePause,
            TrayCommand.EditLast => EditLastCapture,
            TrayCommand.CopyLast => () => _ = CopyLastCaptureAsync(),
            TrayCommand.ShowLastInFolder => ShowLastCaptureInFolder,
            TrayCommand.OpenClipboard => () => _ = OpenClipboardImageAsync(),
            TrayCommand.NewWorkspace => () => _ = WorkspaceCommands.CreateAsync(null),
            TrayCommand.ShowWorkspaceWindow => ShowWorkspace,
            TrayCommand.OpenFolder => () => WorkspaceCommands.OpenFolder(null, Workspaces.ActiveName),
            TrayCommand.Settings => ShowSettings,
            _ => ExitApp,
        });
        return TrayMenu.Build(state, Run, seconds => OnUi(() => Capture(CaptureKind.Region, seconds)));
    }

    /// <summary>
    /// The workspaces (the active one checked): as last read (<see cref="WorkspaceListing"/>), read again for the next time
    /// the menu opens. A workspace whose folder cannot be reached is greyed.
    /// </summary>
    private static List<TrayMenuItem> BuildWorkspacesMenu()
    {
        var listing = WorkspaceListing.Current;
        WorkspaceListing.Refresh();
        return listing.Workspaces
            .Select(w => new TrayMenuItem(Workspaces.DisplayName(w.Name), OnUi(() => SelectWorkspaceFromTray(w.Name)),
                Enabled: !w.IsMissing, Checked: string.Equals(w.Name, listing.ActiveName, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private static void SelectWorkspaceFromTray(string name)
    {
        try
        {
            Workspaces.Select(name);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Choix d'un espace de travail", ex);
        }
    }
}
