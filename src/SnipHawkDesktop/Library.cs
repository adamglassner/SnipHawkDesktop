// SnipHawk Desktop — finds and loads your snippets (from the SnipHawk extension's file, or a backup you choose).
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Threading;

namespace SnipHawkDesktop;

public sealed class Library : IDisposable
{
    public SnipEngine Engine { get; }
    private readonly AppSettings _settings;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _debounce;

    public List<SnippetInfo> Snippets { get; private set; } = new();
    public string LoadedFrom { get; private set; } = "";
    public DateTime LoadedFileTime { get; private set; }
    public string Problem { get; private set; } = "";
    public string ExtensionHotkey { get; private set; } = "Shift+Space";
    public bool CaseSensitive { get; private set; }

    private Dictionary<string, SnippetInfo> _byName = new(StringComparer.OrdinalIgnoreCase);
    private List<SnippetInfo> _auto = new();

    public event Action? Changed;

    public Library(AppSettings settings)
    {
        _settings = settings;
        Engine = new SnipEngine();
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Reload(); };
    }

    public static string ExtensionFolder => Path.Combine(Native.DownloadsFolder(), "SnipHawk backups");
    private static string CachePath => Path.Combine(AppSettings.Folder, "snippets.json");

    /// <summary>The file to read: the newest SnipHawk file in Downloads\SnipHawk backups, or the chosen file.</summary>
    public string? SourcePath()
    {
        if (_settings.Source == "file") return File.Exists(_settings.SourceFile) ? _settings.SourceFile : null;
        var dir = ExtensionFolder;
        if (!Directory.Exists(dir)) return null;
        return new DirectoryInfo(dir).GetFiles("SnipHawk*.json")
            .OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).FirstOrDefault();
    }

    public void Reload()
    {
        Problem = "";
        string? path = SourcePath();
        string? json = null;
        if (path != null)
        {
            json = ReadShared(path);
            if (json != null && !LooksLikeSnipHawk(json)) { Problem = Path.GetFileName(path) + " isn't a SnipHawk backup."; json = null; }
            if (json != null)
            {
                LoadedFrom = path;
                LoadedFileTime = File.GetLastWriteTime(path);
                try { File.WriteAllText(CachePath, json); } catch { }
            }
        }
        if (json == null && File.Exists(CachePath))
        {
            json = ReadShared(CachePath);
            if (path == null && Problem.Length == 0) Problem = _settings.Source == "file" ? "The chosen file isn't there any more, so the last snippets loaded are in use." : "";
        }
        if (json == null) { json = "{\"snippets\":[]}"; LoadedFrom = ""; }

        Apply(json);
        Watch();
        Changed?.Invoke();
    }


    /// <summary>Loads snippets from SnipHawk backup JSON.</summary>
    public void Apply(string json)
    {
        try
        {
            Engine.Load(json);
            var folders = Engine.Folders();
            var list = Engine.List();
            foreach (var s in list)
                s.FolderName = folders.TryGetValue(s.FolderId, out var f) ? f.Name : "";
            Snippets = list;
            using (var st = Engine.Settings())
            {
                ExtensionHotkey = st.RootElement.TryGetProperty("hotkey", out var h) && h.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(h.GetString()) ? h.GetString()! : "Shift+Space";
                CaseSensitive = st.RootElement.TryGetProperty("caseSensitive", out var c) && c.ValueKind == JsonValueKind.True;
            }
            _byName = new Dictionary<string, SnippetInfo>(CaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
            foreach (var s in list.Where(s => s.Active && s.Name.Length > 0))
                _byName.TryAdd(s.Name, s);
            _auto = list.Where(s => s.Active && s.Auto && s.Name.Length > 0).ToList();
            Log.Write($"Loaded {list.Count} snippets from {(LoadedFrom.Length > 0 ? LoadedFrom : "(none)")}");
        }
        catch (Exception e)
        {
            Problem = "Couldn't read your snippets: " + e.Message;
            Log.Write(Problem);
        }
    }

    private static string? ReadShared(string path)
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var r = new StreamReader(fs);
                return r.ReadToEnd();
            }
            catch (IOException) { System.Threading.Thread.Sleep(150); }
            catch { return null; }
        }
        return null;
    }

    private static bool LooksLikeSnipHawk(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            return d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("snippets", out var s) && s.ValueKind == JsonValueKind.Array;
        }
        catch { return false; }
    }

    private void Watch()
    {
        string dir = _settings.Source == "file" ? Path.GetDirectoryName(_settings.SourceFile) ?? "" : ExtensionFolder;
        if (_watcher != null && _watcher.Path.Equals(dir, StringComparison.OrdinalIgnoreCase)) return;
        _watcher?.Dispose();
        _watcher = null;
        try
        {
            if (_settings.Source != "file") Directory.CreateDirectory(dir);
            if (!Directory.Exists(dir)) return;
            _watcher = new FileSystemWatcher(dir, "*.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) => System.Windows.Application.Current?.Dispatcher.InvokeAsync(() => { _debounce.Stop(); _debounce.Start(); });
            _watcher.Changed += h;
            _watcher.Created += h;
            _watcher.Renamed += (_, _) => System.Windows.Application.Current?.Dispatcher.InvokeAsync(() => { _debounce.Stop(); _debounce.Start(); });
        }
        catch (Exception e) { Log.Write("Watch: " + e.Message); }
    }

    public SnippetInfo? ByName(string name) => _byName.TryGetValue(name, out var s) ? s : null;

    /// <summary>
    /// The snippet whose abbreviation ends the typed text, longest first. The abbreviation has to start a word
    /// (or begin with a symbol, like ;sig), so "abrb" doesn't expand "brb".
    /// </summary>
    public (SnippetInfo Snippet, int Length)? MatchAtEnd(string typed, bool autoOnly = false)
    {
        int ws = typed.Length;
        while (ws > 0 && !char.IsWhiteSpace(typed[ws - 1])) ws--;
        string token = typed.Substring(ws);
        for (int i = 0; i < token.Length; i++)
        {
            string cand = token.Substring(i);
            if (i > 0 && char.IsLetterOrDigit(token[i - 1]) && char.IsLetterOrDigit(cand[0])) continue;
            var s = ByName(cand);
            if (s != null && (!autoOnly || s.Auto)) return (s, cand.Length);
        }
        return null;
    }

    public bool HasAuto => _auto.Count > 0;

    public void Dispose() => _watcher?.Dispose();
}
