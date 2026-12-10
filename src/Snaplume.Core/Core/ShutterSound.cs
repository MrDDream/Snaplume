using System.Buffers.Binary;

namespace Snaplume.Core;

/// <summary>
/// A short camera shutter sound, made once in memory as a WAV file (16-bit mono PCM): two clicks of filtered noise
/// fading fast, 0.15 s in all. Used where the system offers no capture sound of its own (Windows).
/// </summary>
public static class ShutterSound
{
    public const int SampleRate = 44_100;

    private static readonly Lazy<byte[]> Cached = new(Make);

    /// <summary>The WAV file, the same array every time (it must stay alive while it plays).</summary>
    public static byte[] Wave => Cached.Value;

    private static byte[] Make()
    {
        int count = SampleRate * 150 / 1000;
        var samples = new short[count];
        // A fixed seed: the same sound every time.
        var random = new Random(7);
        double low = 0;
        void Click(int start, double volume, double decayMs)
        {
            for (int i = start; i < count; i++)
            {
                double t = (i - start) * 1000.0 / SampleRate;
                double envelope = volume * Math.Exp(-t / decayMs);
                if (envelope < 0.001) break;
                // Noise lightly low-passed: a dry "tick" rather than a hiss.
                low += 0.35 * (random.NextDouble() * 2 - 1 - low);
                samples[i] = (short)Math.Clamp(samples[i] + low * envelope * short.MaxValue, short.MinValue, short.MaxValue);
            }
        }
        Click(0, 0.55, 6);
        Click(SampleRate * 55 / 1000, 0.35, 9);

        var wave = new byte[44 + count * 2];
        var span = wave.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], wave.Length - 8);
        "WAVE"u8.CopyTo(span[8..]);
        "fmt "u8.CopyTo(span[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], count * 2);
        for (int i = 0; i < count; i++) BinaryPrimitives.WriteInt16LittleEndian(span[(44 + i * 2)..], samples[i]);
        return wave;
    }
}
