// SnipHawk Desktop — fill-in forms ([[%input(...)]], [[%choice(...)]], dates…), asked before the snippet goes in.
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SnipHawkDesktop;

public sealed class FormWindow : Window
{
    private readonly List<(FormField Field, FrameworkElement Control)> _controls = new();
    private Dictionary<string, object>? _result;

    public static Dictionary<string, object>? Ask(string snippetName, List<FormField> fields)
    {
        var w = new FormWindow(snippetName, fields);
        w.ShowDialog();
        return w._result;
    }

    private static Style S(string key) => (Style)Application.Current.Resources[key];

    public FormWindow(string snippetName, List<FormField> fields)
    {
        Title = "Fill in " + snippetName;
        Width = 480; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = true;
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
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        head.Children.Add(new TextBlock { Text = "Fill in ", FontSize = 17, FontWeight = FontWeights.SemiBold });
        var nm = new TextBlock { Text = snippetName, FontSize = 17, FontWeight = FontWeights.Bold, FontFamily = (FontFamily)Application.Current.Resources["Mono"] };
        nm.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        head.Children.Add(nm);
        stack.Children.Add(head);
        stack.Children.Add(new TextBlock { Text = "Your answers go into the snippet.", Style = S("Hint"), Margin = new Thickness(0, 0, 0, 14) });

        FrameworkElement? first = null;
        foreach (var f in fields)
        {
            FrameworkElement ctl;
            if (f.Type == "check")
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 12) };
                var cb = new CheckBox { Style = S("Switch"), VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(cb);
                row.Children.Add(new TextBlock { Text = f.Label, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
                stack.Children.Add(row);
                _controls.Add((f, cb));
                first ??= cb;
                continue;
            }
            var label = new TextBlock { Text = f.Label, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 0, 0, 5) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
            stack.Children.Add(label);
            if (f.Type == "choice")
            {
                var combo = new ComboBox { Style = S("Combo"), ItemsSource = f.Options, SelectedIndex = f.Options.Length > 0 ? 0 : -1, MinHeight = 36 };
                ctl = combo;
            }
            else if (f.Type == "date")
            {
                ctl = DateBox();
            }
            else
            {
                var tb = new TextBox { Style = S("Field"), Text = f.DefaultText };
                if (f.Type == "paragraph") { tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap; tb.MinHeight = 80; tb.VerticalContentAlignment = VerticalAlignment.Top; }
                ctl = tb;
            }
            ctl.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(ctl);
            _controls.Add((f, ctl));
            first ??= ctl is Grid g ? (FrameworkElement)g.Children[0] : ctl;
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        var cancel = new Button { Style = S("Btn"), Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Style = S("Primary"), Content = "Insert", IsDefault = true };
        cancel.Click += (_, _) => Close();
        ok.Click += (_, _) => Done();
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        stack.Children.Add(buttons);
        card.Child = stack;
        Content = card;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Done(); e.Handled = true; }
        };
        Loaded += (_, _) => { Activate(); (first as IInputElement)?.Focus(); if (first is TextBox t) t.SelectAll(); };
    }

    /// <summary>A date box: type a date (12/14/2026) or pick one from the calendar.</summary>
    private static Grid DateBox()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tb = new TextBox { Style = S("Field"), Text = DateTime.Today.ToString("M/d/yyyy") };
        var btn = new Button { Style = S("Btn"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 6, 10, 6), Content = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Text = "" } };
        Grid.SetColumn(btn, 1);
        var cal = new System.Windows.Controls.Calendar { DisplayDate = DateTime.Today, SelectedDate = DateTime.Today };
        var pop = new Popup { Child = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Child = cal }, PlacementTarget = btn, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
        btn.Click += (_, _) => { if (TryDate(tb.Text, out var d)) { cal.SelectedDate = d; cal.DisplayDate = d; } pop.IsOpen = true; };
        cal.SelectedDatesChanged += (_, _) => { if (cal.SelectedDate is DateTime d) { tb.Text = d.ToString("M/d/yyyy"); pop.IsOpen = false; } };
        g.Children.Add(tb);
        g.Children.Add(btn);
        g.Children.Add(pop);
        return g;
    }

    public static bool TryDate(string text, out DateTime d)
    {
        var t = text.Trim().ToLowerInvariant();
        d = DateTime.Today;
        if (t == "today") return true;
        if (t == "tomorrow") { d = DateTime.Today.AddDays(1); return true; }
        if (t == "yesterday") { d = DateTime.Today.AddDays(-1); return true; }
        return DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.AllowWhiteSpaces, out d)
            || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out d);
    }

    private void Done()
    {
        var r = new Dictionary<string, object>();
        foreach (var (f, c) in _controls)
        {
            switch (c)
            {
                case CheckBox cb: r[f.Key] = cb.IsChecked == true; break;
                case ComboBox combo: r[f.Key] = combo.SelectedItem as string ?? ""; break;
                case TextBox tb: r[f.Key] = tb.Text; break;
                case Grid g when g.Children[0] is TextBox dt:
                    if (!TryDate(dt.Text, out var d)) { dt.Focus(); dt.SelectAll(); return; }
                    r[f.Key] = d.ToString("yyyy-MM-dd");
                    break;
            }
        }
        _result = r;
        Close();
    }
}
