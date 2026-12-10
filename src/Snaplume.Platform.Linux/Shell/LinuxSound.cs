using System.Diagnostics;
using Snaplume.Core;
using Snaplume.Platform.Linux.Util;

namespace Snaplume.Platform.Linux.Shell;

/// <summary>
/// The capture sound of the desktop's sound theme: "camera-shutter" through libcanberra (canberra-gtk-play), else the
/// freedesktop sound file through PulseAudio or PipeWire (paplay, pw-play); nothing when none of them is there.
/// </summary>
internal sealed class LinuxSound : ISoundPlayer
{
    private static readonly string[] SoundFiles =
    [
        "/usr/share/sounds/freedesktop/stereo/camera-shutter.oga",
        "/usr/share/sounds/freedesktop/stereo/screen-capture.oga",
    ];

    private readonly Lazy<(string Program, string[] Arguments)?> _command = new(FindCommand);

    public void PlayCaptureSound()
    {
        if (_command.Value is not { } command) return;
        try
        {
            var start = new ProcessStartInfo(command.Program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var argument in command.Arguments) start.ArgumentList.Add(argument);
            var process = Process.Start(start);
            if (process == null) return;
            // Not waited for: the sound plays on its own; the process is released when it ends.
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => process.Dispose();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Son de capture", ex);
        }
    }

    internal static (string Program, string[] Arguments)? FindCommand()
    {
        if (ExternalTools.Find("canberra-gtk-play") is { } canberra)
            return (canberra, ["--id", "camera-shutter", "--description", "Snaplume"]);
        var file = SoundFiles.FirstOrDefault(File.Exists);
        if (file == null) return null;
        if (ExternalTools.Find("paplay") is { } paplay) return (paplay, [file]);
        if (ExternalTools.Find("pw-play") is { } pwPlay) return (pwPlay, [file]);
        return null;
    }
}
