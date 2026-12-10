using Snaplume.Core;
using Snaplume.Platform.Linux.Interop;
using Snaplume.Recording;
using static Snaplume.Platform.Linux.Interop.Xlib;

namespace Snaplume.Platform.Linux.X11;

/// <summary>
/// Reports the keys pressed during an X11 recording (keys shown on screen): XInput 2 raw key events tell about every
/// key without grabbing anything, as <see cref="X11ClickHighlighter"/> does for the clicks. The keycode is named by
/// its keysym in the first layout, without Shift.
/// </summary>
internal sealed class X11KeystrokeSource : IKeystrokeSource
{
    public static readonly X11KeystrokeSource Instance = new();

    public IDisposable? Watch(Action<KeyInput> key)
    {
        try
        {
            var display = X11Errors.OpenDisplay();
            return display == IntPtr.Zero ? null : new Watcher(display, key);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            ErrorLog.Write("Touches à l'écran", ex);
            return null;
        }
    }

    private sealed unsafe class Watcher : IDisposable
    {
        private readonly Action<KeyInput> _key;
        private readonly Thread _thread;
        private volatile bool _stopping;
        private IntPtr _display;

        public Watcher(IntPtr display, Action<KeyInput> key)
        {
            _display = display;
            _key = key;
            _thread = new Thread(Run) { IsBackground = true, Name = "Snaplume keys shown" };
            _thread.Start();
        }

        private void Run()
        {
            try
            {
                var d = _display;
                var root = XDefaultRootWindow(d);
                if (XQueryExtension(d, "XInputExtension", out int xiOpcode, out _, out _) == 0) return;
                int major = 2, minor = 2;
                if (XIQueryVersion(d, ref major, ref minor) != 0) return;
                var maskBytes = stackalloc byte[4];
                new Span<byte>(maskBytes, 4).Clear();
                maskBytes[XI_RawKeyPress >> 3] |= (byte)(1 << (XI_RawKeyPress & 7));
                maskBytes[XI_RawKeyRelease >> 3] |= (byte)(1 << (XI_RawKeyRelease & 7));
                var mask = new XIEventMask { DeviceId = XIAllMasterDevices, MaskLength = 4, Mask = maskBytes };
                XISelectEvents(d, root, &mask, 1);
                XFlush(d);

                var xevent = stackalloc byte[XEventSize];
                var pollFd = new LibC.PollFd { Fd = XConnectionNumber(d), Events = LibC.POLLIN };
                while (!_stopping)
                {
                    while (XPending(d) > 0)
                    {
                        XNextEvent(d, xevent);
                        if (*(int*)(xevent + XOffsets.EventType) != GenericEvent || *(int*)(xevent + XOffsets.CookieExtension) != xiOpcode)
                            continue;
                        if (XGetEventData(d, xevent) == 0) continue;
                        try
                        {
                            int type = *(int*)(xevent + XOffsets.CookieEvType);
                            if (type is not (XI_RawKeyPress or XI_RawKeyRelease)) continue;
                            var raw = *(byte**)(xevent + XOffsets.CookieData);
                            int keycode = *(int*)(raw + XOffsets.RawDetail);
                            if (keycode is < 8 or > 255) continue;
                            uint keysym = (uint)XkbKeycodeToKeysym(d, (byte)keycode, 0, 0);
                            var key = KeyCodes.FromKeysym(keysym);
                            if (key == Avalonia.Input.Key.None) continue;
                            Report(new KeyInput(key, type == XI_RawKeyPress, KeyCodes.TextOfKeysym(keysym)));
                        }
                        finally
                        {
                            XFreeEventData(d, xevent);
                        }
                    }
                    LibC.poll(&pollFd, 1, 100);
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Touches à l'écran", ex);
            }
        }

        private void Report(KeyInput input)
        {
            try
            {
                _key(input);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Touches à l'écran", ex);
            }
        }

        public void Dispose()
        {
            _stopping = true;
            _thread.Join(1000);
            if (_display != IntPtr.Zero)
            {
                X11Errors.CloseDisplay(_display);
                _display = IntPtr.Zero;
            }
        }
    }
}
