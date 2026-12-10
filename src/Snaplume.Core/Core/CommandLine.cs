using System.Globalization;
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
/// [--interval N] [--count N] [--record region|screen] [--duration N] [--workspace name] [--exit] [--settings] [--window] [image to edit or video to play]
/// </summary>
/// <remarks>When Snaplume is already running, the command line is run by that instance ("--exit" is then ignored).</remarks>
public sealed record CommandLine(bool Tray, CaptureKind? Capture, int DelaySeconds, bool Exit, string? EditPath,
    string? Record, int DurationSeconds, bool Settings, bool Text, string? Workspace, bool Window = false, bool Qr = false, bool Color = false, bool Pin = false,
    int IntervalSeconds = 0, int Count = 0)
{
    /// <summary>
    /// The option at <paramref name="i"/> takes the next argument as its value: always for --capture, --record and
    /// --workspace, only a number for --delay and --duration (else the next argument is read on its own). Shared by
    /// <see cref="Parse"/> and <see cref="WithFullPaths"/>, so that both see the same file paths.
    /// </summary>
    private static bool TakesValue(string[] args, int i) =>
        i + 1 < args.Length && args[i].ToLowerInvariant() switch
        {
            "--capture" or "--record" or "--workspace" => true,
            "--delay" or "--duration" or "--interval" or "--count" => TryParseInt(args[i + 1], out _),
            _ => false,
        };

    public static CommandLine Parse(string[] args)
    {
        bool tray = false, exit = false, settings = false, text = false, window = false, qr = false, color = false, pin = false;
        CaptureKind? capture = null;
        int delay = 0, duration = 0, interval = 0, count = 0;
        string? editPath = null, record = null, workspace = null;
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
        return new CommandLine(tray, capture, delay, exit, editPath, record, duration, settings, text, workspace, window, qr, color, pin, interval, count);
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
        for (int i = 0; i < args.Length; i++)
        {
            var option = args[i].ToLowerInvariant();
            if (option is not ("--capture" or "--record")) continue;
            if (i + 1 >= args.Length) return Loc.T("Cli.Error.MissingValue", option);
            var value = args[++i].ToLowerInvariant();
            var modes = option == "--capture" ? CaptureModes : RecordModes;
            if (!modes.Contains(value)) return Loc.T("Cli.Error.UnknownMode", value, option, string.Join(", ", modes.Where(m => m is not ("scroll" or "colour"))));
        }
        return null;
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
