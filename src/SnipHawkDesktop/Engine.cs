// SnipHawk Desktop — runs SnipHawk's own macro engine (core.js), the same code the browser extension uses.
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Jint;
using Jint.Native;

namespace SnipHawkDesktop;

public sealed class SnippetInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string FolderId { get; set; } = "";
    public bool Favorite { get; set; }
    public bool Auto { get; set; }
    public bool Formatted { get; set; }
    public bool Active { get; set; } = true;
    public string[] Tags { get; set; } = Array.Empty<string>();
    public string Color { get; set; } = "";
    public string Preview { get; set; } = "";
    public bool Private { get; set; }
    // Filled in by the app
    public string FolderName { get; set; } = "";
    public string PreviewOneLine => (Preview ?? "").Replace("\r", "").Replace('\n', ' ');
    public string TagText => Tags.Length == 0 ? "" : string.Join("  ", Tags.Select(t => "#" + t));
    public string MetaText => (FolderName + "   " + TagText).Trim();
    public bool Local => Id.StartsWith("d_", StringComparison.Ordinal);
}

public sealed class FormField
{
    public string Type { get; set; } = "input";
    public string Label { get; set; } = "";
    public string Key { get; set; } = "";
    public string[] Options { get; set; } = Array.Empty<string>();
    public JsonElement Def { get; set; }
    public string Text { get; set; } = "";
    public string DefaultText => Def.ValueKind == JsonValueKind.String ? Def.GetString() ?? "" : "";
}

public sealed class Expansion
{
    public string[] Parts { get; set; } = Array.Empty<string>();
    public string Html { get; set; } = "";
    public int Caret { get; set; } = -1;
    public string Name { get; set; } = "";
    public string? Error { get; set; }
    public string PlainText => string.Join("\t", Parts);
}

/// <summary>What the script engine can ask the app for.</summary>
public sealed class JsHost
{
    public bool ZoneOk(string id) => Zones.Find(id) != null;

    public string ZoneParts(string id, double ms)
    {
        var tz = string.IsNullOrEmpty(id) ? TimeZoneInfo.Local : Zones.Find(id) ?? TimeZoneInfo.Local;
        var utc = DateTimeOffset.FromUnixTimeMilliseconds((long)ms);
        var t = TimeZoneInfo.ConvertTime(utc, tz);
        return JsonSerializer.Serialize(new
        {
            year = t.Year, month = t.Month, day = t.Day, hour = t.Hour, minute = t.Minute, second = t.Second,
            abbr = Zones.Abbreviation(tz, t.DateTime),
        });
    }

    public string LocalZone() => Zones.IanaId(TimeZoneInfo.Local);

    public int NextCounter(string name, double start) => Counters.Next(name, (int)start);
}

public static class Zones
{
    public static TimeZoneInfo? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        try { if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var win) && win != null) return TimeZoneInfo.FindSystemTimeZoneById(win); } catch { }
        return null;
    }

    public static string IanaId(TimeZoneInfo tz)
    {
        if (tz.HasIanaId) return tz.Id;
        return TimeZoneInfo.TryConvertWindowsIdToIanaId(tz.Id, out var iana) && iana != null ? iana : tz.Id;
    }

    private static readonly Dictionary<string, (string Std, string Dst)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["America/New_York"] = ("EST", "EDT"), ["America/Chicago"] = ("CST", "CDT"), ["America/Denver"] = ("MST", "MDT"),
        ["America/Phoenix"] = ("MST", "MST"), ["America/Los_Angeles"] = ("PST", "PDT"), ["America/Anchorage"] = ("AKST", "AKDT"),
        ["Pacific/Honolulu"] = ("HST", "HST"), ["UTC"] = ("UTC", "UTC"), ["Etc/UTC"] = ("UTC", "UTC"), ["Europe/London"] = ("GMT", "BST"),
        ["Europe/Berlin"] = ("CET", "CEST"), ["Europe/Paris"] = ("CET", "CEST"), ["Asia/Kolkata"] = ("IST", "IST"), ["Asia/Tokyo"] = ("JST", "JST"),
        ["Australia/Sydney"] = ("AEST", "AEDT"),
    };

    public static string Abbreviation(TimeZoneInfo tz, DateTime local)
    {
        bool dst = tz.IsDaylightSavingTime(local);
        if (Known.TryGetValue(IanaId(tz), out var k)) return dst ? k.Dst : k.Std;
        string name = dst ? tz.DaylightName : tz.StandardName;
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is >= 2 and <= 4 && words.All(w => char.IsLetter(w[0])))
            return string.Concat(words.Select(w => char.ToUpperInvariant(w[0])));
        var off = tz.GetUtcOffset(local);
        return "GMT" + (off < TimeSpan.Zero ? "-" : "+") + off.ToString(off.Minutes == 0 ? "%h" : @"h\:mm");
    }
}

public sealed class SnipEngine
{
    private readonly Jint.Engine _js;
    private readonly object _gate = new();
    private readonly JsValue _api;

    public SnipEngine()
    {
        _js = new Jint.Engine(o =>
        {
            o.TimeZone = TimeZoneInfo.Local;
            o.Culture = CultureInfo.GetCultureInfo("en-US");
            o.LimitRecursion(400);
            o.TimeoutInterval(TimeSpan.FromSeconds(8));
        });
        _js.SetValue("host", new JsHost());
        foreach (var f in new[] { "js.extras.js", "js.core.js", "js.bridge.js" })
            _js.Execute(Resource(f), f);
        _api = _js.GetValue("SHDesk");
    }

    public static string Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException("Missing resource " + name);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private JsValue Call(string fn, params object?[] args)
    {
        lock (_gate)
        {
            var f = _api.AsObject().Get(fn);
            var v = _js.Invoke(f, args);
            return v.UnwrapIfPromise();
        }
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public int Load(string json) => (int)Call("load", json).AsNumber();

    public List<SnippetInfo> List() => JsonSerializer.Deserialize<List<SnippetInfo>>(Call("list").AsString(), Json) ?? new();

    public Dictionary<string, (string Name, string Parent)> Folders()
    {
        var d = new Dictionary<string, (string, string)>();
        using var doc = JsonDocument.Parse(Call("folders").AsString());
        foreach (var f in doc.RootElement.EnumerateArray())
            d[f.GetProperty("id").GetString() ?? ""] = (f.GetProperty("name").GetString() ?? "", f.GetProperty("parentId").GetString() ?? "");
        return d;
    }

    /// <summary>How a snippet's text reads, with macros in words ("(today's date)").</summary>
    public string Preview(string body) => Call("preview", body).AsString();

    /// <summary>A snippet as SnipHawk stores it (body, html, tags…), or null.</summary>
    public JsonDocument? Raw(string id)
    {
        var j = Call("byId", id).AsString();
        return j.Length == 0 ? null : JsonDocument.Parse(j);
    }

    public JsonDocument Settings() => JsonDocument.Parse(Call("settings").AsString());

    public List<FormField> Fields(string id, bool formatted) =>
        JsonSerializer.Deserialize<List<FormField>>(Call("fields", id, formatted).AsString(), Json) ?? new();

    public Expansion Expand(string id, ExpandOptions o)
    {
        var json = JsonSerializer.Serialize(new
        {
            formatted = o.Formatted,
            clipboard = o.Clipboard,
            clips = o.Clips,
            title = o.Title,
            form = o.Form,
        });
        var result = Call("expand", id, json).AsString();
        return JsonSerializer.Deserialize<Expansion>(result, Json) ?? new Expansion { Error = "empty" };
    }
}

public sealed class ExpandOptions
{
    public bool Formatted { get; set; }
    public string Clipboard { get; set; } = "";
    public string[] Clips { get; set; } = Array.Empty<string>();
    public string Title { get; set; } = "";
    public Dictionary<string, object>? Form { get; set; }
}
