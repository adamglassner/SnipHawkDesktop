// SnipHawk Desktop — the snippet picker: search and pick a snippet in any app. © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SnipHawkDesktop;

public sealed class PickerWindow : Window
{
    private readonly TextBox _search;
    private readonly TextBlock _hint;
    private readonly ListBox _list;
    private readonly List<SnippetInfo> _all;
    private SnippetInfo? _picked;
    private bool _closing;

    public static SnippetInfo? Choose(List<SnippetInfo> snippets)
    {
        var w = new PickerWindow(snippets);
        w.ShowDialog();
        return w._picked;
    }

    public PickerWindow(List<SnippetInfo> snippets)
    {
        _all = snippets.Where(s => s.Active).ToList();
        Title = "SnipHawk picker";
        Width = 520; Height = 430;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"]; FontSize = 14;
        SetResourceReference(ForegroundProperty, "Ink");
        UseLayoutRounding = true;

        var card = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(14), Padding = new Thickness(10) };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Line2");
        card.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.28 };

        var dock = new DockPanel();
        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        _search = new TextBox { Style = (Style)Application.Current.Resources["Field"], Padding = new Thickness(34, 9, 10, 9) };
        System.Windows.Automation.AutomationProperties.SetAutomationId(_search, "PickerSearch");
        var glyph = new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Text = "", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        _hint = new TextBlock { Text = "Search snippets…", Margin = new Thickness(35, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        top.Children.Add(_search); top.Children.Add(glyph); top.Children.Add(_hint);
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);

        var foot = new TextBlock { Text = "↑ ↓ to choose · Enter to put it in · Esc to close", FontSize = 11.5, Margin = new Thickness(4, 8, 0, 0) };
        foot.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.Add(foot);

        _list = new ListBox { Style = (Style)Application.Current.Resources["SnipList"], ItemTemplate = (DataTemplate)Application.Current.Resources["SnipRow"] };
        dock.Children.Add(_list);
        card.Child = dock;
        Content = card;

        _search.TextChanged += (_, _) => Filter();
        _search.PreviewKeyDown += OnKey;
        _list.MouseDoubleClick += (_, _) => Pick();
        _list.PreviewKeyDown += OnKey;
        Deactivated += (_, _) => { if (!_closing) { _closing = true; Close(); } };
        Loaded += (_, _) => { Place(); _search.Focus(); Activate(); };
        Filter();
    }

    private void Place()
    {
        var src = PresentationSource.FromVisual(this);
        double sx = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1;
        var p = Native.CaretPosition();
        Native.POINT pt;
        if (p is Native.POINT c) pt = c; else Native.GetCursorPos(out pt);
        var wa = SystemParameters.WorkArea;
        double x = pt.X * sx - 30, y = pt.Y * sy + 6;
        if (x + Width > wa.Right) x = wa.Right - Width;
        if (y + Height > wa.Bottom) y = pt.Y * sy - Height - 24;
        Left = Math.Max(wa.Left, x);
        Top = Math.Max(wa.Top, y);
    }

    private void Filter()
    {
        var q = _search.Text.Trim();
        _hint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        IEnumerable<SnippetInfo> items = _all;
        if (q.Length > 0)
            items = items.Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (!s.Private && s.Preview.Contains(q, StringComparison.OrdinalIgnoreCase))
                || s.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
        var list = items.OrderByDescending(s => q.Length > 0 && s.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(s => s.Favorite).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(60).ToList();
        _list.ItemsSource = list;
        _list.SelectedIndex = list.Count > 0 ? 0 : -1;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        int n = _list.Items.Count;
        switch (e.Key)
        {
            case Key.Down: if (n > 0) { _list.SelectedIndex = (_list.SelectedIndex + 1) % n; _list.ScrollIntoView(_list.SelectedItem); } e.Handled = true; break;
            case Key.Up: if (n > 0) { _list.SelectedIndex = (_list.SelectedIndex - 1 + n) % n; _list.ScrollIntoView(_list.SelectedItem); } e.Handled = true; break;
            case Key.Enter: Pick(); e.Handled = true; break;
            case Key.Escape: _closing = true; Close(); e.Handled = true; break;
        }
    }

    private void Pick()
    {
        _picked = _list.SelectedItem as SnippetInfo;
        if (_picked == null) return;
        _closing = true;
        Close();
    }
}
