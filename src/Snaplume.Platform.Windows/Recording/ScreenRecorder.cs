using System.Diagnostics;
using ScreenRecorderLib;
using Snaplume.Capturing;
using Snaplume.Core;
using Snaplume.Platform.Windows.Capturing;
using Snaplume.Platform.Windows.Video;
using Snaplume.Recording;

namespace Snaplume.Platform.Windows.Recording;

/// <summary>Screen recording to MP4 (H.264 or HEVC, and AAC) with ScreenRecorderLib / Media Foundation.</summary>
public sealed class ScreenRecorderFactory : IScreenRecorderFactory
{
    public IReadOnlyList<WebcamInfo> Webcams()
    {
        try
        {
            return Recorder.GetSystemVideoCaptureDevices()
                .Select(c => new WebcamInfo(c.DeviceName, string.IsNullOrWhiteSpace(c.FriendlyName) ? c.DeviceName : c.FriendlyName))
                .ToList();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des webcams", ex);
            return Array.Empty<WebcamInfo>();
        }
    }

    public IReadOnlyList<AudioDeviceInfo> Microphones()
    {
        try
        {
            return Recorder.GetSystemAudioCaptureDevices()
                .Where(d => !string.IsNullOrEmpty(d.DeviceName))
                .Select(d => new AudioDeviceInfo(d.DeviceName, string.IsNullOrWhiteSpace(d.FriendlyName) ? d.DeviceName : d.FriendlyName))
                .ToList();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des microphones", ex);
            return Array.Empty<AudioDeviceInfo>();
        }
    }

    /// <summary>
    /// H.264 always; HEVC when Media Foundation has an HEVC encoder (graphics card, or the "HEVC Video Extensions").
    /// One that is registered but does not work makes the recording start again in H.264 (<see cref="ScreenRecording.Codec"/>).
    /// </summary>
    public bool CanRecord(VideoCodec codec) => codec == VideoCodec.H264 || (codec == VideoCodec.Hevc && HevcEncoders.Available);

    public Task<IScreenRecording> StartAsync(RecordingOptions options, string outputPath, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        var recording = new ScreenRecording(options, outputPath);
        try
        {
            recording.Start();
        }
        catch
        {
            recording.Dispose();
            throw;
        }
        return Task.FromResult<IScreenRecording>(recording);
    }
}

/// <summary>
/// One recording. When the webcam cannot be opened (busy in another application, unplugged), the recording starts
/// again without it rather than being lost, and <see cref="WebcamDropped"/> becomes true. Likewise an HEVC encoder that
/// does not start gives way to H.264 (<see cref="Codec"/>).
/// </summary>
/// <remarks>
/// Zoom on clicks: the output frame size is fixed (the size of the area, or the smaller one of a quality preset), and the source rectangle is changed
/// while recording (dynamic options of ScreenRecorderLib), so the part of the screen around a click fills the video.
/// </remarks>
internal sealed class ScreenRecording : IScreenRecording
{
    /// <summary>
    /// A failure this soon after the start, with the webcam, is taken for a camera that could not
    /// be opened (busy, unplugged): the recording starts again without it. In HEVC, for an encoder that does not
    /// work: the recording starts again in H.264.
    /// </summary>
    private static readonly TimeSpan WebcamStartupWindow = TimeSpan.FromSeconds(4);

    private readonly object _lock = new();
    private readonly RecordingOptions _options;
    private readonly string _outputPath;
    private readonly Stopwatch _sinceStart = new();
    private Recorder? _recorder;
    /// <summary>The recorded part of the desktop, relative to the monitors the recorder captures (its source rectangle).</summary>
    private PixelRect _crop;
    /// <summary>Top-left corner of the monitors the recorder captures, absolute: <see cref="_crop"/> is relative to it.</summary>
    private (int X, int Y) _cropOrigin;
    private ClickZoomDriver? _zoom;
    private MouseClickHook? _clicks;
    /// <summary>The current recorder inlays the webcam.</summary>
    private bool _webcamActive;
    /// <summary>The picture format of the current recorder: HEVC as asked, or H.264 once HEVC failed.</summary>
    private VideoCodec _codec;
    private bool _stopping;
    private bool _disposed;
    /// <summary>Opened on the first reading of <see cref="MicrophoneLevel"/> (the UI thread).</summary>
    private MicrophoneMeter? _meter;
    private bool _meterOpened;

    public ScreenRecording(RecordingOptions options, string outputPath)
    {
        _options = options;
        _outputPath = outputPath;
        _codec = options.Encoding?.Codec ?? VideoCodec.H264;
    }

    private Action? _completed;
    private Action<string>? _failed;
    /// <summary>How the recording ended (null: still running, "": completed, else the error).</summary>
    private string? _outcome;

    /// <summary>A handler added after the end (the caller subscribes once StartAsync returned) is called at once.</summary>
    public event Action? Completed
    {
        add
        {
            bool now;
            lock (_lock)
            {
                _completed += value;
                now = _outcome == "";
            }
            if (now) value?.Invoke();
        }
        remove
        {
            lock (_lock) _completed -= value;
        }
    }

    /// <inheritdoc cref="Completed"/>
    public event Action<string>? Failed
    {
        add
        {
            string? error;
            lock (_lock)
            {
                _failed += value;
                error = _outcome is { Length: > 0 } outcome ? outcome : null;
            }
            if (error != null) value?.Invoke(error);
        }
        remove
        {
            lock (_lock) _failed -= value;
        }
    }

    public bool WebcamDropped { get; private set; }
    public bool CanPause => true;

    public double? MicrophoneLevel
    {
        get
        {
            if (!_options.Microphone) return null;
            lock (_lock)
            {
                if (_stopping || _disposed) return null;
            }
            if (!_meterOpened)
            {
                _meterOpened = true;
                _meter = MicrophoneMeter.TryOpen(_options.MicrophoneDevice);
            }
            return _meter?.Level;
        }
    }

    public VideoCodec Codec
    {
        get
        {
            lock (_lock) return _codec;
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            try
            {
                StartWithOrWithoutWebcam();
            }
            catch (Exception ex) when (_codec == VideoCodec.Hevc)
            {
                // No usable HEVC encoder after all: H.264, converted afterwards (see RecordingPlanner.AfterRecording).
                ErrorLog.Write("Enregistrement en HEVC", ex);
                DropRecorder();
                _codec = VideoCodec.H264;
                StartWithOrWithoutWebcam();
            }
        }
        if (_options.ClickZoom) StartClickZoom();
    }

    /// <summary>Starts with the webcam, or without it when it cannot be opened. Called under the lock.</summary>
    private void StartWithOrWithoutWebcam()
    {
        try
        {
            StartRecorder(_options.Webcam);
        }
        catch (Exception ex) when (_webcamActive)
        {
            // The camera could not be opened: record without it.
            ErrorLog.Write("Webcam", ex);
            DropRecorder();
            WebcamDropped = true;
            StartRecorder(null);
        }
    }

    /// <summary>Watches the clicks and moves the source rectangle; without the hook, the video is recorded without zoom.</summary>
    private void StartClickZoom()
    {
        PixelRect area;
        lock (_lock)
        {
            // The area as the recorder sees it, back in absolute coordinates for the clicks.
            area = _crop.Offset(_cropOrigin.X, _cropOrigin.Y);
        }
        if (area.Width < 4 || area.Height < 4) return;
        var zoom = new ClickZoomDriver(area, ApplyZoom);
        var clicks = MouseClickHook.Start(zoom.OnClick);
        if (clicks == null)
        {
            zoom.Dispose();
            return;
        }
        lock (_lock)
        {
            _zoom = zoom;
            _clicks = clicks;
        }
    }

    /// <summary>
    /// Records the part of the area given by the zoom (relative to the area); called on the zoom's timer thread.
    /// False while the recorder cannot take it (paused, being replaced): the zoom tries again.
    /// </summary>
    private bool ApplyZoom(PixelRect view)
    {
        lock (_lock)
        {
            if (_recorder is not { Status: RecorderStatus.Recording } recorder || _stopping) return false;
            var source = new ScreenRect(_crop.X + view.X, _crop.Y + view.Y, view.Width, view.Height);
            if (!recorder.GetDynamicOptionsBuilder().SetDynamicOutputOptions(new DynamicOutputOptions { SourceRect = source }).Apply())
                throw new InvalidOperationException("ScreenRecorderLib refused the new source rectangle");
            return true;
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (_recorder?.Status == RecorderStatus.Recording) _recorder.Pause();
            if (_zoom != null) _zoom.Paused = true;
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (_recorder?.Status == RecorderStatus.Paused) _recorder.Resume();
            if (_zoom != null) _zoom.Paused = false;
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (_stopping || _outcome != null) return;
            _stopping = true;
            // Null while the webcam is being dropped: the new recorder is stopped as soon as it starts.
            _recorder?.Stop();
        }
    }

    public void Dispose()
    {
        Recorder? recorder;
        MouseClickHook? clicks;
        ClickZoomDriver? zoom;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            recorder = _recorder;
            _recorder = null;
            (clicks, _clicks) = (_clicks, null);
            (zoom, _zoom) = (_zoom, null);
        }
        // Outside the lock: disposing may wait for the library's thread, which may be waiting for the lock in a callback;
        // the zoom waits for a view being applied, which takes the lock too.
        clicks?.Dispose();
        zoom?.Dispose();
        recorder?.Dispose();
        _meter?.Dispose();
        _meter = null;
    }

    /// <summary>Creates the recorder and starts writing the file. Called under the lock.</summary>
    private void StartRecorder(WebcamOptions? webcam)
    {
        var (options, crop, origin) = BuildOptions(_options, _codec);
        _crop = crop;
        _cropOrigin = origin;
        _webcamActive = webcam != null && AddWebcamOverlay(options, webcam);
        var recorder = Recorder.CreateRecorder(options);
        // Events of a recorder already replaced (webcam dropped) are ignored.
        recorder.OnRecordingComplete += (_, _) => OnComplete(recorder);
        recorder.OnRecordingFailed += (_, e) => OnFailed(recorder, e.Error);
        _recorder = recorder;
        _sinceStart.Restart();
        recorder.Record(_outputPath);
    }

    private void OnComplete(Recorder recorder)
    {
        Action? handlers;
        lock (_lock)
        {
            if (_recorder != recorder || _outcome != null) return;
            _outcome = "";
            handlers = _completed;
        }
        handlers?.Invoke();
    }

    private void OnFailed(Recorder recorder, string error)
    {
        lock (_lock)
        {
            if (_recorder != recorder || _outcome != null) return;
            if ((_codec == VideoCodec.Hevc || _webcamActive) && !_stopping && !_disposed && _sinceStart.Elapsed <= WebcamStartupWindow)
            {
                // HEVC first (the webcam may well work in H.264), then the webcam. Not from the library's own callback
                // thread: disposing the recorder there could wait for itself.
                bool hevc = _codec == VideoCodec.Hevc;
                _ = Task.Run(() => Restart(recorder, error, hevc));
                return;
            }
        }
        Fail(error);
    }

    /// <summary>Ends the recording with an error, once.</summary>
    private void Fail(string error)
    {
        if (string.IsNullOrEmpty(error)) error = "Unknown recording error";
        Action<string>? handlers;
        lock (_lock)
        {
            if (_outcome != null) return;
            _outcome = error;
            handlers = _failed;
        }
        handlers?.Invoke(error);
    }

    /// <summary>
    /// The recording failed right after starting: in HEVC, the encoder does not work on this PC, it starts again in
    /// H.264; with the webcam (camera busy in another application, or unplugged), it starts again without it, rather
    /// than losing the recording.
    /// </summary>
    private void Restart(Recorder failed, string error, bool hevc)
    {
        WebcamOptions? webcam;
        lock (_lock)
        {
            if (_recorder != failed || _outcome != null || _disposed) return;
            _recorder = null;
            if (hevc)
            {
                _codec = VideoCodec.H264;
                webcam = _webcamActive ? _options.Webcam : null;
            }
            else
            {
                webcam = null;
                WebcamDropped = true;
            }
            _webcamActive = false;
        }
        ErrorLog.Write(hevc ? "Enregistrement en HEVC" : "Webcam", error);
        // Outside the lock, like in Dispose.
        failed.Dispose();
        DeleteOutput();

        string? failure = null;
        lock (_lock)
        {
            if (_outcome != null || _disposed) return;
            try
            {
                StartRecorder(webcam);
                // Stop() was called while the recorder was being replaced.
                if (_stopping) _recorder?.Stop();
            }
            catch (Exception ex)
            {
                ErrorLog.Write(hevc ? "Enregistrement vidéo en H.264" : "Enregistrement vidéo sans webcam", ex);
                failure = ex.Message;
            }
        }
        if (failure != null) Fail(failure);
    }

    /// <summary>Frees the current recorder and deletes what it wrote (at the start, before any callback can run).</summary>
    private void DropRecorder()
    {
        var recorder = _recorder;
        _recorder = null;
        _webcamActive = false;
        recorder?.Dispose();
        DeleteOutput();
    }

    private void DeleteOutput()
    {
        try
        {
            File.Delete(_outputPath);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Suppression de la vidéo temporaire", ex);
        }
    }

    /// <summary>
    /// Adds the webcam picture-in-picture to the options. False when the chosen camera is not connected (the
    /// recording goes on without it).
    /// </summary>
    private bool AddWebcamOverlay(RecorderOptions options, WebcamOptions webcam)
    {
        RecordableCamera? camera = null;
        try
        {
            var cameras = Recorder.GetSystemVideoCaptureDevices();
            camera = string.IsNullOrEmpty(webcam.Device)
                ? cameras.FirstOrDefault()
                : cameras.FirstOrDefault(c => string.Equals(c.DeviceName, webcam.Device, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Liste des webcams", ex);
        }
        if (camera == null)
        {
            ErrorLog.Write("Webcam", $"Caméra introuvable : {webcam.Device}");
            WebcamDropped = true;
            return false;
        }

        var area = _options.Area;
        // Size relative to the recorded area (the output frame), height from the camera's ratio.
        int width = Math.Max(64, area.Width * Math.Clamp(webcam.SizePercent, 5, 100) / 100);
        int margin = Math.Max(8, Math.Min(area.Width, area.Height) / 40);
        var anchor = webcam.Corner switch
        {
            "TopLeft" => Anchor.TopLeft,
            "TopRight" => Anchor.TopRight,
            "BottomLeft" => Anchor.BottomLeft,
            _ => Anchor.BottomRight,
        };
        options.OverlayOptions = new OverLayOptions
        {
            Overlays = new List<RecordingOverlayBase>
            {
                new VideoCaptureOverlay(camera.DeviceName)
                {
                    AnchorPoint = anchor,
                    Offset = new ScreenSize(margin, margin), // from the anchored corner, inwards
                    Size = new ScreenSize(width, 0), // 0: height follows the camera's aspect ratio
                    Stretch = StretchMode.Uniform,
                },
            },
        };
        return true;
    }

    /// <returns>
    /// The options, the source rectangle (relative to the captured monitors) and the top-left corner of those monitors.
    /// </returns>
    private static (RecorderOptions Options, PixelRect Crop, (int X, int Y) Origin) BuildOptions(RecordingOptions settings, VideoCodec codec)
    {
        // H.264 needs even dimensions.
        var area = settings.Area with { Width = Math.Max(2, settings.Area.Width & ~1), Height = Math.Max(2, settings.Area.Height & ~1) };

        // Record only the monitors covered by the area; the library lays them out like the desktop.
        var displays = Recorder.GetDisplays();
        var sources = new List<RecordingSourceBase>();
        PixelRect? covered = null;
        foreach (var monitor in ScreenCapture.EnumerateMonitors())
        {
            if (monitor.Bounds.Intersect(area).IsEmpty) continue;
            var display = displays.FirstOrDefault(d => string.Equals(d.DeviceName, monitor.Name, StringComparison.OrdinalIgnoreCase));
            if (display == null) continue;
            sources.Add(new DisplayRecordingSource(display.DeviceName));
            covered = covered is PixelRect c ? c.Union(monitor.Bounds) : monitor.Bounds;
        }
        if (covered is not PixelRect origin)
        {
            var monitors = ScreenCapture.EnumerateMonitors();
            origin = (monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0]).Bounds;
            sources.Add(DisplayRecordingSource.MainMonitor);
        }
        var crop = area.Intersect(origin).Offset(-origin.X, -origin.Y);
        crop = crop with { Width = crop.Width & ~1, Height = crop.Height & ~1 };

        var audioSources = new List<AudioSourceBase>();
        if (settings.SystemAudio && LoopbackAudioSource.Default is { } speakers) audioSources.Add(speakers);
        if (settings.Microphone && Microphone(settings.MicrophoneDevice) is { } microphone) audioSources.Add(microphone);

        var output = new OutputOptions
        {
            RecorderMode = RecorderMode.Video,
            SourceRect = new ScreenRect(crop.X, crop.Y, crop.Width, crop.Height),
        };
        var encoding = settings.Encoding ?? RecordingEncoding.Default;
        var (outputWidth, outputHeight) = encoding.OutputSize(crop.Width, crop.Height);
        if (settings.ClickZoom || outputWidth != crop.Width || outputHeight != crop.Height)
        {
            // A smaller source rectangle (zoomed in) is scaled to this size: the video keeps its size. A quality preset
            // may make it smaller than the area (same shape).
            output.OutputFrameSize = new ScreenSize(outputWidth, outputHeight);
            output.Stretch = StretchMode.Fill;
        }

        var options = new RecorderOptions
        {
            SourceOptions = new SourceOptions(),
            OutputOptions = output,
            AudioOptions = new AudioOptions
            {
                IsAudioEnabled = audioSources.Count > 0,
                AudioSources = audioSources,
            },
            MouseOptions = new MouseOptions
            {
                IsMousePointerEnabled = settings.ShowCursor,
                IsMouseClicksDetected = settings.ShowClicks,
            },
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Encoder = codec == VideoCodec.Hevc
                    ? new H265VideoEncoder { BitrateMode = H265BitrateControlMode.Quality, EncoderProfile = H265Profile.Main }
                    : new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High },
                Quality = Math.Clamp(encoding.Quality, 1, 100),
                Framerate = Math.Clamp(settings.Framerate, 5, 60),
                IsFixedFramerate = true, // constant frame rate: plays and edits everywhere
                IsHardwareEncodingEnabled = true,
                IsMp4FastStartEnabled = true,
            },
        };
        options.SourceOptions.RecordingSources.AddRange(sources);
        return (options, crop, (origin.X, origin.Y));
    }

    /// <summary>The chosen microphone when it is connected, else the system's default one (null if there is none).</summary>
    private static CaptureAudioSource? Microphone(string device)
    {
        if (!string.IsNullOrEmpty(device))
        {
            try
            {
                if (Recorder.GetSystemAudioCaptureDevices().Any(d => string.Equals(d.DeviceName, device, StringComparison.OrdinalIgnoreCase)))
                    return new CaptureAudioSource(device);
                ErrorLog.Write("Microphone", $"Microphone introuvable, celui par défaut est utilisé : {device}");
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Liste des microphones", ex);
            }
        }
        return CaptureAudioSource.Default;
    }
}
