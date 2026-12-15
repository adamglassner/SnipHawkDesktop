// SnipHawk Desktop — remembers your last 10 copies for [[%p2]], [[%p3]]… (in memory only). © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace SnipHawkDesktop;

public sealed class ClipWatcher : IDisposable
{
    private HwndSource? _src;
    private readonly List<string> _items = new();

    public string[] Items => _items.ToArray();

    public void Start()
    {
        var p = new HwndSourceParameters("SnipHawkDesktopClipboard") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) };
        _src = new HwndSource(p);
        _src.AddHook(WndProc);
        if (!Native.AddClipboardFormatListener(_src.Handle)) Log.Write("Clipboard listener not available");
        Remember();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_CLIPBOARDUPDATE && !Inserter.Busy) Remember();
        return IntPtr.Zero;
    }

    private void Remember()
    {
        var t = Inserter.ClipboardText();
        if (string.IsNullOrEmpty(t)) return;
        if (_items.Count > 0 && _items[0] == t) return;
        _items.Remove(t);
        _items.Insert(0, t);
        if (_items.Count > 10) _items.RemoveAt(_items.Count - 1);
    }

    public void Dispose()
    {
        if (_src != null) { Native.RemoveClipboardFormatListener(_src.Handle); _src.Dispose(); _src = null; }
    }
}
