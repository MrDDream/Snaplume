using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Snaplume.Core;
using Snaplume.Platform;
using Snaplume.Recording;

namespace Snaplume.Tests;

/// <summary>The keys pressed during a recording, shown in the video.</summary>
[Collection(ApplicationState.Name)]
public class KeystrokeTests
{
    private static KeyInput Down(Key key, string? text = null) => new(key, true, text);
    private static KeyInput Up(Key key) => new(key, false);

    [Fact]
    public void Modifiers_held_go_with_the_next_key()
    {
        var tracker = new KeystrokeTracker();
        Assert.Null(tracker.Handle(Down(Key.LeftCtrl)));
        Assert.Null(tracker.Handle(Down(Key.RightShift)));
        Assert.Equal(new Keystroke(KeyModifiers.Control | KeyModifiers.Shift, Key.S, "s"), tracker.Handle(Down(Key.S, "s")));
        Assert.Null(tracker.Handle(Up(Key.S)));
        Assert.Null(tracker.Handle(Up(Key.RightShift)));
        Assert.Equal(new Keystroke(KeyModifiers.Control, Key.Z), tracker.Handle(Down(Key.Z)));
        Assert.Null(tracker.Handle(Up(Key.LeftCtrl)));
        Assert.Equal(new Keystroke(KeyModifiers.None, Key.A), tracker.Handle(Down(Key.A)));
        Assert.Null(tracker.Handle(Down(Key.None)));
    }

    [Fact]
    public void Shortcuts_only_never_show_what_is_typed()
    {
        Assert.True(new Keystroke(KeyModifiers.Control, Key.C).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.True(new Keystroke(KeyModifiers.Alt, Key.Tab).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.True(new Keystroke(KeyModifiers.Meta, Key.E).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.True(new Keystroke(KeyModifiers.None, Key.Escape).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.True(new Keystroke(KeyModifiers.None, Key.Enter).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.True(new Keystroke(KeyModifiers.None, Key.F5).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.False(new Keystroke(KeyModifiers.None, Key.A).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.False(new Keystroke(KeyModifiers.Shift, Key.A).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.False(new Keystroke(KeyModifiers.None, Key.D4).ShowsIn(KeystrokeMode.Shortcuts));
        Assert.False(new Keystroke(KeyModifiers.None, Key.Space).ShowsIn(KeystrokeMode.Shortcuts));

        Assert.True(new Keystroke(KeyModifiers.None, Key.A).ShowsIn(KeystrokeMode.All));
        Assert.False(new Keystroke(KeyModifiers.Control, Key.C).ShowsIn(KeystrokeMode.Off));
    }

    [Fact]
    public void Labels_name_the_modifiers_then_the_key()
    {
        Assert.Equal(new[] { Loc.T("Hotkey.Key.Ctrl"), Loc.T("Hotkey.Key.Shift"), "S" },
            new Keystroke(KeyModifiers.Control | KeyModifiers.Shift, Key.S, "s").Labels);
        Assert.Equal("←", new Keystroke(KeyModifiers.None, Key.Left).KeyLabel);
        Assert.Equal(Loc.T("Hotkey.Key.Escape"), new Keystroke(KeyModifiers.None, Key.Escape).KeyLabel);
        // The character of the layout wins over the US one; whitespace and control characters do not.
        Assert.Equal("É", new Keystroke(KeyModifiers.None, Key.Oem8, "é").KeyLabel);
        Assert.Equal("M", new Keystroke(KeyModifiers.None, Key.OemSemicolon, "m").KeyLabel);
        Assert.Equal(";", new Keystroke(KeyModifiers.None, Key.OemSemicolon).KeyLabel);
        Assert.Equal(Loc.T("Hotkey.Key.Space"), new Keystroke(KeyModifiers.None, Key.Space, " ").KeyLabel);
        Assert.Equal(Loc.T("Hotkey.Key.Enter"), new Keystroke(KeyModifiers.None, Key.Enter, "\r").KeyLabel);
        Assert.Equal("7", new Keystroke(KeyModifiers.None, Key.NumPad7).KeyLabel);
        Assert.Equal("F5", new Keystroke(KeyModifiers.None, Key.F5).KeyLabel);
    }

    [Fact]
    public void Repeats_are_counted_and_the_line_goes_away()
    {
        var feed = new KeystrokeFeed();
        var left = new Keystroke(KeyModifiers.None, Key.Left);
        var save = new Keystroke(KeyModifiers.Control, Key.S);
        var t = TimeSpan.FromSeconds(10);
        feed.Add(save, t);
        feed.Add(left, t + TimeSpan.FromMilliseconds(200));
        feed.Add(left, t + TimeSpan.FromMilliseconds(400));
        feed.Add(left, t + TimeSpan.FromMilliseconds(600));
        var shown = feed.Visible(t + TimeSpan.FromSeconds(1));
        Assert.Equal(2, shown.Count);
        Assert.Equal(new KeystrokeFeed.Entry(save, 1), shown[0]);
        Assert.Equal(new KeystrokeFeed.Entry(left, 3), shown[1]);
        Assert.Equal("×3", shown[1].CountLabel);
        Assert.Equal("", shown[0].CountLabel);

        // Gone after the hold; the next key starts a new line.
        var later = t + TimeSpan.FromMilliseconds(600) + KeystrokeFeed.Hold + TimeSpan.FromMilliseconds(1);
        Assert.Empty(feed.Visible(later));
        feed.Add(left, later);
        Assert.Equal(new[] { new KeystrokeFeed.Entry(left, 1) }, feed.Visible(later));

        // A few keystrokes at most: the oldest go.
        for (int i = 0; i < 5; i++) feed.Add(new Keystroke(KeyModifiers.Control, Key.D1 + i), later);
        var last = feed.Visible(later);
        Assert.Equal(KeystrokeFeed.MaxEntries, last.Count);
        Assert.Equal(Key.D5, last[^1].Stroke.Key);
    }

    [Fact]
    public void System_key_codes_become_keys()
    {
        Assert.Equal(Key.A, KeyCodes.FromWindows(0x41));
        Assert.Equal(Key.D7, KeyCodes.FromWindows(0x37));
        Assert.Equal(Key.F12, KeyCodes.FromWindows(0x7B));
        Assert.Equal(Key.LeftCtrl, KeyCodes.FromWindows(0xA2));
        Assert.Equal(Key.Escape, KeyCodes.FromWindows(0x1B));
        Assert.Equal(Key.None, KeyCodes.FromWindows(0xE8));

        Assert.Equal(Key.A, KeyCodes.FromKeysym('a'));
        Assert.Equal(Key.Left, KeyCodes.FromKeysym(0xFF51));
        Assert.Equal(Key.F1, KeyCodes.FromKeysym(0xFFBE));
        Assert.Equal(Key.LeftCtrl, KeyCodes.FromKeysym(0xFFE3));
        Assert.Equal(Key.Oem8, KeyCodes.FromKeysym(0xE9));
        Assert.Equal("é", KeyCodes.TextOfKeysym(0xE9));
        Assert.Equal("€", KeyCodes.TextOfKeysym(0x010020AC));
        // AltGr is not a modifier of shortcuts.
        Assert.Equal(Key.None, KeyCodes.FromKeysym(0xFE03));
        Assert.Null(KeyCodes.TextOfKeysym(0xFF0D));
    }

    [Fact]
    public void The_setting_is_kept_within_its_values()
    {
        Assert.Equal("shortcuts", new AppSettings().VideoKeystrokes);
        var settings = new AppSettings { VideoKeystrokes = "ALL" };
        settings.Sanitize();
        Assert.Equal("all", settings.VideoKeystrokes);
        settings.VideoKeystrokes = "loud";
        settings.Sanitize();
        Assert.Equal("shortcuts", settings.VideoKeystrokes);
        Assert.Equal(KeystrokeMode.Off, KeystrokeModes.Parse("off"));
    }

    [AvaloniaFact]
    public void The_overlay_shows_the_keys_of_the_source_then_hides()
    {
        var now = TimeSpan.FromSeconds(1);
        var overlay = new KeystrokeOverlay(new Capturing.PixelRect(100, 100, 800, 600), KeystrokeMode.Shortcuts, () => now);
        var source = new FakeSource();
        try
        {
            Assert.True(overlay.Start(source));
            Assert.NotNull(source.Key);
            overlay.Receive(Down(Key.A, "a")); // typed: not shown
            Assert.False(overlay.IsVisible);
            overlay.Receive(Down(Key.LeftCtrl));
            overlay.Receive(Down(Key.S, "s"));
            overlay.Receive(Down(Key.S, "s"));
            Assert.True(overlay.IsVisible);
            Assert.Equal(new[] { Loc.T("Hotkey.Key.Ctrl") + "+S ×2" }, overlay.Shown);

            now += KeystrokeFeed.Hold + TimeSpan.FromMilliseconds(50);
            overlay.Refresh();
            Assert.False(overlay.IsVisible);
            Assert.Empty(overlay.Shown);
        }
        finally
        {
            overlay.Stop();
        }
        Assert.True(source.Stopped);
    }

    [AvaloniaFact]
    public void Nothing_is_watched_when_the_setting_is_off()
    {
        var overlay = new KeystrokeOverlay(new Capturing.PixelRect(0, 0, 400, 300), KeystrokeMode.Off);
        var source = new FakeSource();
        Assert.False(overlay.Start(source));
        Assert.Null(source.Key);
        overlay.Stop();
    }

    private sealed class FakeSource : IKeystrokeSource
    {
        public Action<KeyInput>? Key;
        public bool Stopped;

        public IDisposable? Watch(Action<KeyInput> key)
        {
            Key = key;
            return new Stop(this);
        }

        private sealed class Stop(FakeSource source) : IDisposable
        {
            public void Dispose() => source.Stopped = true;
        }
    }
}
