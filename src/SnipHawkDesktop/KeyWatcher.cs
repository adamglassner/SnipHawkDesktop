// SnipHawk Desktop — watches what you type (only the last few characters, kept in memory) to spot abbreviations.
// © Bytehawk Studio
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SnipHawkDesktop;

[Flags]
public enum Mods { None = 0, Shift = 1, Ctrl = 2, Alt = 4, Win = 8 }

public readonly record struct Hotkey(Mods Mods, uint Vk)
{
    public static Hotkey Parse(string text, Hotkey fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        Mods m = Mods.None;
        uint vk = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = raw.ToLowerInvariant();
            switch (p)
            {
                case "shift": m |= Mods.Shift; break;
                case "ctrl": case "control": m |= Mods.Ctrl; break;
                case "alt": m |= Mods.Alt; break;
                case "win": case "meta": case "cmd": m |= Mods.Win; break;
                case "space": vk = 0x20; break;
                case "tab": vk = 0x09; break;
                case "enter": case "return": vk = 0x0D; break;
                case "insert": vk = 0x2D; break;
                default:
                    if (p.Length == 1 && char.IsLetterOrDigit(p[0])) vk = char.ToUpperInvariant(p[0]);
                    else if (p.Length >= 2 && p[0] == 'f' && int.TryParse(p.AsSpan(1), out int fn) && fn is >= 1 and <= 24) vk = (uint)(0x6F + fn);
                    else if (p is "`" or "backquote") vk = 0xC0;
                    else if (p is "." or "period") vk = 0xBE;
                    else if (p is "/" or "slash") vk = 0xBF;
                    break;
            }
        }
        return vk == 0 ? fallback : new Hotkey(m, vk);
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        if (Mods.HasFlag(Mods.Ctrl)) sb.Append("Ctrl+");
        if (Mods.HasFlag(Mods.Alt)) sb.Append("Alt+");
        if (Mods.HasFlag(Mods.Shift)) sb.Append("Shift+");
        if (Mods.HasFlag(Mods.Win)) sb.Append("Win+");
        sb.Append(Vk switch
        {
            0x20 => "Space", 0x09 => "Tab", 0x0D => "Enter", 0x2D => "Insert", 0xC0 => "`", 0xBE => ".", 0xBF => "/",
            >= 0x70 and <= 0x87 => "F" + (Vk - 0x6F),
            _ => ((char)Vk).ToString(),
        });
        return sb.ToString();
    }
}

public sealed class TriggerEvent
{
    public required SnippetInfo Snippet { get; init; }
    public required int Length { get; init; }
    public required IntPtr Window { get; init; }
    /// <summary>The key typed after an expand-as-you-type abbreviation (space, Enter…), to type again afterwards.</summary>
    public string? Delimiter { get; init; }
}

public sealed class KeyWatcher : IDisposable
{
    private readonly Native.HookProc _kbProc;
    private readonly Native.HookProc _mouseProc;
    private IntPtr _kbHook, _mouseHook;
    private readonly StringBuilder _typed = new();
    private IntPtr _lastWindow;
    private readonly Func<IntPtr, bool> _allowedIn;
    private readonly Library _library;

    public Hotkey Trigger { get; set; } = new(Mods.Shift, 0x20);
    public Hotkey Picker { get; set; } = new(Mods.Ctrl | Mods.Shift, 0x20);
    public bool Busy { get; set; }

    public event Action<TriggerEvent>? Triggered;
    public event Action<IntPtr>? PickerRequested;

    public KeyWatcher(Library library, Func<IntPtr, bool> allowedIn)
    {
        _library = library;
        _allowedIn = allowedIn;
        _kbProc = KeyboardProc;
        _mouseProc = MouseProc;
    }

    public bool Start()
    {
        var mod = Native.GetModuleHandle(null);
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, mod, 0);
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, mod, 0);
        if (_kbHook == IntPtr.Zero) Log.Write("Keyboard hook failed: " + Marshal.GetLastWin32Error());
        return _kbHook != IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
        if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
        _kbHook = _mouseHook = IntPtr.Zero;
    }

    public string Typed => _typed.ToString();
    public void Clear() => _typed.Clear();

    private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    public static Mods CurrentMods()
    {
        Mods m = Mods.None;
        if (Down(0x10)) m |= Mods.Shift;
        if (Down(0x11)) m |= Mods.Ctrl;
        if (Down(0x12)) m |= Mods.Alt;
        if (Down(0x5B) || Down(0x5C)) m |= Mods.Win;
        return m;
    }

    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            if (msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN) _typed.Clear();
        }
        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && !Busy)
            {
                int msg = (int)wParam;
                var k = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                if (k.dwExtraInfo != Native.OwnInput && (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN))
                {
                    if (OnKeyDown(k)) return (IntPtr)1;
                }
            }
        }
        catch (Exception e) { Log.Write("Key watcher: " + e.Message); }
        return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private static bool IsModifier(uint vk) => vk is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C or 0x14 or 0x90 or 0x91;

    /// <summary>Returns true to swallow the key.</summary>
    private bool OnKeyDown(Native.KBDLLHOOKSTRUCT k)
    {
        uint vk = k.vkCode;
        if (IsModifier(vk)) return false;

        var fg = Native.GetForegroundWindow();
        if (fg != _lastWindow) { _typed.Clear(); _lastWindow = fg; }
        var mods = CurrentMods();

        // Snippet picker
        if (vk == Picker.Vk && mods == Picker.Mods)
        {
            if (!_allowedIn(fg)) return false;
            _typed.Clear();
            PickerRequested?.Invoke(fg);
            return true;
        }

        // Expand key
        if (vk == Trigger.Vk && mods == Trigger.Mods)
        {
            var m = _library.MatchAtEnd(_typed.ToString());
            if (m != null && _allowedIn(fg))
            {
                _typed.Clear();
                var ev = new TriggerEvent { Snippet = m.Value.Snippet, Length = m.Value.Length, Window = fg };
                System.Windows.Application.Current.Dispatcher.InvokeAsync(() => Triggered?.Invoke(ev));
                return true;
            }
        }

        // Shortcuts change text in ways we can't follow
        if ((mods & (Mods.Ctrl | Mods.Win)) != 0 && !(mods.HasFlag(Mods.Ctrl) && mods.HasFlag(Mods.Alt)))
        {
            _typed.Clear();
            return false;
        }

        switch (vk)
        {
            case 0x08: // Backspace
                if (_typed.Length > 0) _typed.Length--;
                return false;
            case 0x0D: // Enter
            case 0x09: // Tab
                if (mods == Mods.None && TryAuto(fg, vk == 0x0D ? "\n" : "\t")) return true;
                _typed.Clear();
                return false;
            case 0x1B: case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26: case 0x27: case 0x28: case 0x2E:
                _typed.Clear();
                return false;
        }

        string ch = Translate(vk, k.scanCode, fg);
        if (ch.Length == 0 || char.IsControl(ch[0])) return false;

        // Expand-as-you-type snippets go in when you type a space or punctuation after them.
        if (_library.HasAuto && (ch == " " || ".,!?;:)".Contains(ch)) && TryAuto(fg, ch)) return true;

        _typed.Append(ch);
        if (_typed.Length > 120) _typed.Remove(0, _typed.Length - 80);
        return false;
    }

    private bool TryAuto(IntPtr fg, string delimiter)
    {
        if (!_library.HasAuto) return false;
        var m = _library.MatchAtEnd(_typed.ToString(), autoOnly: true);
        if (m == null || !_allowedIn(fg)) return false;
        _typed.Clear();
        var ev = new TriggerEvent { Snippet = m.Value.Snippet, Length = m.Value.Length, Window = fg, Delimiter = delimiter };
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() => Triggered?.Invoke(ev));
        return true;
    }

    private static string Translate(uint vk, uint scan, IntPtr fg)
    {
        var state = new byte[256];
        if (Down(0x10)) state[0x10] = 0x80;
        if ((Native.GetKeyState(0x14) & 1) != 0) state[0x14] = 0x01;
        if (Down(0x11) && Down(0x12)) { state[0x11] = 0x80; state[0x12] = 0x80; } // AltGr
        uint tid = Native.GetWindowThreadProcessId(fg, out _);
        var hkl = Native.GetKeyboardLayout(tid);
        var sb = new StringBuilder(8);
        int n = Native.ToUnicodeEx(vk, scan, state, sb, sb.Capacity, 0x4, hkl);
        return n > 0 ? sb.ToString(0, n) : "";
    }

    [Conditional("DEBUG")]
    public static void Trace(string s) => Debug.WriteLine(s);
}
