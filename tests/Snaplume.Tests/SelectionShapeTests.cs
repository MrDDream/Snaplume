using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Platform;

namespace Snaplume.Tests;

/// <summary>Area selection with a ratio (R) or a fixed size (S).</summary>
public class SelectionShapeTests
{
    private static readonly PixelRect[] Monitors = { new(0, 0, 1920, 1080), new(1920, 0, 1280, 1024) };
    private static readonly PixelRect Desktop = new(0, 0, 3200, 1080);

    [Fact]
    public void A_ratio_lengthens_the_short_side_in_the_direction_of_the_drag()
    {
        // 160 × 10 dragged down right: 16:9 makes it 160 × 90.
        Assert.Equal(new PixelRect(100, 100, 160, 90), SelectionShape.Constrain(100, 100, 259, 109, 16, 9, Desktop));
        // 10 × 90 dragged up left: 160 × 90 ending at the start point.
        Assert.Equal(new PixelRect(141, 211, 160, 90), SelectionShape.Constrain(300, 300, 291, 211, 16, 9, Desktop));
        // Square.
        Assert.Equal(new PixelRect(10, 10, 50, 50), SelectionShape.Constrain(10, 10, 59, 30, 1, 1, Desktop));
    }

    [Fact]
    public void A_ratio_stays_inside_the_desktop()
    {
        // Near the bottom: the height is cut, the width follows.
        var rect = SelectionShape.Constrain(100, 1000, 900, 1010, 16, 9, Desktop);
        Assert.Equal(1080, rect.Bottom);
        Assert.Equal(80, rect.Height);
        Assert.Equal(142, rect.Width);
        // Near the left edge, dragging left.
        var left = SelectionShape.Constrain(30, 500, 0, 900, 4, 3, Desktop);
        Assert.Equal(0, left.X);
        Assert.Equal(31, left.Width);
        Assert.Equal(23, left.Height);
    }

    [Theory]
    [InlineData("800x600", 800, 600)]
    [InlineData(" 800 X 600 ", 800, 600)]
    [InlineData("1280×720", 1280, 720)]
    [InlineData("2*2", 2, 2)]
    public void Typed_sizes_are_read(string text, int width, int height) =>
        Assert.Equal((width, height), SelectionShape.ParseSize(text));

    [Theory]
    [InlineData("")]
    [InlineData("800")]
    [InlineData("800x")]
    [InlineData("1x600")]
    [InlineData("800x600x2")]
    [InlineData("-800x600")]
    [InlineData("800x99999")]
    [InlineData("8OOx600")]
    public void Wrong_sizes_are_refused(string text) => Assert.Null(SelectionShape.ParseSize(text));

    [Fact]
    public void A_fixed_area_follows_the_mouse_inside_its_monitor()
    {
        // Centered on the mouse.
        Assert.Equal(new PixelRect(600, 240, 800, 600), SelectionShape.Fixed(1000, 540, (800, 600), Monitors[0], Desktop));
        // Near the right edge of the first monitor: kept on it, not across two monitors.
        Assert.Equal(new PixelRect(1120, 0, 800, 600), SelectionShape.Fixed(1900, 10, (800, 600), Monitors[0], Desktop));
        // Larger than the monitor: inside the desktop.
        Assert.Equal(new PixelRect(0, 0, 2400, 1080), SelectionShape.Fixed(100, 100, (2400, 1500), Monitors[0], Desktop));
    }

    [Fact]
    public void R_walks_through_the_ratios_and_the_drag_keeps_it()
    {
        var model = new SelectionModel(3200, 1080, Monitors, EmptyWindowSnapshot.Instance);
        PixelRect? done = null;
        model.Completed += r => done = r;
        model.MoveTo(100, 100);
        Assert.True(model.Key(SelectionKey.R));
        Assert.Equal("16:9", SelectionShape.Ratios[model.RatioIndex].Name);
        model.Press();
        model.MoveTo(259, 105);
        Assert.Equal(new PixelRect(100, 100, 160, 90), model.Focus);
        model.Release();
        Assert.Equal(new PixelRect(100, 100, 160, 90), done);

        var other = new SelectionModel(3200, 1080, Monitors, EmptyWindowSnapshot.Instance);
        for (int i = 0; i < SelectionShape.Ratios.Length; i++) other.Key(SelectionKey.R);
        Assert.Equal(0, other.RatioIndex);
    }

    [Fact]
    public void S_then_a_typed_size_makes_a_fixed_area_that_a_click_captures()
    {
        var model = new SelectionModel(3200, 1080, Monitors, EmptyWindowSnapshot.Instance);
        PixelRect? done = null;
        model.Completed += r => done = r;
        model.MoveTo(1000, 540);
        Assert.True(model.Key(SelectionKey.S));
        Assert.True(model.IsTypingSize);
        foreach (var c in "80a0x6") model.Type(c);
        Assert.Equal("800x6", model.TypedSize);
        Assert.False(model.Type('x')); // one separator
        model.Key(SelectionKey.Backspace);
        model.Type('6');
        model.Type('0');
        model.Type('0');
        // Not while typing: F would capture the screen.
        Assert.True(model.Key(SelectionKey.F));
        Assert.Null(done);
        model.Key(SelectionKey.Enter);
        Assert.False(model.IsTypingSize);
        Assert.Equal((800, 600), model.FixedSize);
        Assert.Equal(new PixelRect(600, 240, 800, 600), model.Focus);

        // A small move while pressing is still a click.
        model.Press();
        model.MoveTo(1010, 545);
        model.Release();
        Assert.Equal(new PixelRect(610, 245, 800, 600), done);
    }

    [Fact]
    public void Escape_leaves_the_typing_then_the_selection()
    {
        var model = new SelectionModel(3200, 1080, Monitors, EmptyWindowSnapshot.Instance);
        bool cancelled = false;
        model.Cancelled += () => cancelled = true;
        model.MoveTo(10, 10);
        model.Key(SelectionKey.S);
        model.Type('9');
        model.Key(SelectionKey.Enter); // "9" is not a size: still typing
        Assert.True(model.IsTypingSize);
        model.Key(SelectionKey.Escape);
        Assert.False(model.IsTypingSize);
        Assert.False(cancelled);
        Assert.Null(model.FixedSize);

        // S again goes back to a free area.
        model.FixedSize = (300, 200);
        model.Key(SelectionKey.S);
        Assert.Null(model.FixedSize);
        model.Key(SelectionKey.Escape);
        Assert.True(cancelled);
    }

    [Fact]
    public void Settings_keep_a_valid_shape()
    {
        var settings = new AppSettings { SelectionRatio = "21:9", SelectionFixedSize = "big" };
        settings.Sanitize();
        Assert.Equal(("free", ""), (settings.SelectionRatio, settings.SelectionFixedSize));
        settings = new AppSettings { SelectionRatio = " 4:3", SelectionFixedSize = "1280 X 720" };
        settings.Sanitize();
        Assert.Equal(("4:3", "1280x720"), (settings.SelectionRatio, settings.SelectionFixedSize));
    }
}
