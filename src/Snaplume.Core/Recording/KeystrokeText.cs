using System.Globalization;
using Avalonia.Input;
using Snaplume.Core;
using Snaplume.Platform;

namespace Snaplume.Recording;

/// <summary>Which keys a recording shows on screen (<see cref="AppSettings.VideoKeystrokes"/>).</summary>
public enum KeystrokeMode
{
    Off,
    /// <summary>Combinations with Ctrl, Alt or Win, Escape, Enter and the function keys: never what is typed.</summary>
    Shortcuts,
    /// <summary>Every key, typed text included (a password typed while recording would be seen).</summary>
    All,
}

public static class KeystrokeModes
{
    /// <summary>Stored values of <see cref="AppSettings.VideoKeystrokes"/>, in the order of <see cref="KeystrokeMode"/>.</summary>
    public static readonly string[] Ids = { "off", "shortcuts", "all" };

    public static KeystrokeMode Parse(string? id) => Array.FindIndex(Ids, i => string.Equals(i, id, StringComparison.OrdinalIgnoreCase)) switch
    {
        0 => KeystrokeMode.Off,
        2 => KeystrokeMode.All,
        _ => KeystrokeMode.Shortcuts,
    };

    public static string Id(KeystrokeMode mode) => Ids[(int)mode];
}

/// <summary>A key pressed with the modifiers held at that moment, as shown on screen.</summary>
/// <param name="Text">The character of the key in the current layout (see <see cref="KeyInput.Text"/>).</param>
public readonly record struct Keystroke(KeyModifiers Modifiers, Key Key, string? Text = null)
{
    private const KeyModifiers ShortcutModifiers = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta;

    /// <summary>The keystroke is shown in this mode. Shift alone is not a shortcut: it types capitals.</summary>
    public bool ShowsIn(KeystrokeMode mode) => mode switch
    {
        KeystrokeMode.All => true,
        KeystrokeMode.Shortcuts => (Modifiers & ShortcutModifiers) != 0 || Key is Key.Escape or Key.Enter or (>= Key.F1 and <= Key.F24),
        _ => false,
    };

    /// <summary>One label per key, modifiers first: "Ctrl", "Maj", "S".</summary>
    public IReadOnlyList<string> Labels
    {
        get
        {
            var parts = new Hotkey(Modifiers, Key == Key.None ? Key.A : Key).DisplayParts.ToList();
            parts[^1] = KeyLabel;
            return parts;
        }
    }

    /// <summary>The key alone: its character in the layout, an arrow, or its name in the interface language.</summary>
    public string KeyLabel
    {
        get
        {
            switch (Key)
            {
                case Key.Left: return "←";
                case Key.Right: return "→";
                case Key.Up: return "↑";
                case Key.Down: return "↓";
            }
            if (Text is { Length: > 0 } text && !text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
                return text.ToUpper(CultureInfo.CurrentCulture);
            if (Key is >= Key.NumPad0 and <= Key.NumPad9) return ((int)(Key - Key.NumPad0)).ToString(CultureInfo.InvariantCulture);
            return UsSymbols.TryGetValue(Key, out var symbol) ? symbol : Hotkey.DisplayKey(Key);
        }
    }

    /// <summary>The characters of the US layout, for the keys whose character the system did not tell.</summary>
    private static readonly Dictionary<Key, string> UsSymbols = new()
    {
        [Key.OemSemicolon] = ";", [Key.OemPlus] = "=", [Key.OemComma] = ",", [Key.OemMinus] = "-",
        [Key.OemPeriod] = ".", [Key.OemQuestion] = "/", [Key.OemTilde] = "`", [Key.OemOpenBrackets] = "[",
        [Key.OemPipe] = "\\", [Key.OemCloseBrackets] = "]", [Key.OemQuotes] = "'", [Key.OemBackslash] = "\\",
        [Key.Add] = "+", [Key.Subtract] = "-", [Key.Multiply] = "*", [Key.Divide] = "/", [Key.Decimal] = ".",
    };
}

/// <summary>
/// Turns the keys pressed and released into keystrokes: follows the modifiers held, and gives one keystroke for each
/// other key pressed (a key held down repeats). Not thread-safe: one source calls it.
/// </summary>
public sealed class KeystrokeTracker
{
    private readonly HashSet<Key> _held = new();

    public KeyModifiers Modifiers
    {
        get
        {
            var modifiers = KeyModifiers.None;
            foreach (var key in _held) modifiers |= ModifierOf(key);
            return modifiers;
        }
    }

    /// <returns>The keystroke of a key pressed; null for a modifier, a release or an unknown key.</returns>
    public Keystroke? Handle(KeyInput input)
    {
        if (ModifierOf(input.Key) != KeyModifiers.None)
        {
            if (input.Down) _held.Add(input.Key);
            else _held.Remove(input.Key);
            return null;
        }
        if (!input.Down || input.Key == Key.None) return null;
        return new Keystroke(Modifiers, input.Key, input.Text);
    }

    public static KeyModifiers ModifierOf(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
        Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
        Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
        Key.LWin or Key.RWin => KeyModifiers.Meta,
        _ => KeyModifiers.None,
    };
}

/// <summary>
/// The last keystrokes shown on screen: a few at most, the same one pressed again is counted ("← ×3"), and the line
/// goes away <see cref="Hold"/> after the last key. Pure timing: the time is given by the caller.
/// </summary>
public sealed class KeystrokeFeed
{
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(1.5);
    public const int MaxEntries = 3;

    public readonly record struct Entry(Keystroke Stroke, int Count)
    {
        /// <summary>"×3" for a keystroke repeated, else empty.</summary>
        public string CountLabel => Count > 1 ? "×" + Count.ToString(CultureInfo.CurrentCulture) : "";
    }

    private readonly List<Entry> _entries = new();
    private TimeSpan _last = TimeSpan.MinValue;

    public void Add(Keystroke stroke, TimeSpan now)
    {
        if (!IsShown(now)) _entries.Clear();
        _last = now;
        if (_entries.Count > 0 && _entries[^1].Stroke == stroke)
            _entries[^1] = _entries[^1] with { Count = _entries[^1].Count + 1 };
        else
        {
            _entries.Add(new Entry(stroke, 1));
            if (_entries.Count > MaxEntries) _entries.RemoveAt(0);
        }
    }

    /// <summary>What to show now: empty once <see cref="Hold"/> has passed since the last key.</summary>
    public IReadOnlyList<Entry> Visible(TimeSpan now) => IsShown(now) ? _entries.ToArray() : Array.Empty<Entry>();

    private bool IsShown(TimeSpan now) => _entries.Count > 0 && now - _last <= Hold;
}

/// <summary>The keys of the systems, as Avalonia keys (the keyboard watchers of the platforms).</summary>
public static class KeyCodes
{
    /// <summary>A Windows virtual-key code; <see cref="Key.None"/> for one not known here.</summary>
    public static Key FromWindows(int vk) => vk switch
    {
        >= 0x41 and <= 0x5A => Key.A + (vk - 0x41),
        >= 0x30 and <= 0x39 => Key.D0 + (vk - 0x30),
        >= 0x60 and <= 0x69 => Key.NumPad0 + (vk - 0x60),
        >= 0x70 and <= 0x87 => Key.F1 + (vk - 0x70),
        0x08 => Key.Back, 0x09 => Key.Tab, 0x0D => Key.Enter, 0x13 => Key.Pause, 0x14 => Key.CapsLock,
        0x1B => Key.Escape, 0x20 => Key.Space, 0x21 => Key.PageUp, 0x22 => Key.PageDown, 0x23 => Key.End,
        0x24 => Key.Home, 0x25 => Key.Left, 0x26 => Key.Up, 0x27 => Key.Right, 0x28 => Key.Down,
        0x2C => Key.Snapshot, 0x2D => Key.Insert, 0x2E => Key.Delete, 0x5D => Key.Apps,
        0x10 or 0xA0 => Key.LeftShift, 0xA1 => Key.RightShift,
        0x11 or 0xA2 => Key.LeftCtrl, 0xA3 => Key.RightCtrl,
        0x12 or 0xA4 => Key.LeftAlt, 0xA5 => Key.RightAlt,
        0x5B => Key.LWin, 0x5C => Key.RWin,
        0x6A => Key.Multiply, 0x6B => Key.Add, 0x6D => Key.Subtract, 0x6E => Key.Decimal, 0x6F => Key.Divide,
        0x90 => Key.NumLock, 0x91 => Key.Scroll,
        0xBA => Key.OemSemicolon, 0xBB => Key.OemPlus, 0xBC => Key.OemComma, 0xBD => Key.OemMinus,
        0xBE => Key.OemPeriod, 0xBF => Key.OemQuestion, 0xC0 => Key.OemTilde, 0xDB => Key.OemOpenBrackets,
        0xDC => Key.OemPipe, 0xDD => Key.OemCloseBrackets, 0xDE => Key.OemQuotes, 0xDF => Key.Oem8,
        0xE2 => Key.OemBackslash,
        _ => Key.None,
    };

    /// <summary>
    /// An X11 keysym (the key without Shift); <see cref="Key.None"/> for one not known here. AltGr (ISO_Level3_Shift)
    /// is not a modifier of shortcuts: the characters it types are not shown as shortcuts.
    /// </summary>
    public static Key FromKeysym(uint keysym) => keysym switch
    {
        >= 0x61 and <= 0x7A => Key.A + (int)(keysym - 0x61),
        >= 0x41 and <= 0x5A => Key.A + (int)(keysym - 0x41),
        >= 0x30 and <= 0x39 => Key.D0 + (int)(keysym - 0x30),
        >= 0xFFB0 and <= 0xFFB9 => Key.NumPad0 + (int)(keysym - 0xFFB0),
        >= 0xFFBE and <= 0xFFD5 => Key.F1 + (int)(keysym - 0xFFBE),
        0xFF08 => Key.Back, 0xFF09 or 0xFE20 => Key.Tab, 0xFF0D or 0xFF8D => Key.Enter, 0xFF13 => Key.Pause,
        0xFF14 => Key.Scroll, 0xFF1B => Key.Escape, 0xFFFF or 0xFF9F => Key.Delete, 0xFF50 => Key.Home,
        0xFF51 => Key.Left, 0xFF52 => Key.Up, 0xFF53 => Key.Right, 0xFF54 => Key.Down, 0xFF55 => Key.PageUp,
        0xFF56 => Key.PageDown, 0xFF57 => Key.End, 0xFF61 => Key.Snapshot, 0xFF63 => Key.Insert, 0xFF67 => Key.Apps,
        0xFF7F => Key.NumLock, 0xFFE5 => Key.CapsLock, 0x20 => Key.Space,
        0xFFE1 => Key.LeftShift, 0xFFE2 => Key.RightShift, 0xFFE3 => Key.LeftCtrl, 0xFFE4 => Key.RightCtrl,
        0xFFE9 or 0xFFE7 => Key.LeftAlt, 0xFFEA or 0xFFE8 => Key.RightAlt, 0xFFEB => Key.LWin, 0xFFEC => Key.RWin,
        0xFFAA => Key.Multiply, 0xFFAB => Key.Add, 0xFFAD => Key.Subtract, 0xFFAE => Key.Decimal, 0xFFAF => Key.Divide,
        0x2C => Key.OemComma, 0x2E => Key.OemPeriod, 0x2D => Key.OemMinus, 0x3D => Key.OemPlus,
        0x3B => Key.OemSemicolon, 0x2F => Key.OemQuestion, 0x27 => Key.OemQuotes, 0x60 => Key.OemTilde,
        0x5B => Key.OemOpenBrackets, 0x5D => Key.OemCloseBrackets, 0x5C => Key.OemPipe,
        // Any other character of the layout ("é", "ß"): shown by its text.
        _ when TextOfKeysym(keysym) != null => Key.Oem8,
        _ => Key.None,
    };

    /// <summary>The character a keysym types (Latin-1 and Unicode keysyms, keypad digits); null for the others.</summary>
    public static string? TextOfKeysym(uint keysym)
    {
        if (keysym is >= 0x21 and <= 0x7E or >= 0xA1 and <= 0xFF) return ((char)keysym).ToString();
        if (keysym is >= 0xFFB0 and <= 0xFFB9) return ((char)('0' + (keysym - 0xFFB0))).ToString();
        if (keysym is >= 0x01000100 and <= 0x0110FFFF)
        {
            int codePoint = (int)(keysym - 0x01000000);
            if (codePoint is >= 0xD800 and <= 0xDFFF) return null;
            return char.ConvertFromUtf32(codePoint);
        }
        return null;
    }
}
