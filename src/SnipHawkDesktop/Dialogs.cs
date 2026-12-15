// SnipHawk Desktop — Hawkline-style message boxes. © Bytehawk Studio
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SnipHawkDesktop;

public sealed class Dialog : Window
{
    private string? _choice;

    /// <summary>Shows a message with buttons (the first is the main one). Returns the chosen button's text, or null.</summary>
    public static string? Show(Window? owner, string title, string message, params string[] buttons)
        => Show(owner, title, message, false, buttons);

    public static string? Show(Window? owner, string title, string message, bool danger, params string[] buttons)
    {
        var d = new Dialog(title, message, danger, buttons.Length == 0 ? new[] { "OK" } : buttons);
        if (owner != null && owner.IsVisible) { d.Owner = owner; d.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        d.ShowDialog();
        return d._choice;
    }

    private static Style S(string key) => (Style)Application.Current.Resources[key];

    private Dialog(string title, string message, bool danger, string[] buttons)
    {
        Title = title;
        Width = 460; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"]; FontSize = 14;
        SetResourceReference(ForegroundProperty, "Ink");
        UseLayoutRounding = true;

        var card = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(16), Padding = new Thickness(22, 20, 22, 18) };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Line2");
        card.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 4, Opacity = 0.3 };
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is Border) DragMove(); };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var msg = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 18), LineHeight = 21 };
        msg.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        stack.Children.Add(msg);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = buttons.Length - 1; i >= 0; i--)
        {
            string text = buttons[i];
            bool main = i == 0;
            var b = new Button { Content = text, Style = S(main ? "Primary" : "Btn"), Margin = new Thickness(8, 0, 0, 0), IsDefault = main, IsCancel = !main && i == buttons.Length - 1 };
            if (main && danger) { b.SetResourceReference(Button.BackgroundProperty, "Danger"); b.Foreground = Brushes.White; }
            b.Click += (_, _) => { _choice = text; Close(); };
            row.Children.Add(b);
        }
        stack.Children.Add(row);
        card.Child = stack;
        Content = card;
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }
}
