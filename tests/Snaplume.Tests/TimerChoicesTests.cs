using Snaplume.Core;
using Xunit;

namespace Snaplume.Tests;

public class TimerChoicesTests
{
    [Theory]
    [InlineData(3, new[] { 1, 2, 3, 5, 10, 15 })]
    [InlineData(7, new[] { 1, 2, 3, 5, 7, 10, 15 })]
    [InlineData(0, new[] { 1, 2, 3, 5, 10, 15 })]
    [InlineData(60, new[] { 1, 2, 3, 5, 10, 15, 60 })]
    public void The_tray_timer_offers_the_settings_delays_and_the_chosen_one(int chosen, int[] expected) =>
        Assert.Equal(expected, AppSettings.TimerChoices(chosen));
}
