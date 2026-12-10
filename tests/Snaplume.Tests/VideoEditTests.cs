using Snaplume.Platform;
using Snaplume.Player;

namespace Snaplume.Tests;

/// <summary>Passages cut in the player, speed and silence of the compressed export.</summary>
[Collection(ApplicationState.Name)]
public class VideoEditTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static readonly VideoInfo FullHd = new(1920, 1080, 30, true, TimeSpan.FromMinutes(5));

    [Fact]
    public void Passages_that_overlap_or_touch_become_one()
    {
        var cuts = VideoCuts.Normalize([new(S(10), S(12)), new(S(3), S(1)), new(S(11), S(15)), new(S(15), S(16)), new(S(40), S(40.01)), new(S(50), S(70))], S(60));
        Assert.Equal([new VideoCut(S(1), S(3)), new VideoCut(S(10), S(16)), new VideoCut(S(50), S(60))], cuts);
    }

    [Fact]
    public void The_parts_kept_and_the_length_follow_the_cuts_and_the_speed()
    {
        VideoCut[] cuts = [new(S(2), S(4)), new(S(8), S(30))];
        // The part from 1 s to 10 s: 1–2 and 4–8 kept, relative to 1 s.
        var kept = VideoCuts.Kept(cuts, S(1), S(10));
        Assert.Equal([new VideoCut(S(0), S(1)), new VideoCut(S(3), S(7))], kept);
        Assert.Equal(S(5), VideoCuts.Duration(kept));
        Assert.Equal(S(2.5), new VideoEdit(kept, 2, false).OutputDuration);
        Assert.Equal(S(10), new VideoEdit(kept, 0.5, false).OutputDuration);
        // Cut entirely: nothing left.
        Assert.Empty(VideoCuts.Kept(cuts, S(9), S(20)));
    }

    [Fact]
    public void Playback_jumps_over_a_passage_cut()
    {
        VideoCut[] cuts = [new(S(2), S(4))];
        Assert.Equal(S(4), VideoCuts.SkipFrom(cuts, S(2.5)));
        Assert.Null(VideoCuts.SkipFrom(cuts, S(4)));
        Assert.Null(VideoCuts.SkipFrom(cuts, S(1)));
    }

    [Fact]
    public void Settings_without_cuts_speed_or_silence_are_not_an_edit()
    {
        var plain = new WebExportSettings(S(0), S(10), WebFormat.Mp4H264, WebQuality.Medium, null, SizeTargets.Off);
        Assert.Null(plain.Edit());
        Assert.Equal(S(10), plain.OutputDuration);
        // A cut outside the part changes nothing either.
        Assert.Null((plain with { Cuts = [new(S(20), S(30))] }).Edit());
        var faster = plain with { Speed = 2, Cuts = [new(S(4), S(6))] };
        Assert.Equal(S(4), faster.OutputDuration);
        Assert.True((plain with { Mute = true }).Edit()!.Mute);
    }

    [Fact]
    public void Ffmpeg_trims_joins_and_speeds_up_the_parts()
    {
        var plan = new WebEncodePlan(1280, 720, 30, 0, 96_000, Crf: 23);
        var edit = new VideoEdit([new(S(0), S(1)), new(S(3), S(7.5))], 2, false);
        var args = FfmpegWebArguments.Encode(WebFormat.Mp4H264, plan, new FfmpegEncoderChoice("libx264", "aac"), "in.mp4", "out.mp4",
            S(1), S(10), hasAudio: true, edit: edit);
        // The whole part is read: -t before the input (a slowed down file is longer than it).
        int input = args.IndexOf("-i");
        Assert.Equal("-t", args[input - 2]);
        Assert.Equal("9", args[input - 1]);
        Assert.DoesNotContain("-vf", args);
        var graph = args[args.IndexOf("-filter_complex") + 1];
        Assert.Equal(
            "[0:v]trim=start=0:end=1,setpts=PTS-STARTPTS[v0];[0:a]atrim=start=0:end=1,asetpts=PTS-STARTPTS[a0];"
            + "[0:v]trim=start=3:end=7.5,setpts=PTS-STARTPTS[v1];[0:a]atrim=start=3:end=7.5,asetpts=PTS-STARTPTS[a1];"
            + "[v0][a0][v1][a1]concat=n=2:v=1:a=1[vj][aj];"
            + "[vj]setpts=PTS/2,scale=1280:720:flags=lanczos,setsar=1,fps=30,format=yuv420p[v];[aj]atempo=2[a]", graph);
        Assert.Contains("[v]", args);
        Assert.Contains("[a]", args);
        Assert.Contains("aac", args);
    }

    [Fact]
    public void Without_the_sound_nothing_of_it_is_read()
    {
        var plan = new WebEncodePlan(1280, 720, 30, 0, 96_000, Crf: 23);
        var edit = new VideoEdit([new(S(0), S(10))], 1, Mute: true);
        var args = FfmpegWebArguments.Encode(WebFormat.WebmVp9, plan, new FfmpegEncoderChoice("libvpx-vp9", "libopus"), "in.mp4", "out.webm",
            S(0), S(10), hasAudio: true, edit: edit);
        var graph = args[args.IndexOf("-filter_complex") + 1];
        Assert.DoesNotContain("[0:a]", graph);
        Assert.DoesNotContain("setpts=PTS/", graph);
        Assert.Contains("concat=n=1:v=1:a=0[vj]", graph);
        Assert.Contains("-an", args);
        Assert.DoesNotContain("[a]", args);
    }

    [Fact]
    public void The_export_form_checks_the_edit()
    {
        var formats = WebFormats.All.Select(f => new WebFormatAvailability(f, WebEncoderRoute.System, "")).ToList();
        var form = new WebExportForm(S(60), null, null, FullHd, formats, [new(S(0), S(60))]);
        Assert.False(form.TryRead(out _, out var error));
        Assert.Equal(Snaplume.Core.Loc.T("Player.Web.NothingLeft"), error);

        form = new WebExportForm(S(60), null, null, FullHd, formats, [new(S(0), S(30))]) { HasFfmpeg = false };
        Assert.False(form.TryRead(out _, out error));
        Assert.Equal(Snaplume.Core.Loc.T("Player.Web.EditNeedsFfmpeg"), error);

        form.HasFfmpeg = true;
        form.Speed = 1.5;
        Assert.True(form.TryRead(out var settings, out _));
        Assert.Equal(S(20), settings.OutputDuration);
        // A size aimed at is planned for the 20 s made, not the minute of the video.
        form.TargetId = SizeTargets.Discord;
        form.MegabytesText = "10";
        Assert.True(form.TryRead(out settings, out _));
        var plan = WebVideoExport.Plan(settings, FullHd, out _)!;
        var whole = WebVideoExport.Plan(settings with { Cuts = null, Speed = 1 }, FullHd, out _)!;
        Assert.True(plan.VideoBitrate > whole.VideoBitrate);
    }
}
