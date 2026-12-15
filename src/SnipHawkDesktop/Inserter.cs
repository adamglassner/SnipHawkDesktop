// SnipHawk Desktop — puts text into the app you're typing in (by typing it, or through the clipboard).
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace SnipHawkDesktop;

public static class Inserter
{
    /// <summary>True while SnipHawk is changing the clipboard itself.</summary>
    public static bool Busy { get; private set; }

    private static readonly HashSet<string> TypeOnlyApps = new(StringComparer.OrdinalIgnoreCase)
    { "windowsterminal", "cmd", "conhost", "powershell", "pwsh", "putty", "openconsole" };

    private static Native.INPUT Key(ushort vk, bool up)
    {
        uint flags = up ? Native.KEYEVENTF_KEYUP : 0;
        if (vk is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        return new Native.INPUT { type = Native.INPUT_KEYBOARD, U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = flags, dwExtraInfo = Native.OwnInput } } };
    }

    private static Native.INPUT Unicode(char c, bool up) => new()
    {
        type = Native.INPUT_KEYBOARD,
        U = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = 0, wScan = c, dwFlags = Native.KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0), dwExtraInfo = Native.OwnInput } },
    };

    private static void Send(List<Native.INPUT> list)
    {
        if (list.Count == 0) return;
        var arr = list.ToArray();
        Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf<Native.INPUT>());
    }

    public static void Tap(ushort vk, int times = 1)
    {
        var l = new List<Native.INPUT>();
        for (int i = 0; i < times; i++) { l.Add(Key(vk, false)); l.Add(Key(vk, true)); }
        Send(l);
    }

    /// <summary>Waits for you to let go of Shift/Ctrl/Alt (so they don't change what we send), then lets go of any still held.</summary>
    public static async Task ReleaseModifiers()
    {
        for (int i = 0; i < 16 && KeyWatcher.CurrentMods() != Mods.None; i++) await Task.Delay(40);
        var l = new List<Native.INPUT>();
        foreach (ushort vk in new ushort[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C })
            if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) l.Add(Key(vk, true));
        Send(l);
    }

    public static void TypeText(string text)
    {
        var l = new List<Native.INPUT>();
        foreach (char c in text)
        {
            if (c == '\r') continue;
            if (c == '\n') { l.Add(Key(0x0D, false)); l.Add(Key(0x0D, true)); continue; }
            if (c == '\t') { l.Add(Key(0x09, false)); l.Add(Key(0x09, true)); continue; }
            l.Add(Unicode(c, false));
            l.Add(Unicode(c, true));
        }
        Send(l);
    }

    public static async Task Paste(string text, string html)
    {
        Busy = true;
        IDataObject? saved = null;
        try
        {
            saved = SaveClipboard();
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            if (!string.IsNullOrEmpty(html)) data.SetData(DataFormats.Html, ClipboardHtml.Build(html));
            if (!Retry(() => Clipboard.SetDataObject(data, true))) { TypeText(text); return; }
            await Task.Delay(30);
            Send(new List<Native.INPUT> { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) });
            await Task.Delay(350);
        }
        finally
        {
            if (saved != null) Retry(() => Clipboard.SetDataObject(saved, true));
            await Task.Delay(60);
            Busy = false;
        }
    }

    private static bool Retry(Action a)
    {
        for (int i = 0; i < 10; i++)
        {
            try { a(); return true; }
            catch (COMException) { System.Threading.Thread.Sleep(40); }
            catch (Exception e) { Log.Write("Clipboard: " + e.Message); return false; }
        }
        return false;
    }

    private static IDataObject? SaveClipboard()
    {
        IDataObject? copy = null;
        Retry(() =>
        {
            var src = Clipboard.GetDataObject();
            if (src == null) return;
            var d = new DataObject();
            bool any = false;
            foreach (var f in new[] { DataFormats.UnicodeText, DataFormats.Text, DataFormats.Html, DataFormats.Rtf, DataFormats.FileDrop })
            {
                if (src.GetDataPresent(f))
                {
                    var v = src.GetData(f);
                    if (v != null) { d.SetData(f, v); any = true; }
                }
            }
            if (Clipboard.ContainsImage()) { var img = Clipboard.GetImage(); if (img != null) { d.SetImage(img); any = true; } }
            copy = any ? d : null;
        });
        return copy;
    }

    public static string ClipboardText()
    {
        string s = "";
        Retry(() => { s = Clipboard.ContainsText() ? Clipboard.GetText() : ""; });
        return s;
    }

    public static void Copy(string text, string html)
    {
        Busy = true;
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            if (!string.IsNullOrEmpty(html)) data.SetData(DataFormats.Html, ClipboardHtml.Build(html));
            Retry(() => Clipboard.SetDataObject(data, true));
        }
        finally { Busy = false; }
    }

    /// <summary>Puts an expanded snippet in: [[%tab]] parts with Tab between them, then moves the caret for [[%c]].</summary>
    public static async Task Insert(Expansion x, string mode, string app)
    {
        for (int i = 0; i < x.Parts.Length; i++)
        {
            if (i > 0) { Tap(0x09); await Task.Delay(60); }
            string part = x.Parts[i];
            string html = x.Parts.Length == 1 ? x.Html : "";
            bool type = mode == "type" || TypeOnlyApps.Contains(app)
                || (mode == "auto" && html.Length == 0 && part.Length <= 200 && !part.Contains('\n'));
            if (type) TypeText(part);
            else await Paste(part, html);
            await Task.Delay(20);
        }
        if (x.Caret > 0 && x.Html.Length == 0)
        {
            await Task.Delay(40);
            Tap(0x25, x.Caret);
        }
    }
}

/// <summary>The clipboard's HTML format (CF_HTML): the HTML plus a header that says where it starts and ends.</summary>
public static class ClipboardHtml
{
    public static string Build(string fragment)
    {
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string pre = "<html><body>\r\n<!--StartFragment-->";
        const string post = "<!--EndFragment-->\r\n</body></html>";
        int headerLen = Encoding.UTF8.GetByteCount(string.Format(header, 0, 0, 0, 0));
        int startHtml = headerLen;
        int startFrag = startHtml + Encoding.UTF8.GetByteCount(pre);
        int endFrag = startFrag + Encoding.UTF8.GetByteCount(fragment);
        int endHtml = endFrag + Encoding.UTF8.GetByteCount(post);
        return string.Format(header, startHtml, endHtml, startFrag, endFrag) + pre + fragment + post;
    }
}
