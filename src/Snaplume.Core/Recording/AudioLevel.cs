namespace Snaplume.Recording;

/// <summary>Turns a sound level into the position of a meter, as the ear hears it.</summary>
public static class AudioLevel
{
    /// <summary>Quieter than this shows nothing: room noise, a microphone that is on but unused.</summary>
    public const double FloorDecibels = -60;

    /// <summary>0 at <see cref="FloorDecibels"/> and below, 1 at 0 dB (full scale), linear in decibels between.</summary>
    public static double FromDecibels(double decibels) =>
        double.IsNaN(decibels) ? 0 : Math.Clamp((decibels - FloorDecibels) / -FloorDecibels, 0, 1);

    /// <summary>Same from a linear peak (0 to 1, as Windows meters give it).</summary>
    public static double FromAmplitude(double amplitude) =>
        amplitude <= 0 || double.IsNaN(amplitude) ? 0 : FromDecibels(20 * Math.Log10(Math.Min(1, amplitude)));
}
