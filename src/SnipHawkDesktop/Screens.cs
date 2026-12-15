// SnipHawk Desktop — screenshots of every screen in light and dark (run by the build). © Bytehawk Studio
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SnipHawkDesktop;

public static class Screens
{
    public static async Task Capture(string dir)
    {
        Directory.CreateDirectory(dir);
        var lib = App.Me.Library;
        lib.Apply(SnipEngine.Resource("sample.json"));
        foreach (var theme in new[] { "light", "dark" })
        {
            Theme.Apply(theme);
            var w = new MainWindow { Left = 20, Top = 20, WindowStartupLocation = WindowStartupLocation.Manual, ReallyClose = true };
            w.Show();
            foreach (var page in new[] { "snippets", "settings", "about" })
            {
                w.ShowPage(page);
                await Settle();
                Save((FrameworkElement)w.Content, Path.Combine(dir, $"{page}-{theme}.png"));
            }
            w.Close();

            var due = lib.ByName("due")!;
            var form = new FormWindow(due.Name, lib.Engine.Fields(due.Id, true)) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40 };
            form.Show();
            await Settle();
            Save((FrameworkElement)form.Content, Path.Combine(dir, $"form-{theme}.png"));
            form.Close();

            var ed = new SnippetEditor(new LocalSnippet { Name = ";thx", Body = "Thanks for reaching out, [[%input(First name)]]!\n\nI'll get back to you by [[%d(dddd|+1 business day)]].\n\n[[%me(name)]]", Tags = { "email" }, Favorite = true }, true)
                { WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40 };
            ed.Show();
            await Settle();
            Save((FrameworkElement)ed.Content, Path.Combine(dir, $"editor-{theme}.png"));
            ed.Close();

            var pick = new PickerWindow(lib.Snippets);
            pick.Show();
            await Settle();
            Save((FrameworkElement)pick.Content, Path.Combine(dir, $"picker-{theme}.png"));
            pick.Close();
        }
        // Empty state (no snippets yet)
        Theme.Apply("light");
        lib.Apply("{\"snippets\":[]}");
        var e = new MainWindow { Left = 20, Top = 20, WindowStartupLocation = WindowStartupLocation.Manual, ReallyClose = true };
        e.Show();
        await Settle();
        Save((FrameworkElement)e.Content, Path.Combine(dir, "empty-light.png"));
        e.Close();
    }

    private static async Task Settle()
    {
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(400);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Save(FrameworkElement el, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(el);
        int w = (int)Math.Ceiling(el.ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(el.ActualHeight * dpi.DpiScaleY);
        if (w <= 0 || h <= 0) return;
        var rtb = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            var brush = Application.Current.Resources["Bg"] as Brush ?? Brushes.White;
            dc.DrawRectangle(brush, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }
        rtb.Render(bg);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
