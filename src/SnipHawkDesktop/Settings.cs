// SnipHawk Desktop — settings and counters, saved in %APPDATA%\BytehawkStudio\SnipHawk Desktop. © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace SnipHawkDesktop;

public sealed class AppSettings
{
    /// <summary>"extension" (the file SnipHawk keeps in Downloads\SnipHawk backups) or "file".</summary>
    public string Source { get; set; } = "extension";
    public string SourceFile { get; set; } = "";
    /// <summary>"" = the same key as the SnipHawk extension, or "Shift+Space", "Ctrl+Space", "Tab"…</summary>
    public string Hotkey { get; set; } = "";
    public string PickerHotkey { get; set; } = "Ctrl+Shift+Space";
    public bool Enabled { get; set; } = true;
    public DateTime? PausedUntil { get; set; }
    /// <summary>Chrome, Edge and Firefox already have the SnipHawk extension, so let it handle them.</summary>
    public bool SkipBrowsers { get; set; } = true;
    /// <summary>"auto", "paste" or "type".</summary>
    public string InsertMode { get; set; } = "auto";
    public bool StartWithWindows { get; set; } = true;
    public List<string> BlockedApps { get; set; } = new();
    public string Theme { get; set; } = "system";
    public bool TrayTipShown { get; set; }

    public static string Folder
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("SNIPHAWK_DESKTOP_DATA");
            var dir = !string.IsNullOrEmpty(env) ? env : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BytehawkStudio", "SnipHawk Desktop");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static AppSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Opts) ?? new(); }
        catch (Exception e) { Log.Write("Settings unreadable: " + e.Message); }
        return new AppSettings();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts)); }
        catch (Exception e) { Log.Write("Settings not saved: " + e.Message); }
    }

    public bool IsPaused => !Enabled || (PausedUntil is DateTime d && d > DateTime.Now);

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public void ApplyStartWithWindows()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            var exe = Environment.ProcessPath ?? "";
            if (StartWithWindows && exe.Length > 0) k.SetValue("SnipHawk Desktop", $"\"{exe}\" --hidden");
            else if (k.GetValue("SnipHawk Desktop") != null) k.DeleteValue("SnipHawk Desktop", false);
        }
        catch (Exception e) { Log.Write("Start with Windows: " + e.Message); }
    }
}

/// <summary>[[%counter(Name)]] numbers, kept between runs.</summary>
public static class Counters
{
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(AppSettings.Folder, "counters.json");

    public static int Next(string name, int start)
    {
        lock (Gate)
        {
            Dictionary<string, int> all;
            try { all = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(FilePath)) ?? new() : new(); }
            catch { all = new(); }
            var key = name.Trim().ToLowerInvariant();
            int n = all.TryGetValue(key, out var last) ? last + 1 : start;
            all[key] = n;
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(all)); } catch { }
            return n;
        }
    }
}

public static class Log
{
    private static readonly object Gate = new();
    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                var path = Path.Combine(AppSettings.Folder, "sniphawk-desktop.log");
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd h:mm:ss tt") + "  " + line + Environment.NewLine);
            }
        }
        catch { }
    }
}
