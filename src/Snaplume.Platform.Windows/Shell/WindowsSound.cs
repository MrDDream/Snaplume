using System.Runtime.InteropServices;
using Snaplume.Core;

namespace Snaplume.Platform.Windows.Shell;

/// <summary>The capture sound: <see cref="ShutterSound"/>, played from memory without waiting (PlaySound).</summary>
internal sealed class WindowsSound : ISoundPlayer
{
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;

    /// <summary>Pinned for the life of the process: PlaySound reads it while the sound plays, after the call returns.</summary>
    private static readonly Lazy<GCHandle> Pinned = new(() => GCHandle.Alloc(ShutterSound.Wave, GCHandleType.Pinned));

    public void PlayCaptureSound()
    {
        try
        {
            PlaySound(Pinned.Value.AddrOfPinnedObject(), IntPtr.Zero, SndAsync | SndNoDefault | SndMemory);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Son de capture", ex);
        }
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);
}
