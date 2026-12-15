// SnipHawk Desktop — snippets you make on this PC (kept in %APPDATA%\BytehawkStudio\SnipHawk Desktop\my-snippets.json).
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SnipHawkDesktop;

public sealed class LocalSnippet
{
    public string Id { get; set; } = "d_" + Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>Formatting copied from a SnipHawk snippet ("" when there is none).</summary>
    public string Html { get; set; } = "";
    public bool Favorite { get; set; }
    public bool AutoExpand { get; set; }
    public List<string> Tags { get; set; } = new();
    public string Note { get; set; } = "";
    public long Updated { get; set; } = DateTimeOffset.Now.ToUnixTimeMilliseconds();
}

public static class LocalSnippets
{
    public const string FolderId = "f_desktop";
    public const string FolderName = "On this PC";

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static List<LocalSnippet>? _all;

    public static string FilePath => Path.Combine(AppSettings.Folder, "my-snippets.json");

    public static List<LocalSnippet> All
    {
        get
        {
            if (_all != null) return _all;
            try { _all = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<LocalSnippet>>(File.ReadAllText(FilePath), Opts) ?? new() : new(); }
            catch (Exception e) { Log.Write("my-snippets.json unreadable: " + e.Message); _all = new(); }
            return _all;
        }
    }

    public static LocalSnippet? Get(string id) => All.FirstOrDefault(s => s.Id == id);

    public static void Save()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(All, Opts));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Log.Write("my-snippets.json not saved: " + e.Message); }
    }

    public static void Upsert(LocalSnippet s)
    {
        s.Updated = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        int i = All.FindIndex(x => x.Id == s.Id);
        if (i >= 0) All[i] = s; else All.Add(s);
        Save();
    }

    public static void Delete(string id)
    {
        All.RemoveAll(x => x.Id == id);
        Save();
    }

    /// <summary>For tests: start again from an empty list.</summary>
    public static void Reset() => _all = null;

    public static JsonObject ToNode(LocalSnippet s)
    {
        var o = new JsonObject
        {
            ["id"] = s.Id,
            ["name"] = s.Name,
            ["body"] = s.Body,
            ["folderId"] = FolderId,
            ["favorite"] = s.Favorite,
            ["autoExpand"] = s.AutoExpand,
            ["tags"] = new JsonArray(s.Tags.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray()),
            ["updated"] = s.Updated,
        };
        if (s.Html.Length > 0) o["html"] = s.Html;
        if (s.Note.Length > 0) o["note"] = s.Note;
        return o;
    }

    /// <summary>
    /// A SnipHawk pack with your PC snippets, for SnipHawk in the browser (Backup &amp; restore → Import).
    /// Importing it again later updates the same folder instead of adding copies.
    /// </summary>
    public static string BuildPack()
    {
        var pack = new JsonObject
        {
            ["app"] = "SnipHawk",
            ["type"] = "sniphawk-pack",
            ["pack"] = new JsonObject
            {
                ["id"] = "sniphawk-desktop",
                ["name"] = "From SnipHawk Desktop",
                ["version"] = DateTimeOffset.Now.ToUnixTimeSeconds(),
                ["author"] = "SnipHawk Desktop",
                ["updated"] = DateTime.Now.ToString("yyyy-MM-dd"),
            },
            ["snippets"] = new JsonArray(All.Select(s =>
            {
                var o = new JsonObject { ["key"] = s.Id, ["name"] = s.Name, ["body"] = s.Body };
                if (s.Html.Length > 0) o["html"] = s.Html;
                if (s.Tags.Count > 0) o["tags"] = new JsonArray(s.Tags.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray());
                if (s.Note.Length > 0) o["note"] = s.Note;
                return (JsonNode?)o;
            }).ToArray()),
        };
        return pack.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
