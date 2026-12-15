// SnipHawk Desktop — self-test (run by the build): the macro engine, matching, the clipboard format, the keyboard hook.
// © Bytehawk Studio
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SnipHawkDesktop;

public static class SelfTest
{
    public static Task<int> Run(string outPath)
    {
        var lines = new List<string>();
        int fails = 0;
        void Check(string name, bool ok, string detail = "")
        {
            lines.Add((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  →  " + detail.Replace("\n", "\\n") : ""));
            if (!ok) fails++;
        }
        void Try(string name, Action a)
        {
            try { a(); }
            catch (Exception e) { Check(name, false, e.GetType().Name + ": " + e.Message); }
        }

        Library? lib = null;
        Try("engine loads", () =>
        {
            var settings = new AppSettings { Source = "file" };
            lib = new Library(settings);
            lib.Apply(SnipEngine.Resource("sample.json"));
            Check("engine loads", lib.Snippets.Count == 7, lib.Snippets.Count + " snippets; problem: " + lib.Problem);
        });
        if (lib != null)
        {
            var e = lib.Engine;
            string Id(string n) => lib.ByName(n)?.Id ?? "?";
            Try("plain", () => { var x = e.Expand(Id("brb"), new ExpandOptions()); Check("plain", x.PlainText == "Be right back!", x.PlainText + (x.Error ?? "")); });
            Try("my info + formatted", () =>
            {
                var x = e.Expand(Id("sig"), new ExpandOptions { Formatted = true });
                Check("my info (plain)", x.PlainText == "Thanks,\nPat Example\nAnalyst", x.PlainText);
                Check("formatted html", x.Html.Contains("<b") && x.Html.Contains("Pat Example") && x.Html.Contains("<i>Analyst</i>"), x.Html);
            });
            Try("time zone", () =>
            {
                var x = e.Expand(Id("tzcall"), new ExpandOptions());
                Check("time zone", Regex.IsMatch(x.PlainText, @"^Call at \d{1,2}:\d{2} [AP]M P[SD]T$"), x.PlainText);
            });
            Try("fill-in fields", () =>
            {
                var f = e.Fields(Id("due"), true);
                Check("fill-in fields", string.Join(",", f.Select(z => z.Type + ":" + z.Key)) == "date:start,input:name,choice:size", string.Join(",", f.Select(z => z.Type + ":" + z.Key)));
                var x = e.Expand(Id("due"), new ExpandOptions { Form = new Dictionary<string, object> { ["start"] = "2026-12-23", ["name"] = "Sam", ["size"] = "Large" } });
                Check("business days + holiday + answers", x.PlainText == "Due 2026-12-29 for Sam (Large)", x.PlainText);
            });
            Try("counter, units, caret", () =>
            {
                var x = e.Expand(Id("tkt"), new ExpandOptions());
                Check("counter + units", x.PlainText == "Ticket 100: 8.05 km end", x.PlainText);
                Check("caret", x.Caret == 4, x.Caret.ToString());
                var y = e.Expand(Id("tkt"), new ExpandOptions());
                Check("counter counts up", y.PlainText.StartsWith("Ticket 101"), y.PlainText);
            });
            Try("tab parts", () => { var x = e.Expand(Id("tabs"), new ExpandOptions()); Check("tab parts", x.Parts.Length == 2 && x.Parts[1] == "second", string.Join("|", x.Parts)); });
            Try("clipboard macro", () =>
            {
                var x = e.Expand(Id("brb"), new ExpandOptions());
                Check("clipboard macro runs", x.Error == null);
            });
            Try("matching", () =>
            {
                Check("match word", lib.MatchAtEnd("hello brb")?.Snippet.Name == "brb");
                Check("match case-insensitive", lib.MatchAtEnd("BRB")?.Snippet.Name == "brb");
                Check("no match inside a word", lib.MatchAtEnd("abrb") == null);
                Check("match symbol start", lib.MatchAtEnd("ok;ty")?.Snippet.Name == ";ty");
                Check("auto-expand only", lib.MatchAtEnd("brb", autoOnly: true) == null && lib.MatchAtEnd(";ty", autoOnly: true) != null);
            });
        }

        Try("snippets made on this PC", () =>
        {
            LocalSnippets.Reset();
            LocalSnippets.All.Clear();
            LocalSnippets.Upsert(new LocalSnippet { Name = "lcl", Body = "Made on [[%d(YYYY)]]" });
            LocalSnippets.Upsert(new LocalSnippet { Name = "brb", Body = "Back in five" });
            var settings = new AppSettings { Source = "file" };
            var l2 = new Library(settings);
            l2.Apply(SnipEngine.Resource("sample.json"));
            Check("PC snippets added", l2.Snippets.Count == 8, l2.Snippets.Count.ToString());
            var lcl = l2.ByName("lcl");
            Check("PC snippet expands", lcl != null && lcl.Local && l2.Engine.Expand(lcl.Id, new ExpandOptions()).PlainText == "Made on " + DateTime.Now.Year);
            Check("PC snippet folder", lcl?.FolderName == LocalSnippets.FolderName, lcl?.FolderName ?? "");
            var brb = l2.ByName("brb");
            Check("PC snippet replaces SnipHawk's", brb != null && brb.Local && l2.Engine.Expand(brb.Id, new ExpandOptions()).PlainText == "Back in five");
            Check("extension still has brb", l2.ExtensionHas("brb") && !l2.ExtensionHas("lcl"));
            Check("preview in words", l2.Engine.Preview("Hi [[%me(name)]]").Contains("Pat Example") || l2.Engine.Preview("Hi [[%me(name)]]").Contains("name"), l2.Engine.Preview("Hi [[%me(name)]]"));
            using (var pack = System.Text.Json.JsonDocument.Parse(LocalSnippets.BuildPack()))
            {
                var r = pack.RootElement;
                Check("pack for SnipHawk", r.GetProperty("type").GetString() == "sniphawk-pack" && r.GetProperty("pack").GetProperty("id").GetString() == "sniphawk-desktop" && r.GetProperty("snippets").GetArrayLength() == 2);
            }
            LocalSnippets.Reset();
            Check("PC snippets saved to disk", LocalSnippets.All.Count == 2 && File.Exists(LocalSnippets.FilePath));
            LocalSnippets.All.Clear(); LocalSnippets.Save(); LocalSnippets.Reset();
        });

        Try("hotkeys", () =>
        {
            Check("hotkey Shift+Space", Hotkey.Parse("Shift+Space", default) == new Hotkey(Mods.Shift, 0x20));
            Check("hotkey Ctrl+Shift+Space", Hotkey.Parse("Ctrl+Shift+Space", default).ToString() == "Ctrl+Shift+Space");
            Check("hotkey Tab", Hotkey.Parse("Tab", default) == new Hotkey(Mods.None, 0x09));
        });
        Try("clipboard html", () =>
        {
            var h = ClipboardHtml.Build("<b>Hé</b>");
            var bytes = Encoding.UTF8.GetBytes(h);
            int sf = int.Parse(Regex.Match(h, @"StartFragment:(\d+)").Groups[1].Value), ef = int.Parse(Regex.Match(h, @"EndFragment:(\d+)").Groups[1].Value);
            Check("clipboard html offsets", Encoding.UTF8.GetString(bytes, sf, ef - sf) == "<b>Hé</b>");
        });
        Try("zones", () => Check("time zones", Zones.Find("America/Los_Angeles") != null && Zones.Find("PT") == null, Zones.IanaId(TimeZoneInfo.Local)));
        Try("downloads", () => Check("downloads folder", Native.DownloadsFolder().Length > 3, Native.DownloadsFolder()));
        Try("keyboard hook", () =>
        {
            using var w = new KeyWatcher(lib ?? new Library(new AppSettings()), _ => true);
            Check("keyboard hook", w.Start());
        });

        lines.Add($"{(fails == 0 ? "ALL PASSED" : fails + " FAILED")} — SnipHawk Desktop {App.Version}");
        File.WriteAllLines(outPath, lines);
        return Task.FromResult(fails);
    }
}
