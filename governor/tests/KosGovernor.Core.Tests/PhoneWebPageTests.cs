using System.Text.RegularExpressions;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The iPhone web page's files (governor/src/KosGovernor.Core/Phone/Web/site, embedded in the engine): nothing in them asks anything of
/// another origin, nothing runs inline (the content security policy allows only the page's own files), and text from the PC is never HTML.
/// </summary>
public sealed class PhoneWebPageTests
{
    static readonly string[] Files = ["index.html", "app.js", "app.css", "manifest.webmanifest", "icon-180.png"];

    static string Site()
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "governor"))) dir = Path.GetDirectoryName(dir)!;
        return Path.Combine(dir, @"governor\src\KosGovernor.Core\Phone\Web\site");
    }

    static IEnumerable<(string Name, string Text)> Texts() =>
        Directory.EnumerateFiles(Site()).Where(f => !f.EndsWith(".png", StringComparison.Ordinal)).Select(f => (Path.GetFileName(f), File.ReadAllText(f)));

    [Fact]
    public void The_engine_carries_the_page_and_nothing_else_is_in_its_folder()
    {
        Assert.Equal(Files.Order(), Directory.EnumerateFiles(Site()).Select(Path.GetFileName).Order()!);
        var embedded = typeof(PhoneServer).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("kosweb/", StringComparison.Ordinal)).Select(n => n[7..]);
        Assert.Equal(Files.Order(), embedded.Order());
    }

    /// <summary>Automatic (0) can be seen and chosen on the page too, and what it sends for each choice is the number the PC takes.</summary>
    [Fact]
    public void The_number_of_threads_has_automatic_first_and_sends_its_place()
    {
        var js = File.ReadAllText(Path.Combine(Site(), "app.js"));
        Assert.Contains("seg([t(\"heavy_auto\"), \"1\", \"2\", \"3\", \"4\"], value, enabled, 3, (i) => set(o.key, i))", js);
        Assert.Equal(2, Regex.Matches(js, "heavy_auto: ").Count); // both languages
        foreach (var value in Enumerable.Range(0, 5)) Assert.Null(PhoneOptions.Apply(new GovernorConfig(), "heavyThreads", value));
    }

    [Fact]
    public void The_page_asks_nothing_of_another_origin()
    {
        foreach (var (name, text) in Texts())
        {
            Assert.Empty(Problems(text).Select(p => $"{name}: {p}"));
        }
    }

    [Theory]
    [InlineData("<script src=\"https://cdn.example/x.js\"></script>")]
    [InlineData("<link rel=\"stylesheet\" href=\"//fonts.example/a.css\">")]
    [InlineData("fetch('/api')")]
    [InlineData("new XMLHttpRequest()")]
    [InlineData("navigator.sendBeacon('/x')")]
    [InlineData("new WebSocket(\"wss://kos.example/ws\")")]
    [InlineData("body { background: url(/x.png) }")]
    [InlineData("@import \"x.css\";")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<div onclick=\"go()\"></div>")]
    [InlineData("<p style=\"color:red\"></p>")]
    [InlineData("<style>p{}</style>")]
    [InlineData("el.innerHTML = name")]
    [InlineData("el.insertAdjacentHTML('beforeend', x)")]
    [InlineData("eval(x)")]
    [InlineData("new Function('return 1')")]
    [InlineData("import('./x.js')")]
    [InlineData("new EventSource('/e')")]
    [InlineData("<img src=\"http://192.168.1.2/x.png\">")]
    [InlineData("<form action=\"/x\"></form>")]
    public void Each_kind_of_outside_request_or_inline_code_is_caught(string line)
    {
        Assert.NotEmpty(Problems(line));
    }

    /// <summary>What in a file would reach another origin, run inline, or turn text into HTML.</summary>
    static List<string> Problems(string text)
    {
        var rules = new (string Pattern, string Why)[]
        {
            (@"(?i)\b(https?|wss?|ftp)://[\w\[]", "an absolute address"),
            (@"(?i)(src|href|action)\s*=\s*[""']?//", "a protocol-relative address"),
            (@"\bfetch\s*\(", "fetch"),
            (@"\bXMLHttpRequest\b", "XMLHttpRequest"),
            (@"\bsendBeacon\b", "sendBeacon"),
            (@"\bEventSource\b", "EventSource"),
            (@"\bimport\s*\(|\bimportScripts\b|^\s*import\s", "a module import"),
            (@"(?i)@import\b", "a CSS import"),
            (@"(?i)(?<!\w)url\(\s*(?!['""]?data:)", "a CSS url() that isn't data:"),
            (@"(?i)<script(?![^>]*\bsrc\s*=)[^>]*>", "an inline script"),
            (@"(?i)<[a-z][^>]*\son[a-z]+\s*=", "an inline event handler"),
            (@"(?i)<[a-z][^>]*\sstyle\s*=", "an inline style"),
            (@"(?i)<style\b", "a style block"),
            (@"(?i)<form\b", "a form"),
            (@"\.(innerHTML|outerHTML)\b|insertAdjacentHTML|document\.write", "text as HTML"),
            (@"\beval\s*\(|new\s+Function\b", "code from a string"),
        };
        return rules.Where(r => Regex.IsMatch(text, r.Pattern, RegexOptions.Multiline)).Select(r => r.Why).ToList();
    }

    [Fact]
    public void Every_text_of_the_page_is_in_both_languages_with_the_same_placeholders()
    {
        var js = File.ReadAllText(Path.Combine(Site(), "app.js"));
        var table = js[js.IndexOf("const STR = {", StringComparison.Ordinal)..];
        table = table[..table.IndexOf("\n  };", StringComparison.Ordinal)];
        var en = Strings(table[table.IndexOf("en: {", StringComparison.Ordinal)..table.IndexOf("pt: {", StringComparison.Ordinal)]);
        var pt = Strings(table[table.IndexOf("pt: {", StringComparison.Ordinal)..]);
        Assert.True(en.Count > 100, $"{en.Count} texts read");
        Assert.Equal(en.Keys.Order(), pt.Keys.Order());
        foreach (var (key, text) in en)
            Assert.True(Placeholders(text) == Placeholders(pt[key]), $"{key}: \"{text}\" / \"{pt[key]}\"");

        static Dictionary<string, string> Strings(string block) =>
            Regex.Matches(block, @"\b([a-z][a-z0-9_]*):\s*""((?:[^""\\]|\\.)*)""").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        static string Placeholders(string text) => string.Join(",", Regex.Matches(text, @"%\d").Select(m => m.Value).Order());
    }

    [Fact]
    public void Every_text_the_page_asks_for_is_in_its_table()
    {
        var js = File.ReadAllText(Path.Combine(Site(), "app.js"));
        var table = js[js.IndexOf("en: {", StringComparison.Ordinal)..js.IndexOf("pt: {", StringComparison.Ordinal)];
        // every whole key inside t(...), t(on ? "a" : "b") too; t("effect_" + name) builds one from a list
        var asked = Regex.Matches(js, @"\bt\(([^()]*)\)").SelectMany(c => Regex.Matches(c.Groups[1].Value, @"""([A-Za-z0-9_]+)""(?!\s*\+)"))
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(asked.Count > 50, $"{asked.Count} keys asked for");
        Assert.Equal([], asked.Where(k => !Regex.IsMatch(table, $@"\b{k}:\s*""")));
    }

    [Fact]
    public void Every_device_refusal_of_the_engine_has_its_own_text()
    {
        // the codes the engine sends (its source) and the ones the docs promise: the same four
        var doc = File.ReadAllText(Path.Combine(Site(), @"..\..\..\..\..\..\docs\phone-api.md"));
        var engine = File.ReadAllText(Path.Combine(Site(), @"..\..\PhonePeripheralHost.cs"));
        var codes = Regex.Matches(doc, @"`(device-[a-z-]+)`").Select(m => m.Groups[1].Value).Distinct().Order().ToList();
        Assert.Equal(codes, Regex.Matches(engine, @"""(device-[a-z-]+)""").Select(m => m.Groups[1].Value).Distinct().Order());
        Assert.Equal(4, codes.Count);
        var js = File.ReadAllText(Path.Combine(Site(), "app.js"));
        Assert.All(codes, c => Assert.Matches($@"""{c}"":\s*""reply_", js));
    }

    [Fact]
    public void The_socket_is_the_pages_own_host()
    {
        var js = File.ReadAllText(Path.Combine(Site(), "app.js"));
        Assert.Single(Regex.Matches(js, @"new\s+WebSocket\s*\("));
        // every ws/wss scheme in the page is followed by the page's own host and /ws: never another address
        var lines = js.Split('\n').Where(l => Regex.IsMatch(l, @"[""']wss?://")).ToList();
        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Matches(@"[""']ws://[""']\)\s*\+\s*location\.host\s*\+\s*[""']/ws[""']", l));
    }
}
