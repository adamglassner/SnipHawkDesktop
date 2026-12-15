// SnipHawk Desktop — make or change a snippet on this PC. © Bytehawk Studio
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SnipHawkDesktop;

public sealed class SnippetEditor : Window
{
    private readonly LocalSnippet _s;
    private readonly bool _isNew;
    private readonly TextBox _name, _body, _tags;
    private readonly CheckBox _fav, _auto;
    private readonly TextBlock _nameMsg, _preview;
    private readonly Border _formatBanner;
    private readonly DispatcherTimer _previewTimer;
    private bool _saved;

    /// <summary>Opens the editor. Returns true if it was saved.</summary>
    public static bool Edit(Window? owner, LocalSnippet s, bool isNew)
    {
        var w = new SnippetEditor(s, isNew);
        if (owner != null && owner.IsVisible) { w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        w.ShowDialog();
        return w._saved;
    }

    private static Style S(string key) => (Style)Application.Current.Resources[key];

    private static TextBlock Label(string text)
    {
        var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 0, 0, 5) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        return t;
    }

    public SnippetEditor(LocalSnippet s, bool isNew)
    {
        _s = s;
        _isNew = isNew;
        Title = isNew ? "New snippet" : "Edit " + s.Name;
        Width = 640; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"]; FontSize = 14;
        SetResourceReference(ForegroundProperty, "Ink");
        UseLayoutRounding = true;
        var mono = (FontFamily)Application.Current.Resources["Mono"];

        var card = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(16), Padding = new Thickness(24, 20, 24, 18) };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Line2");
        card.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 4, Opacity = 0.3 };
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is Border) DragMove(); };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = isNew ? "New snippet" : "Edit snippet", FontSize = 19, FontWeight = FontWeights.SemiBold });
        var sub = new TextBlock { Text = "Saved on this PC, in the \"On this PC\" folder.", Style = S("Hint"), Margin = new Thickness(0, 3, 0, 16) };
        stack.Children.Add(sub);

        // Abbreviation
        stack.Children.Add(Label("Abbreviation"));
        _name = new TextBox { Style = S("Field"), Text = s.Name, FontFamily = mono, FontWeight = FontWeights.Bold };
        _name.SetResourceReference(TextBox.ForegroundProperty, "Accent");
        System.Windows.Automation.AutomationProperties.SetAutomationId(_name, "EditorName");
        stack.Children.Add(_name);
        _nameMsg = new TextBlock { Style = S("Hint"), Margin = new Thickness(0, 5, 0, 12), Text = "What you type before pressing the expand key, like brb or ;sig. No spaces." };
        stack.Children.Add(_nameMsg);

        // Formatting from SnipHawk
        _formatBanner = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 12) };
        _formatBanner.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
        var fb = new Grid();
        fb.ColumnDefinitions.Add(new ColumnDefinition());
        fb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fb.Children.Add(new TextBlock { Text = "This snippet has formatting (fonts, colors) from SnipHawk, so its text can only be changed in the browser. Remove the formatting to edit the text here.", TextWrapping = TextWrapping.Wrap, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        var removeFmt = new Button { Style = S("Btn"), Content = "Remove formatting", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(removeFmt, 1);
        removeFmt.Click += (_, _) => { _s.Html = ""; UpdateFormatting(); };
        fb.Children.Add(removeFmt);
        _formatBanner.Child = fb;
        stack.Children.Add(_formatBanner);

        // Text
        var textHead = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        textHead.Children.Add(Label("Text"));
        var chips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (label, macro) in new[]
        {
            ("Date", "[[%d(MMMM D, YYYY)]]"), ("Time", "[[%d(h:mm A)]]"), ("Clipboard", "[[%p]]"),
            ("Cursor", "[[%c]]"), ("Fill-in", "[[%input(Name)]]"), ("My name", "[[%me(name)]]"),
        })
        {
            var b = new Button { Style = S("Ghost"), Content = "+ " + label, FontSize = 12.5, Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(2, 0, 0, 0), ToolTip = macro };
            b.Click += (_, _) => InsertMacro(macro);
            chips.Children.Add(b);
        }
        textHead.Children.Add(chips);
        stack.Children.Add(textHead);
        _body = new TextBox
        {
            Style = S("Field"), Text = s.Body, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
            MinHeight = 150, MaxHeight = 300, VerticalContentAlignment = VerticalAlignment.Top, FontFamily = mono, FontSize = 13.5,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_body, ScrollBarVisibility.Auto);
        System.Windows.Automation.AutomationProperties.SetAutomationId(_body, "EditorBody");
        stack.Children.Add(_body);

        // Preview
        var prevBox = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 10, 0, 14) };
        prevBox.SetResourceReference(Border.BackgroundProperty, "Panel2");
        prevBox.SetResourceReference(Border.BorderBrushProperty, "Line");
        var prevStack = new StackPanel();
        var pl = new TextBlock { Text = "WHAT IT PUTS IN", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        pl.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        prevStack.Children.Add(pl);
        _preview = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, MaxHeight = 120 };
        prevStack.Children.Add(_preview);
        prevBox.Child = prevStack;
        stack.Children.Add(prevBox);

        // Tags + switches
        stack.Children.Add(Label("Tags"));
        _tags = new TextBox { Style = S("Field"), Text = string.Join(", ", s.Tags) };
        stack.Children.Add(_tags);
        stack.Children.Add(new TextBlock { Style = S("Hint"), Text = "Optional, separated by commas. Search finds snippets by tag.", Margin = new Thickness(0, 5, 0, 12) });

        _fav = new CheckBox { Style = S("Switch"), IsChecked = s.Favorite };
        _auto = new CheckBox { Style = S("Switch"), IsChecked = s.AutoExpand };
        stack.Children.Add(SwitchRow(_fav, "Favorite", "Shown first in the list and the picker."));
        stack.Children.Add(SwitchRow(_auto, "Expand without the hotkey", "Goes in as soon as you type it and a space. Best with names like ;sig."));

        // Buttons
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Style = S("Btn"), Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Style = S("Primary"), Content = "Save" };
        cancel.Click += (_, _) => Close();
        save.Click += (_, _) => Save();
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        stack.Children.Add(buttons);

        card.Child = stack;
        Content = card;

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); UpdatePreview(); };
        _body.TextChanged += (_, _) => { _previewTimer.Stop(); _previewTimer.Start(); };
        _name.TextChanged += (_, _) => CheckName(false);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { Save(); e.Handled = true; }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Save(); e.Handled = true; }
        };
        Loaded += (_, _) =>
        {
            Activate();
            if (isNew && s.Name.Length == 0) _name.Focus(); else { _body.Focus(); _body.CaretIndex = _body.Text.Length; }
        };
        UpdateFormatting();
        UpdatePreview();
        CheckName(false);
    }

    private static Grid SwitchRow(CheckBox cb, string title, string hint)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var st = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        st.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
        st.Children.Add(new TextBlock { Text = hint, Style = S("Hint") });
        g.Children.Add(st);
        Grid.SetColumn(cb, 1);
        cb.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(cb);
        return g;
    }

    private void UpdateFormatting()
    {
        bool fmt = _s.Html.Length > 0;
        _formatBanner.Visibility = fmt ? Visibility.Visible : Visibility.Collapsed;
        _body.IsReadOnly = fmt;
        _body.Opacity = fmt ? 0.7 : 1;
    }

    private void InsertMacro(string macro)
    {
        if (_body.IsReadOnly) return;
        int at = _body.CaretIndex;
        _body.SelectedText = macro;
        _body.CaretIndex = at + macro.Length;
        if (macro.Contains("%input(Name)"))
        {
            _body.Select(at + "[[%input(".Length, "Name".Length);
        }
        _body.Focus();
    }

    private void UpdatePreview()
    {
        try { _preview.Text = _body.Text.Length == 0 ? "(nothing yet)" : App.Me.Library.Engine.Preview(_body.Text); }
        catch { _preview.Text = _body.Text; }
    }

    private bool CheckName(bool final)
    {
        var name = _name.Text.Trim();
        string msg = "What you type before pressing the expand key, like brb or ;sig. No spaces.";
        bool ok = true, warn = false;
        if (name.Length == 0) { ok = false; if (final) msg = "Give it an abbreviation."; }
        else if (Regex.IsMatch(name, @"\s")) { ok = false; msg = "Abbreviations can't have spaces."; }
        else if (LocalSnippets.All.Any(x => x.Id != _s.Id && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
        { ok = false; msg = $"You already have a snippet called {name} on this PC."; }
        else if (App.Me.Library.ExtensionHas(name) && (_isNew || !string.Equals(name, _s.Name, StringComparison.OrdinalIgnoreCase)))
        { warn = true; msg = $"SnipHawk in your browser also has {name}. On this PC, this one is used instead."; }
        _nameMsg.Text = msg;
        if (!ok && (final || name.Length > 0)) _nameMsg.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        else if (warn) _nameMsg.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        else _nameMsg.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        return ok;
    }

    private void Save()
    {
        if (!CheckName(true)) { _name.Focus(); return; }
        if (_body.Text.Length == 0 && _s.Html.Length == 0) { _body.Focus(); _preview.Text = "Type the text this snippet puts in."; return; }
        _s.Name = _name.Text.Trim();
        if (_s.Html.Length == 0) _s.Body = _body.Text.Replace("\r\n", "\n");
        _s.Tags = _tags.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t.TrimStart('#').ToLowerInvariant()).Where(t => t.Length > 0).Distinct().ToList();
        _s.Favorite = _fav.IsChecked == true;
        _s.AutoExpand = _auto.IsChecked == true;
        LocalSnippets.Upsert(_s);
        _saved = true;
        Close();
    }
}
