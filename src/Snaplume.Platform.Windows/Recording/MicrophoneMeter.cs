using System.Runtime.InteropServices;
using Snaplume.Core;
using Snaplume.Recording;

namespace Snaplume.Platform.Windows.Recording;

/// <summary>
/// Peak level of a microphone, read from Windows (the meter of its audio endpoint). The endpoint measures what is
/// captured from it, so the value moves while the recorder captures the microphone.
/// </summary>
internal sealed class MicrophoneMeter : IDisposable
{
    private const int DataFlowCapture = 1;
    private const int RoleConsole = 0;
    private const int ClsctxAll = 0x17;

    private IAudioMeterInformation? _meter;

    private MicrophoneMeter(IAudioMeterInformation meter) => _meter = meter;

    /// <summary>The meter of this microphone (an endpoint id, as ScreenRecorderLib names it), else of the default one.</summary>
    /// <returns>Null when Windows gives none (no microphone, audio service stopped...).</returns>
    public static MicrophoneMeter? TryOpen(string device)
    {
        object? enumerator = null;
        IMMDevice? endpoint = null;
        try
        {
            enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), throwOnError: true)!);
            var devices = (IMMDeviceEnumerator)enumerator!;
            if (string.IsNullOrEmpty(device) || devices.GetDevice(device, out endpoint) != 0 || endpoint == null)
            {
                endpoint = null;
                if (devices.GetDefaultAudioEndpoint(DataFlowCapture, RoleConsole, out endpoint) != 0 || endpoint == null) return null;
            }
            var iid = typeof(IAudioMeterInformation).GUID;
            if (endpoint.Activate(ref iid, ClsctxAll, IntPtr.Zero, out var meter) != 0 || meter is not IAudioMeterInformation information)
                return null;
            return new MicrophoneMeter(information);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Niveau du microphone", ex);
            return null;
        }
        finally
        {
            if (endpoint != null) Marshal.ReleaseComObject(endpoint);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>0 to 1 for the meter of the control bar; null once it failed.</summary>
    public double? Level
    {
        get
        {
            if (_meter == null) return null;
            try
            {
                return _meter.GetPeakValue(out float peak) == 0 ? AudioLevel.FromAmplitude(peak) : 0;
            }
            catch (Exception ex)
            {
                // Microphone unplugged: no more meter for this recording.
                ErrorLog.Write("Niveau du microphone", ex);
                Dispose();
                return null;
            }
        }
    }

    public void Dispose()
    {
        if (_meter != null) Marshal.ReleaseComObject(_meter);
        _meter = null;
    }

    // Each interface declares its methods in vtable order, up to the last one used.

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? endpoint);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? endpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float peak);
    }
}
