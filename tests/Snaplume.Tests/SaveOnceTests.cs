using Snaplume.Core;

namespace Snaplume.Tests;

public class SaveOnceTests
{
    [Fact]
    public async Task Asked_twice_while_writing_writes_once()
    {
        int writes = 0;
        var gate = new TaskCompletionSource();
        var once = new SaveOnce(async () =>
        {
            writes++;
            await gate.Task;
            return "/captures/a.png";
        }, _ => true);
        var first = once.GetAsync();
        var second = once.GetAsync();
        gate.SetResult();
        Assert.Equal("/captures/a.png", await first);
        Assert.Equal("/captures/a.png", await second);
        Assert.Equal("/captures/a.png", await once.GetAsync());
        Assert.Equal(1, writes);
    }

    [Fact]
    public async Task Written_again_after_a_failure_or_once_deleted()
    {
        int writes = 0;
        bool exists = true;
        var once = new SaveOnce(() => Task.FromResult<string?>(++writes == 1 ? null : $"/captures/{writes}.png"), _ => exists);
        Assert.Null(await once.GetAsync());
        Assert.Equal("/captures/2.png", await once.GetAsync());
        exists = false;
        Assert.Equal("/captures/3.png", await once.GetAsync());
    }

    [Fact]
    public async Task A_capture_already_saved_is_never_written()
    {
        Assert.Equal("/captures/x.png", await SaveOnce.Saved("/captures/x.png").GetAsync());
    }
}
