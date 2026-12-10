using Snaplume.Core;
using Snaplume.Platform;

namespace Snaplume.Tests;

[Collection(ApplicationState.Name)]
public class TrayMenuTests
{
    private static IEnumerable<TrayState> AllStates()
    {
        var workspaces = new[] { new TrayMenuItem("Base", () => { }, Checked: true), new TrayMenuItem("Projet", () => { }) };
        foreach (bool recording in new[] { false, true })
        foreach (bool interval in new[] { false, true })
        foreach (int pins in new[] { 0, 3 })
        foreach (bool everything in new[] { false, true })
            yield return new TrayState
            {
                WindowDetection = everything, ActiveWindow = everything, Scrolling = everything,
                Recording = recording, CanPause = true, IntervalRunning = interval, IntervalNumber = 2, IntervalCount = 10, Pins = pins,
                Delays = [1, 3, 5], ChosenDelay = 3, Workspaces = workspaces,
            };
    }

    private static List<TrayCommand> Commands(IEnumerable<TrayMenuItem> items, Dictionary<Action, TrayCommand> ids) =>
        items.SelectMany(i => i.Children is { } children ? Commands(children, ids)
            : i.Click is { } click && ids.TryGetValue(click, out var id) ? [id] : new List<TrayCommand>()).ToList();

    [Fact]
    public void The_menu_never_has_more_than_ten_entries()
    {
        foreach (var state in AllStates())
        {
            var menu = TrayMenu.Build(state, _ => () => { }, _ => () => { });
            Assert.InRange(TrayMenu.Entries(menu), 5, TrayMenu.MaxEntries);
        }
    }

    [Fact]
    public void Every_command_of_the_state_is_still_reachable()
    {
        foreach (var state in AllStates())
        {
            var ids = new Dictionary<Action, TrayCommand>();
            Action Command(TrayCommand id)
            {
                Action action = () => _ = id; // capturing: one delegate per command
                ids[action] = id;
                return action;
            }
            var reachable = Commands(TrayMenu.Build(state, Command, _ => () => { }), ids);
            Assert.Contains(TrayCommand.ShowPanel, reachable);
            Assert.Contains(TrayCommand.CaptureRegion, reachable);
            Assert.Contains(TrayCommand.EditLast, reachable);
            Assert.Contains(TrayCommand.OpenClipboard, reachable);
            Assert.Contains(TrayCommand.Quit, reachable);
            Assert.Contains(state.Recording ? TrayCommand.StopVideo : TrayCommand.RecordScreen, reachable);
            Assert.Contains(state.IntervalRunning ? TrayCommand.StopInterval : TrayCommand.Interval, reachable);
            Assert.Equal(state.Pins > 0, reachable.Contains(TrayCommand.ClosePins));
            Assert.Equal(state.ActiveWindow, reachable.Contains(TrayCommand.CaptureWindow));
        }
    }

    [Fact]
    public void New_shortcuts_have_no_key_by_default()
    {
        var defaults = new AppSettings();
        Assert.Equal("", defaults.HotkeyEditLast);
        Assert.Equal("", defaults.HotkeyCopyLast);
        Assert.Equal("", defaults.HotkeyOpenClipboard);
        var read = new AppSettings { HotkeyEditLast = null!, HotkeyCopyLast = null!, HotkeyOpenClipboard = null! };
        read.Sanitize();
        Assert.Equal("", read.HotkeyOpenClipboard);
    }
}
