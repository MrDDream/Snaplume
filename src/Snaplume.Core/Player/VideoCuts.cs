using System.Globalization;
using System.Text;

namespace Snaplume.Player;

/// <summary>A passage taken out of a video in the player (start before end).</summary>
public readonly record struct VideoCut(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Length => End - Start;
}

/// <summary>
/// What an edited export keeps of the part chosen: the passages that are not cut, played at a speed, with or without
/// sound. <see cref="Parts"/> are relative to the start of that part (the time ffmpeg sees after seeking there).
/// </summary>
public sealed record VideoEdit(IReadOnlyList<VideoCut> Parts, double Speed, bool Mute)
{
    /// <summary>Length of the video made: the parts kept, at the speed.</summary>
    public TimeSpan OutputDuration => VideoCuts.Duration(Parts) / Speed;
}

/// <summary>
/// Passages cut in the player, and the export that leaves them out (ffmpeg filter graph): pure functions.
/// </summary>
public static class VideoCuts
{
    /// <summary>The speeds offered by the export.</summary>
    public static readonly double[] Speeds = [0.5, 1, 1.5, 2];

    /// <summary>Passages shorter than this are dropped (a frame or two at most).</summary>
    public static readonly TimeSpan MinLength = TimeSpan.FromMilliseconds(50);

    /// <summary>The passages inside the video, sorted, those that overlap or touch made one, too short ones dropped.</summary>
    public static List<VideoCut> Normalize(IEnumerable<VideoCut> cuts, TimeSpan duration)
    {
        var sorted = cuts
            .Select(c => new VideoCut(Clamp(Min(c.Start, c.End), duration), Clamp(Max(c.Start, c.End), duration)))
            .Where(c => c.Length >= MinLength)
            .OrderBy(c => c.Start)
            .ToList();
        var merged = new List<VideoCut>();
        foreach (var cut in sorted)
        {
            if (merged.Count > 0 && cut.Start <= merged[^1].End)
                merged[^1] = new VideoCut(merged[^1].Start, Max(merged[^1].End, cut.End));
            else
                merged.Add(cut);
        }
        return merged;
    }

    /// <summary>The parts of [<paramref name="start"/>, <paramref name="end"/>] no passage covers, relative to <paramref name="start"/>.</summary>
    public static List<VideoCut> Kept(IReadOnlyList<VideoCut> cuts, TimeSpan start, TimeSpan end)
    {
        var kept = new List<VideoCut>();
        var at = start;
        foreach (var cut in Normalize(cuts, TimeSpan.MaxValue).Where(c => c.End > start && c.Start < end))
        {
            if (cut.Start - at >= MinLength) kept.Add(new VideoCut(at - start, cut.Start - start));
            at = Max(at, cut.End);
        }
        if (end - at >= MinLength) kept.Add(new VideoCut(at - start, end - start));
        return kept;
    }

    public static TimeSpan Duration(IEnumerable<VideoCut> parts) => parts.Aggregate(TimeSpan.Zero, (sum, p) => sum + p.Length);

    /// <summary>Where playback goes from <paramref name="position"/>: the end of the passage it is in, else nowhere.</summary>
    public static TimeSpan? SkipFrom(IReadOnlyList<VideoCut> cuts, TimeSpan position)
    {
        foreach (var cut in cuts)
        {
            if (position >= cut.Start && position < cut.End) return cut.End;
        }
        return null;
    }

    /// <summary>
    /// The filter graph of an edited export: each part trimmed and joined (concat), then the speed (setpts, atempo),
    /// then <paramref name="videoTail"/> (scale, fps, pixel format of the encoder). Its outputs are [v] and, with
    /// <paramref name="sound"/>, [a].
    /// </summary>
    public static string FilterGraph(VideoEdit edit, bool sound, string videoTail)
    {
        var graph = new StringBuilder();
        var joined = new StringBuilder();
        for (int i = 0; i < edit.Parts.Count; i++)
        {
            var (from, to) = (Seconds(edit.Parts[i].Start), Seconds(edit.Parts[i].End));
            graph.Append(CultureInfo.InvariantCulture, $"[0:v]trim=start={from}:end={to},setpts=PTS-STARTPTS[v{i}];");
            joined.Append(CultureInfo.InvariantCulture, $"[v{i}]");
            if (sound)
            {
                graph.Append(CultureInfo.InvariantCulture, $"[0:a]atrim=start={from}:end={to},asetpts=PTS-STARTPTS[a{i}];");
                joined.Append(CultureInfo.InvariantCulture, $"[a{i}]");
            }
        }
        graph.Append(joined);
        graph.Append(CultureInfo.InvariantCulture, $"concat=n={edit.Parts.Count}:v=1:a={(sound ? 1 : 0)}[vj]");
        if (sound) graph.Append("[aj]");
        string speed = edit.Speed.ToString("0.###", CultureInfo.InvariantCulture);
        graph.Append(";[vj]");
        if (edit.Speed != 1) graph.Append(CultureInfo.InvariantCulture, $"setpts=PTS/{speed},");
        graph.Append(videoTail).Append("[v]");
        // atempo takes 0.5 to 2 (and more in recent versions): the speeds offered are within.
        if (sound) graph.Append(edit.Speed != 1 ? $";[aj]atempo={speed}[a]" : ";[aj]anull[a]");
        return graph.ToString();
    }

    private static string Seconds(TimeSpan time) => Math.Max(0, time.TotalSeconds).ToString("0.###", CultureInfo.InvariantCulture);

    private static TimeSpan Clamp(TimeSpan t, TimeSpan duration) => t < TimeSpan.Zero ? TimeSpan.Zero : t > duration ? duration : t;
    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
