using System.Globalization;
using Snaplume.Capturing;
using Snaplume.Imaging;

namespace Snaplume.Core;

public enum CaptureKind
{
    /// <summary>Interactive: drag an area or click a window / control.</summary>
    Region,
    /// <summary>Monitor under the mouse cursor.</summary>
    Screen,
    /// <summary>All monitors.</summary>
    AllScreens,
    ActiveWindow,
    /// <summary>Same area as the previous region capture.</summary>
    RepeatLast,
    /// <summary>Interactive selection, then the area is scrolled and stitched into one tall image.</summary>
    Scrolling,
}

/// <summary>
/// Command line: [--tray] [--capture region|screen|all|window|repeat|scrolling|text|qr|color|pin] [--delay N]
/// [--interval N] [--count N] [--record region|screen] [--duration N] [--workspace name] [--exit] [--settings] [--window]
/// [--output file|folder] [--clipboard] [--region x,y,w,h] [--format png|jpeg|webp] [image to edit or video to play]
/// </summary>
/// <remarks>When Snaplume is already running, the command line is run by that instance ("--exit" is then ignored).</remarks>
public sealed record CommandLine(bool Tray, CaptureKind? Capture, int DelaySeconds, bool Exit, string? EditPath,
    string? Record, int DurationSeconds, bool Settings, bool Text, string? Workspace, bool Window = false, bool Qr = false, bool Color = false, bool Pin = false,
    int IntervalSeconds = 0, int Count = 0, string? Output = null, bool Clipboard = false, PixelRect? Region = null, string? Format = null)
{
    /// <summary>Where and how a capture of the command line is kept (<c>--output</c>, <c>--format</c>, <c>--clipboard</c>).</summary>
    public CaptureTarget? Target => Output == null && Format == null && !Clipboard ? null : CaptureTarget.Resolve(Output, Format, Clipboard);

    /// <summary>
    /// The option at <paramref name="i"/> takes the next argument as its value: always for --capture, --record and
    /// --workspace, only a number for --delay and --duration (else the next argument is read on its own). Shared by
    /// <see cref="Parse"/> and <see cref="WithFullPaths"/>, so that both see the same file paths.
    /// </summary>
    private static bool TakesValue(string[] args, int i) =>
        i + 1 < args.Length && args[i].ToLowerInvariant() switch
        {
            "--capture" or "--record" or "--workspace" or "--output" or "--format" or "--region" => true,
            "--delay" or "--duration" or "--interval" or "--count" => TryParseInt(args[i + 1], out _),
            _ => false,
        };

    public static CommandLine Parse(string[] args)
    {
        bool tray = false, exit = false, settings = false, text = false, window = false, qr = false, color = false, pin = false;
        CaptureKind? capture = null;
        int delay = 0, duration = 0, interval = 0, count = 0;
        string? editPath = null, record = null, workspace = null, output = null, format = null;
        bool clipboard = false;
        PixelRect? region = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--tray": tray = true; break;
                case "--exit": exit = true; break;
                case "--delay" when TakesValue(args, i):
                    TryParseInt(args[++i], out var d);
                    delay = Math.Clamp(d, 0, 60);
                    break;
                case "--capture" when TakesValue(args, i):
                    var kind = args[++i].ToLowerInvariant();
                    switch (kind)
                    {
                        case "text": text = true; break;
                        case "qr": qr = true; break;
                        case "color" or "colour": color = true; break;
                        case "pin": pin = true; break;
                        case "scrolling" or "scroll": capture = CaptureKind.Scrolling; break;
                        case "region": capture = CaptureKind.Region; break;
                        case "screen": capture = CaptureKind.Screen; break;
                        case "all": capture = CaptureKind.AllScreens; break;
                        case "window": capture = CaptureKind.ActiveWindow; break;
                        case "repeat": capture = CaptureKind.RepeatLast; break;
                        default: ErrorLog.Write("Ligne de commande", $"--capture {kind} : mode inconnu, ignoré"); break;
                    }
                    break;
                case "--record" when TakesValue(args, i):
                    var area = args[++i].ToLowerInvariant();
                    if (area is "screen" or "region") record = area;
                    else ErrorLog.Write("Ligne de commande", $"--record {area} : mode inconnu, ignoré");
                    break;
                case "--duration" when TakesValue(args, i):
                    TryParseInt(args[++i], out var s);
                    duration = Math.Clamp(s, 1, 24 * 3600);
                    break;
                case "--interval" when TakesValue(args, i):
                    TryParseInt(args[++i], out var every);
                    interval = Math.Clamp(every, IntervalSeries.MinInterval, IntervalSeries.MaxInterval);
                    break;
                case "--count" when TakesValue(args, i):
                    TryParseInt(args[++i], out var times);
                    count = Math.Clamp(times, IntervalSeries.MinCount, IntervalSeries.MaxCount);
                    break;
                case "--workspace" when TakesValue(args, i):
                    workspace = args[++i].Trim();
                    break;
                case "--output" when TakesValue(args, i):
                    output = FullPathOrNull(args[++i]);
                    break;
                case "--format" when TakesValue(args, i):
                    format = CaptureTarget.FormatOf(args[++i]);
                    break;
                case "--region" when TakesValue(args, i):
                    region = ParseRegion(args[++i]);
                    // A given area is a region capture, chosen without the selection.
                    if (region != null) capture ??= CaptureKind.Region;
                    break;
                case "--clipboard": clipboard = true; break;
                case "--settings": settings = true; break;
                case "--window": window = true; break;
                case "--restarted": break;
                // Answered before the application starts (Program.Main): nothing to do, nothing to log.
                case "-h" or "--help" or "/?" or "-?" or "-v" or "--version": break;
                default:
                    if (File.Exists(args[i]) && ImageIO.IsCapture(args[i])) editPath = Path.GetFullPath(args[i]);
                    else ErrorLog.Write("Ligne de commande", $"{args[i]} : argument ignoré");
                    break;
            }
        }
        return new CommandLine(tray, capture, delay, exit, editPath, record, duration, settings, text, workspace, window, qr, color, pin, interval, count,
            output, clipboard, region, format);
    }

    private static readonly string[] CaptureModes =
        ["region", "screen", "all", "window", "repeat", "scrolling", "scroll", "text", "qr", "color", "colour", "pin"];

    private static readonly string[] RecordModes = ["region", "screen"];

    /// <summary>
    /// What is wrong with the command line, in the active language: an unknown --capture or --record mode; null when it
    /// can be run. Checked before starting (exit code 2), rather than doing something else than asked.
    /// </summary>
    public static string? Error(string[] args)
    {
        string? capture = null, output = null, format = null;
        bool region = false, clipboard = false, interval = false;
        for (int i = 0; i < args.Length; i++)
        {
            var option = args[i].ToLowerInvariant();
            if (option == "--clipboard") clipboard = true;
            if (option == "--interval") interval = true;
            if (option is not ("--capture" or "--record" or "--output" or "--format" or "--region")) continue;
            if (i + 1 >= args.Length) return Loc.T("Cli.Error.MissingValue", option);
            var raw = args[++i];
            var value = raw.ToLowerInvariant();
            switch (option)
            {
                case "--output":
                    if (raw.Trim().Length == 0 || FullPathOrNull(raw) == null) return Loc.T("Cli.Error.BadOutput", raw);
                    output = raw;
                    continue;
                case "--format":
                    if (CaptureTarget.FormatOf(value) is not { } known) return Loc.T("Cli.Error.UnknownFormat", raw, "png, jpeg, webp");
                    format = known;
                    continue;
                case "--region":
                    if (ParseRegion(value) == null) return Loc.T("Cli.Error.BadRegion", raw);
                    region = true;
                    continue;
            }
            var modes = option == "--capture" ? CaptureModes : RecordModes;
            if (!modes.Contains(value)) return Loc.T("Cli.Error.UnknownMode", value, option, string.Join(", ", modes.Where(m => m is not ("scroll" or "colour"))));
            if (option == "--capture") capture = value;
        }
        bool saving = output != null || format != null || clipboard || region;
        if (!saving) return null;
        if (interval) return Loc.T("Cli.Error.NotWithInterval");
        // Only the captures that make an image: not text, QR codes, colors or pins.
        if (capture is not (null or "region" or "screen" or "all" or "window" or "repeat" or "scrolling" or "scroll") || (capture == null && !region))
            return Loc.T("Cli.Error.NeedsCapture");
        if (region && capture is not (null or "region")) return Loc.T("Cli.Error.RegionNeedsRegion");
        if (clipboard && output != null) return Loc.T("Cli.Error.ClipboardAndOutput");
        if (output != null && format != null && CaptureTarget.FormatOf(Path.GetExtension(output).TrimStart('.')) is { } typed && typed != format)
            return Loc.T("Cli.Error.FormatMismatch", Path.GetFileName(output), format);
        return null;
    }

    /// <summary>"x,y,w,h" in physical pixels of the desktop (x and y may be negative, the size at least 1).</summary>
    public static PixelRect? ParseRegion(string text)
    {
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4) return null;
        var values = new int[4];
        for (int i = 0; i < 4; i++)
            if (!TryParseInt(parts[i], out values[i])) return null;
        if (values[2] is < 1 or > 100_000 || values[3] is < 1 or > 100_000 || Math.Abs(values[0]) > 100_000 || Math.Abs(values[1]) > 100_000)
            return null;
        return new PixelRect(values[0], values[1], values[2], values[3]);
    }

    private static string? FullPathOrNull(string path)
    {
        try
        {
            return path.Trim().Length == 0 ? null : Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Asks for the list of options (-h, --help, /?, -?).</summary>
    public static bool WantsHelp(string[] args) =>
        args.Any(a => a.ToLowerInvariant() is "-h" or "--help" or "/?" or "-?");

    /// <summary>Asks for the version number (-v, --version).</summary>
    public static bool WantsVersion(string[] args) =>
        args.Any(a => a.ToLowerInvariant() is "-v" or "--version");

    /// <summary>The options, one per line with their description in the active language (--help).</summary>
    public static string HelpText(string version)
    {
        (string Option, string Key)[] options =
        [
            ("--capture region|screen|all|window|repeat", "Cli.Capture"),
            ("--capture scrolling|text|qr|color|pin", "Cli.CaptureMore"),
            ("--delay N", "Cli.Delay"),
            ("--interval N", "Cli.Interval"),
            ("--count N", "Cli.Count"),
            ("--record region|screen", "Cli.Record"),
            ("--duration N", "Cli.Duration"),
            ("--region X,Y,W,H", "Cli.Region"),
            ("--output FILE|FOLDER", "Cli.Output"),
            ("--format png|jpeg|webp", "Cli.Format"),
            ("--clipboard", "Cli.Clipboard"),
            ("--workspace NAME", "Cli.Workspace"),
            ("--tray", "Cli.Tray"),
            ("--window", "Cli.Window"),
            ("--settings", "Cli.Settings"),
            ("--exit", "Cli.Exit"),
            ("FILE", "Cli.File"),
            ("-h, --help", "Cli.Help"),
            ("-v, --version", "Cli.Version"),
        ];
        int width = options.Max(o => o.Option.Length) + 2;
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Snaplume {version}");
        text.AppendLine(Loc.T("Cli.Usage", "snaplume [options] [FILE]"));
        text.AppendLine();
        foreach (var (option, key) in options) text.AppendLine("  " + option.PadRight(width) + Loc.T(key));
        text.AppendLine();
        text.Append(Loc.T("Cli.Running"));
        return text.ToString();
    }

    /// <summary>The arguments with file paths made absolute, for the instance already running (other current folder).</summary>
    public static string[] WithFullPaths(string[] args)
    {
        var result = (string[])args.Clone();
        for (int i = 0; i < result.Length; i++)
        {
            if (TakesValue(result, i))
            {
                // The folder or file of the capture, from the folder the command was typed in.
                if (result[i].Equals("--output", StringComparison.OrdinalIgnoreCase) && FullPathOrNull(result[i + 1]) is { } full) result[i + 1] = full;
                i++;
                continue;
            }
            if (result[i].StartsWith("--", StringComparison.Ordinal)) continue;
            try
            {
                result[i] = Path.GetFullPath(result[i]);
            }
            catch (Exception)
            {
                // Not a path: sent as is, the running instance ignores it.
            }
        }
        return result;
    }

    private static bool TryParseInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
