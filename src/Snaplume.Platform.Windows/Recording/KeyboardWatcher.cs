using System.ComponentModel;
using System.Runtime.InteropServices;
using Snaplume.Core;
using Snaplume.Platform;
using Snaplume.Recording;
using static Snaplume.Platform.Windows.Native.NativeMethods;

namespace Snaplume.Platform.Windows.Recording;

/// <summary>
/// Reports the keys pressed on the whole desktop during a recording (keys shown on screen), with a low-level keyboard
/// hook. It only watches: every key goes on to its window.
/// </summary>
/// <remarks>
/// The hook runs on its own thread with its own message loop, like <see cref="MouseClickHook"/>: Windows drops a hook
/// that answers too slowly, which a busy UI thread would.
/// </remarks>
internal sealed class KeyboardWatcher : IKeystrokeSource
{
    public IDisposable? Watch(Action<KeyInput> key) => KeyboardHook.Start(key);

    private sealed class KeyboardHook : IDisposable
    {
        private const uint MAPVK_VK_TO_CHAR = 2;

        private readonly Action<KeyInput> _key;
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _started = new();
        // Kept referenced: the native hook calls it until it is removed.
        private readonly LowLevelKeyboardProc _proc;
        private IntPtr _hook;
        private uint _threadId;

        private KeyboardHook(Action<KeyInput> key)
        {
            _key = key;
            _proc = OnKey;
            _thread = new Thread(Run) { IsBackground = true, Name = "Snaplume keys shown" };
        }

        public static KeyboardHook? Start(Action<KeyInput> key)
        {
            var hook = new KeyboardHook(key);
            hook._thread.Start();
            hook._started.Wait();
            if (hook._hook != IntPtr.Zero) return hook;
            hook._started.Dispose();
            return null;
        }

        private void Run()
        {
            _threadId = GetCurrentThreadId();
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) ErrorLog.Write("Touches à l'écran", new Win32Exception(Marshal.GetLastPInvokeError()));
            _started.Set();
            if (_hook == IntPtr.Zero) return;

            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0)
            {
            }
            UnhookWindowsHookEx(_hook);
        }

        private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            int message = wParam.ToInt32();
            if (code >= 0 && message is WM_KEYDOWN or WM_SYSKEYDOWN or WM_KEYUP or WM_SYSKEYUP)
            {
                try
                {
                    var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    var key = KeyCodes.FromWindows((int)data.vkCode);
                    if (key != Avalonia.Input.Key.None)
                    {
                        // The character of the key in the layout, without Shift; dead keys have the high bit set.
                        uint character = MapVirtualKey(data.vkCode, MAPVK_VK_TO_CHAR) & 0x7FFFFFFF;
                        string? text = character is >= 0x20 and < 0xD800 ? ((char)character).ToString() : null;
                        _key(new KeyInput(key, message is WM_KEYDOWN or WM_SYSKEYDOWN, text));
                    }
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("Touches à l'écran", ex);
                }
            }
            return CallNextHookEx(_hook, code, wParam, lParam);
        }

        public void Dispose()
        {
            // The thread removes the hook when its loop ends.
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            _thread.Join(TimeSpan.FromSeconds(2));
            _started.Dispose();
        }
    }
}
