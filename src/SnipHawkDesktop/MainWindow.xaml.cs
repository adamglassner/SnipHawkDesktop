// SnipHawk Desktop — main window: Snippets, Settings, About. © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace SnipHawkDesktop;

public partial class MainWindow : Window
{
    private App A => App.Me;
    private bool _loading;
    public bool ReallyClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Theme.TitleBar(this);
        A.Library.Changed += Refresh;
        A.StateChanged += RefreshState;
        Closed += (_, _) => { A.Library.Changed -= Refresh; A.StateChanged -= RefreshState; };
        VersionText.Text = "Version " + App.Version;
        Refresh();
        LoadSettings();
        RefreshState();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!ReallyClose) A.TrayTip();
    }

    public void ShowPage(string page)
    {
        PageSnippets.Visibility = page == "snippets" ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = page == "about" ? Visibility.Visible : Visibility.Collapsed;
        var nav = page switch { "settings" => NavSettings, "about" => NavAbout, _ => NavSnippets };
        if (nav.IsChecked != true) nav.IsChecked = true;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageSnippets == null) return;
        ShowPage((string)((FrameworkElement)sender).Tag);
    }

    private void GoSettings_Click(object sender, RoutedEventArgs e) => ShowPage("settings");

    /* ------------------------------------------------------------ snippets */

    public void Refresh()
    {
        var lib = A.Library;
        var all = lib.Snippets;
        bool none = all.Count == 0;
        SendBtn.Visibility = LocalSnippets.All.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyCard.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        SourceCard.Visibility = SearchRow.Visibility = ListCard.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        EmptyProblem.Text = lib.Problem;
        NavCount.Text = none ? "" : all.Count.ToString();
        HowTo.Text = $"Type an abbreviation, then press {A.ExpandKey} in any app.";

        if (lib.LoadedFrom.Length > 0)
        {
            bool ext = A.Settings.Source != "file";
            SourceText.Text = ext ? "From SnipHawk in your browser" : "From " + Path.GetFileName(lib.LoadedFrom);
            SourceSub.Text = $"{all.Count} snippets · updated {Friendly(lib.LoadedFileTime)}" + (lib.Problem.Length > 0 ? " · " + lib.Problem : "");
        }
        else
        {
            SourceText.Text = "Using the snippets loaded last time";
            SourceSub.Text = lib.Problem;
        }
        ApplySearch();
        LoadSettings();
    }

    private static string Friendly(DateTime t)
    {
        if (t.Date == DateTime.Today) return "today at " + t.ToString("h:mm tt");
        if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday at " + t.ToString("h:mm tt");
        return t.ToString("MMM d 'at' h:mm tt");
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplySearch();
    }

    private void ApplySearch()
    {
        var q = SearchBox.Text.Trim();
        var sel = (Snips.SelectedItem as SnippetInfo)?.Id;
        IEnumerable<SnippetInfo> items = A.Library.Snippets;
        if (q.Length > 0)
            items = items.Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (!s.Private && s.Preview.Contains(q, StringComparison.OrdinalIgnoreCase))
                || s.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
        var list = items.OrderByDescending(s => q.Length > 0 && s.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(s => s.Favorite).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        Snips.ItemsSource = list;
        Snips.SelectedItem = list.FirstOrDefault(s => s.Id == sel) ?? list.FirstOrDefault();
        ShowDetail();
    }

    private void List_Selected(object sender, SelectionChangedEventArgs e) => ShowDetail();

    private void ShowDetail()
    {
        var s = Snips.SelectedItem as SnippetInfo;
        CopyBtn.IsEnabled = EditBtn.IsEnabled = s != null;
        CopyDone.Visibility = Visibility.Collapsed;
        DeleteBtn.Visibility = s != null && s.Local ? Visibility.Visible : Visibility.Collapsed;
        EditText.Text = s == null || s.Local ? "Edit" : "Edit a copy";
        EditBtn.ToolTip = s == null || s.Local ? "Change this snippet" : "This snippet comes from SnipHawk in your browser. Edit a copy that's used on this PC instead.";
        if (s == null) { DetailName.Text = ""; DetailMeta.Text = ""; DetailText.Text = ""; return; }
        DetailName.Text = s.Name;
        var bits = new List<string>();
        if (s.FolderName.Length > 0) bits.Add(s.FolderName);
        if (!s.Local) bits.Add("From SnipHawk");
        if (s.Formatted) bits.Add("Formatted");
        if (s.Auto) bits.Add("Expands as you type");
        if (!s.Active) bits.Add("Off right now");
        DetailMeta.Text = string.Join(" · ", bits);
        DetailText.Text = s.Preview;
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (Snips.SelectedItem is not SnippetInfo s) return;
        if (A.CopySnippet(s))
        {
            CopyDone.Visibility = Visibility.Visible;
            await Task.Delay(1800);
            CopyDone.Visibility = Visibility.Collapsed;
        }
    }

    private void List_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Copy_Click(sender, e);

    private void Reload_Click(object sender, RoutedEventArgs e) => A.Library.Reload();

    /* ------------------------------------------------- your snippets on this PC */

    private void New_Click(object sender, RoutedEventArgs e)
    {
        var s = new LocalSnippet();
        if (SnippetEditor.Edit(this, s, true)) AfterSave(s.Id);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (Snips.SelectedItem is not SnippetInfo info) return;
        if (info.Local)
        {
            var s = LocalSnippets.Get(info.Id);
            if (s == null) return;
            var copy = new LocalSnippet { Id = s.Id, Name = s.Name, Body = s.Body, Html = s.Html, Favorite = s.Favorite, AutoExpand = s.AutoExpand, Tags = s.Tags.ToList(), Note = s.Note };
            if (SnippetEditor.Edit(this, copy, false)) AfterSave(copy.Id);
            return;
        }
        // A SnipHawk snippet: edit a copy kept on this PC (it's used here instead of the browser's).
        using var raw = A.Library.Engine.Raw(info.Id);
        if (raw == null) return;
        var r = raw.RootElement;
        string Str(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
        var mine = new LocalSnippet
        {
            Name = info.Name, Body = Str("body"), Html = Str("html"), Note = Str("note"),
            Favorite = info.Favorite, AutoExpand = info.Auto, Tags = info.Tags.ToList(),
        };
        if (SnippetEditor.Edit(this, mine, true)) AfterSave(mine.Id);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Snips.SelectedItem is not SnippetInfo info || !info.Local) return;
        var replaces = A.Library.ExtensionHas(info.Name);
        var msg = replaces
            ? $"{info.Name} will be deleted from this PC. SnipHawk in your browser has its own {info.Name}, which will be used here again."
            : $"{info.Name} will be deleted from this PC. This can't be undone.";
        if (Dialog.Show(this, "Delete this snippet?", msg, true, "Delete", "Cancel") != "Delete") return;
        LocalSnippets.Delete(info.Id);
        A.Library.RefreshLocal();
    }

    private void AfterSave(string id)
    {
        SearchBox.Text = "";
        A.Library.RefreshLocal();
        var item = A.Library.Snippets.FirstOrDefault(x => x.Id == id);
        if (item != null && Snips.ItemsSource is IEnumerable<SnippetInfo> list)
        {
            var hit = list.FirstOrDefault(x => x.Id == id);
            if (hit != null) { Snips.SelectedItem = hit; Snips.ScrollIntoView(hit); }
        }
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        if (LocalSnippets.All.Count == 0) return;
        var path = Path.Combine(Native.DownloadsFolder(), "SnipHawk Desktop snippets.json");
        try { File.WriteAllText(path, LocalSnippets.BuildPack()); }
        catch (Exception ex) { Dialog.Show(this, "Couldn't save the file", ex.Message); return; }
        var n = LocalSnippets.All.Count;
        var choice = Dialog.Show(this, "Saved for SnipHawk",
            $"Your {n} snippet{(n == 1 ? "" : "s")} from this PC are in \"SnipHawk Desktop snippets.json\" in your Downloads folder.\n\n" +
            "In your browser, open SnipHawk → Backup & restore → Add a snippet pack, and pick that file. They go into a \"From SnipHawk Desktop\" folder; sending them again later updates that folder.",
            "OK", "Show the file");
        if (choice == "Show the file")
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
        }
    }

    private void Picker_Click(object sender, RoutedEventArgs e)
    {
        var pick = PickerWindow.Choose(A.Library.Snippets);
        if (pick != null) { Snips.SelectedItem = pick; Snips.ScrollIntoView(pick); A.CopySnippet(pick); CopyDone.Visibility = Visibility.Visible; }
    }

    /* ------------------------------------------------------------ settings */

    private void LoadSettings()
    {
        _loading = true;
        var s = A.Settings;
        SrcExt.IsChecked = s.Source != "file";
        SrcFile.IsChecked = s.Source == "file";
        FileRow.Visibility = s.Source == "file" ? Visibility.Visible : Visibility.Collapsed;
        FileBox.Text = s.SourceFile;
        SourceHint.Text = s.Source == "file"
            ? "SnipHawk Desktop reads this file, and reads it again whenever it changes."
            : $"Reads the newest file SnipHawk saves in {Library.ExtensionFolder}. In SnipHawk's Settings, turn on \"Keep SnipHawk Desktop up to date\".";
        KeySame.Content = $"Same as SnipHawk ({A.Library.ExtensionHotkey})";
        Check("key", s.Hotkey);
        Check("pick", s.PickerHotkey);
        Check("ins", s.InsertMode);
        Check("theme", s.Theme);
        SkipBrowsers.IsChecked = s.SkipBrowsers;
        StartWin.IsChecked = s.StartWithWindows;
        if (!BlockedBox.IsKeyboardFocused) BlockedBox.Text = string.Join(", ", s.BlockedApps);
        _loading = false;
    }

    private void Check(string group, string value)
    {
        foreach (var rb in FindAll<RadioButton>(PageSettings))
            if (rb.GroupName == group && rb.Tag is string t) rb.IsChecked = string.Equals(t, value, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var x in FindAll<T>(child)) yield return x;
        }
    }

    private void Save()
    {
        A.Settings.Save();
        A.ApplyHotkeys();
        HowTo.Text = $"Type an abbreviation, then press {A.ExpandKey} in any app.";
    }

    private void Source_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (SrcFile.IsChecked == true && string.IsNullOrEmpty(A.Settings.SourceFile)) { ChooseFile_Click(sender, e); LoadSettings(); return; }
        A.Settings.Source = SrcFile.IsChecked == true ? "file" : "extension";
        Save();
        A.Library.Reload();
    }

    private void ChooseFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a SnipHawk backup",
            Filter = "SnipHawk backup (*.json)|*.json|All files (*.*)|*.*",
            InitialDirectory = Directory.Exists(Library.ExtensionFolder) ? Library.ExtensionFolder : Native.DownloadsFolder(),
        };
        if (dlg.ShowDialog(this) != true) return;
        A.Settings.Source = "file";
        A.Settings.SourceFile = dlg.FileName;
        Save();
        A.Library.Reload();
    }

    private void Key_Click(object sender, RoutedEventArgs e) { if (_loading) return; A.Settings.Hotkey = (string)((FrameworkElement)sender).Tag; Save(); }
    private void PickKey_Click(object sender, RoutedEventArgs e) { if (_loading) return; A.Settings.PickerHotkey = (string)((FrameworkElement)sender).Tag; Save(); }
    private void Insert_Click(object sender, RoutedEventArgs e) { if (_loading) return; A.Settings.InsertMode = (string)((FrameworkElement)sender).Tag; Save(); }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        A.Settings.Theme = (string)((FrameworkElement)sender).Tag;
        Save();
        Theme.Apply(A.Settings.Theme);
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        A.Settings.SkipBrowsers = SkipBrowsers.IsChecked == true;
        A.Settings.StartWithWindows = StartWin.IsChecked == true;
        A.Settings.ApplyStartWithWindows();
        Save();
    }

    private void Blocked_LostFocus(object sender, RoutedEventArgs e)
    {
        A.Settings.BlockedApps = BlockedBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant()).Distinct().ToList();
        Save();
    }

    /* ------------------------------------------------------------ on/off */

    private void RefreshState()
    {
        PowerSwitch.IsChecked = !A.Settings.IsPaused;
        PowerText.Text = A.StateText();
        PowerSub.Text = A.Settings.IsPaused ? "Snippets won't expand" : $"Press {A.ExpandKey} after an abbreviation";
    }

    private void PowerSwitch_Click(object sender, RoutedEventArgs e) => A.SetEnabled(PowerSwitch.IsChecked == true);

    private void LogFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppSettings.Folder}\"") { UseShellExecute = true }); } catch { }
    }
}
