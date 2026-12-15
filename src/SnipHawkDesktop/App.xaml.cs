// SnipHawk Desktop — your SnipHawk snippets in every Windows app. © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SnipHawkDesktop;

public partial class App : Application
{
    public static App Me => (App)Current;
    public AppSettings Settings { get; private set; } = new();
    public Library Library { get; private set; } = null!;
    public KeyWatcher Watcher { get; private set; } = null!;
    public ClipWatcher Clips { get; } = new();
    public bool HookWorks { get; private set; }

    private Forms.NotifyIcon? _tray;
    private Forms.ToolStripMenuItem? _pauseItem;
    private MainWindow? _main;
    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private bool _running;
    private readonly DispatcherTimer _pauseTimer = new() { Interval = TimeSpan.FromSeconds(20) };

    public static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox" };

    public event Action? StateChanged;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) => { Log.Write("Unhandled: " + ex.Exception); ex.Handled = true; };
        var args = e.Args;

        if (args.Length >= 2 && args[0] == "--self-test")
        {
            int failures = await SelfTest.Run(args[1]);
            Shutdown(failures);
            return;
        }
        if (args.Length >= 2 && args[0] == "--screenshots")
        {
            Theme.Apply("light");
            Settings = new AppSettings { Source = "file" };
            Library = new Library(Settings);
            await Screens.Capture(args[1]);
            Shutdown(0);
            return;
        }

        _single = new Mutex(true, "BytehawkStudio.SnipHawkDesktop", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "BytehawkStudio.SnipHawkDesktop.Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown(0);
            return;
        }
        new Thread(() =>
        {
            while (_showSignal.WaitOne()) Dispatcher.InvokeAsync(() => ShowMain());
        }) { IsBackground = true }.Start();

        Settings = AppSettings.Load();
        Theme.Apply(Settings.Theme);
        Settings.ApplyStartWithWindows();

        Library = new Library(Settings);
        Library.Reload();
        Library.Changed += ApplyHotkeys;

        Watcher = new KeyWatcher(Library, AllowedIn);
        ApplyHotkeys();
        HookWorks = Watcher.Start();
        Watcher.Triggered += ev => _ = RunSnippet(ev.Snippet, ev.Length, ev.Window, ev.Delimiter);
        Watcher.PickerRequested += h => Dispatcher.InvokeAsync(() => OpenPicker(h));
        Clips.Start();

        SetUpTray();
        _pauseTimer.Tick += (_, _) => { if (Settings.PausedUntil is DateTime d && d <= DateTime.Now) { Settings.PausedUntil = null; Settings.Save(); NotifyState(); } };
        _pauseTimer.Start();

        if (!args.Contains("--hidden")) ShowMain();
        Log.Write($"Started {Version} (keyboard watcher {(HookWorks ? "on" : "NOT available")})");
    }

    public static string Version
    {
        get
        {
            var v = typeof(App).Assembly.GetName().Version;
            return v == null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public Hotkey ExpandKey => Hotkey.Parse(string.IsNullOrEmpty(Settings.Hotkey) ? Library.ExtensionHotkey : Settings.Hotkey, new Hotkey(Mods.Shift, 0x20));

    public void ApplyHotkeys()
    {
        if (Watcher == null) return;
        Watcher.Trigger = ExpandKey;
        Watcher.Picker = Hotkey.Parse(Settings.PickerHotkey, new Hotkey(Mods.Ctrl | Mods.Shift, 0x20));
    }

    private bool AllowedIn(IntPtr hwnd)
    {
        if (Settings.IsPaused || _running) return false;
        var app = Native.ProcessName(hwnd);
        if (app == "sniphawkdesktop") return false;
        if (Settings.SkipBrowsers && Browsers.Contains(app)) return false;
        return !Settings.BlockedApps.Any(b => string.Equals(b.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase), app, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Expands a snippet into the window you were typing in.</summary>
    public async Task RunSnippet(SnippetInfo s, int deleteLength, IntPtr hwnd, string? delimiter)
    {
        if (_running) return;
        _running = true;
        Watcher.Busy = true;
        try
        {
            await Inserter.ReleaseModifiers();
            Dictionary<string, object>? form = null;
            var fields = Library.Engine.Fields(s.Id, true);
            if (fields.Count > 0)
            {
                form = FormWindow.Ask(s.Name, fields);
                Native.SetForegroundWindow(hwnd);
                await Task.Delay(180);
                if (form == null)
                {
                    if (delimiter != null) Inserter.TypeText(delimiter);
                    return;
                }
            }
            var x = Library.Engine.Expand(s.Id, new ExpandOptions
            {
                Formatted = true,
                Clipboard = Inserter.ClipboardText(),
                Clips = Clips.Items,
                Title = Native.WindowTitle(hwnd),
                Form = form,
            });
            if (x.Error != null) { Log.Write($"Couldn't expand {s.Name}: {x.Error}"); return; }
            if (deleteLength > 0) { Inserter.Tap(0x08, deleteLength); await Task.Delay(30); }
            await Inserter.Insert(x, Settings.InsertMode, Native.ProcessName(hwnd));
            if (delimiter != null) Inserter.TypeText(delimiter);
        }
        catch (Exception ex) { Log.Write($"Expanding {s.Name}: {ex}"); }
        finally
        {
            Watcher.Busy = false;
            Watcher.Clear();
            _running = false;
        }
    }

    /// <summary>Expands a snippet to the clipboard (the Copy button).</summary>
    public bool CopySnippet(SnippetInfo s)
    {
        Dictionary<string, object>? form = null;
        var fields = Library.Engine.Fields(s.Id, true);
        if (fields.Count > 0)
        {
            form = FormWindow.Ask(s.Name, fields);
            if (form == null) return false;
        }
        var x = Library.Engine.Expand(s.Id, new ExpandOptions { Formatted = true, Clipboard = Inserter.ClipboardText(), Clips = Clips.Items, Form = form });
        if (x.Error != null) return false;
        Inserter.Copy(x.PlainText, x.Parts.Length == 1 ? x.Html : "");
        return true;
    }

    public void OpenPicker(IntPtr target)
    {
        var pick = PickerWindow.Choose(Library.Snippets);
        if (pick == null) { Native.SetForegroundWindow(target); return; }
        Native.SetForegroundWindow(target);
        Dispatcher.InvokeAsync(async () => { await Task.Delay(150); await RunSnippet(pick, 0, target, null); });
    }

    public void ShowMain()
    {
        if (_main == null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => _main = null;
        }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public void SetPaused(bool paused, int minutes = 60)
    {
        Settings.PausedUntil = paused ? DateTime.Now.AddMinutes(minutes) : null;
        if (!paused) Settings.Enabled = true;
        Settings.Save();
        NotifyState();
    }

    public void SetEnabled(bool on)
    {
        Settings.Enabled = on;
        if (on) Settings.PausedUntil = null;
        Settings.Save();
        NotifyState();
    }

    public void NotifyState()
    {
        if (_tray != null)
        {
            _tray.Text = Settings.IsPaused ? "SnipHawk Desktop (paused)" : "SnipHawk Desktop";
            if (_pauseItem != null) _pauseItem.Text = Settings.IsPaused ? "Turn back on" : "Pause for an hour";
        }
        StateChanged?.Invoke();
    }

    public string StateText()
    {
        if (!Settings.Enabled) return "SnipHawk is off";
        if (Settings.PausedUntil is DateTime d && d > DateTime.Now) return "Paused until " + d.ToString("h:mm tt");
        return "SnipHawk is on";
    }

    private void SetUpTray()
    {
        System.Drawing.Icon icon;
        using (var s = typeof(App).Assembly.GetManifestResourceStream("SnipHawk.ico")!) icon = new System.Drawing.Icon(s);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open SnipHawk Desktop", null, (_, _) => ShowMain());
        menu.Items.Add("Snippet picker", null, (_, _) => OpenPicker(Native.GetForegroundWindow()));
        _pauseItem = new Forms.ToolStripMenuItem("Pause for an hour", null, (_, _) => SetPaused(!Settings.IsPaused));
        menu.Items.Add(_pauseItem);
        menu.Items.Add("Reload snippets", null, (_, _) => Library.Reload());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());
        _tray = new Forms.NotifyIcon { Icon = icon, Visible = true, ContextMenuStrip = menu, Text = "SnipHawk Desktop" };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowMain(); };
        NotifyState();
    }

    public void TrayTip()
    {
        if (Settings.TrayTipShown || _tray == null) return;
        Settings.TrayTipShown = true;
        Settings.Save();
        _tray.ShowBalloonTip(4000, "SnipHawk Desktop is still on", "It keeps working in the background. Click the hawk by the clock to open it.", Forms.ToolTipIcon.None);
    }

    public void ExitApp()
    {
        try { Watcher?.Dispose(); Clips.Dispose(); Library?.Dispose(); } catch { }
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        Shutdown(0);
    }
}
