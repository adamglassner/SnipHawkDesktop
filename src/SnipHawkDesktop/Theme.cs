// SnipHawk Desktop — Hawkline colors (the same as the SnipHawk extension), light and dark. © Bytehawk Studio
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace SnipHawkDesktop;

public static class Theme
{
    public static bool IsDark { get; private set; }

    public static bool SystemDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    public static void Apply(string name)
    {
        IsDark = name == "dark" || (name != "light" && SystemDark());
        var r = Application.Current.Resources;
        void Set(string key, string hex, byte alpha = 255)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            c.A = alpha;
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
            r[key + "Color"] = c;
        }
        if (IsDark)
        {
            Set("Bg", "#0d1017"); Set("Bg2", "#121722"); Set("Panel", "#161c28"); Set("Panel2", "#1b2230");
            Set("Hover", "#222b3b"); Set("Line", "#263044"); Set("Line2", "#33405a");
            Set("Ink", "#e8ecf4"); Set("Ink2", "#a9b3c6"); Set("Ink3", "#707c93");
            Set("Accent", "#f59e0b"); Set("Accent2", "#fbbf24"); Set("AccentSoft", "#f59e0b", 36); Set("OnAccent", "#1a1204");
            Set("Danger", "#f87171"); Set("Ok", "#4ade80"); Set("Shade", "#000000", 140);
        }
        else
        {
            Set("Bg", "#f4f6fa"); Set("Bg2", "#eceff5"); Set("Panel", "#ffffff"); Set("Panel2", "#f7f8fb");
            Set("Hover", "#eef1f7"); Set("Line", "#e0e5ee"); Set("Line2", "#cfd6e3");
            Set("Ink", "#141a26"); Set("Ink2", "#4d5870"); Set("Ink3", "#8590a6");
            Set("Accent", "#d97706"); Set("Accent2", "#f59e0b"); Set("AccentSoft", "#d97706", 30); Set("OnAccent", "#ffffff");
            Set("Danger", "#dc2626"); Set("Ok", "#16a34a"); Set("Shade", "#0b1220", 60);
        }
        foreach (Window w in Application.Current.Windows) TitleBar(w);
    }

    /// <summary>Dark or light title bar to match.</summary>
    public static void TitleBar(Window w)
    {
        try
        {
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            int on = IsDark ? 1 : 0;
            Native.DwmSetWindowAttribute(h, 20, ref on, sizeof(int));
        }
        catch { }
    }
}
