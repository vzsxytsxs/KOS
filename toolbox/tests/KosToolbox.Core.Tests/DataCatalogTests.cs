using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// <c>data/</c> is the one place the catalog entries are written (Phase 3 item 1): the JSON files must follow <c>data/schema/tweaks.schema.json</c>, and the generated C#
/// must be what <c>data/Generate-Catalog.ps1</c> makes of them. (That a migrated entry is the same entry as before is <see cref="CatalogGoldenTests"/>.)
/// </summary>
public class DataCatalogTests
{
    static string Repo() => Path.GetDirectoryName(ImageImportTests.ImageRoot())!;
    internal static string DataDir() => Path.Combine(Repo(), "data");
    static string Generator() => Path.Combine(DataDir(), "Generate-Catalog.ps1");
    /// <summary>The category files (order.json is the display order, not a category).</summary>
    static IEnumerable<string> DataFiles() => Directory.GetFiles(Path.Combine(DataDir(), "tweaks"), "*.json").Where(f => Path.GetFileName(f) != "order.json");
    static JsonElement Schema() => JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir(), "schema", "tweaks.schema.json"))).RootElement;

    // ---------- a small JSON Schema validator: exactly the keywords the schema uses ----------

    /// <summary>The problems of <paramref name="value"/> against <paramref name="schema"/> (empty = valid). Understands $ref (#/$defs/...), type, const, enum, required, properties,
    /// additionalProperties (false or a schema), items, minItems, minLength and pattern; any other keyword except the annotations is an error, so the schema cannot quietly say more than is checked.</summary>
    internal static List<string> Validate(JsonElement value, JsonElement schema, JsonElement root, string at = "$")
    {
        var errors = new List<string>();
        static string Kind(JsonElement e) => e.ValueKind switch { JsonValueKind.Object => "object", JsonValueKind.Array => "array", JsonValueKind.String => "string", JsonValueKind.Number => "number", JsonValueKind.True or JsonValueKind.False => "boolean", _ => "null" };
        var known = new HashSet<string> { "$ref", "type", "const", "enum", "required", "properties", "additionalProperties", "items", "minItems", "minLength", "pattern", "oneOf", "$schema", "$id", "$defs", "title", "description" };
        foreach (var p in schema.EnumerateObject()) if (!known.Contains(p.Name)) errors.Add($"{at}: the schema uses the keyword '{p.Name}', which the validator does not check");

        if (schema.TryGetProperty("$ref", out var r))
        {
            errors.AddRange(Validate(value, Resolve(r.GetString()!, root), root, at));
        }
        if (schema.TryGetProperty("type", out var t))
        {
            var allowed = t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString()!).ToList() : new List<string> { t.GetString()! };
            if (!allowed.Contains(Kind(value))) { errors.Add($"{at}: expected {string.Join(" or ", allowed)}, found {Kind(value)}"); return errors; }
        }
        if (schema.TryGetProperty("oneOf", out var branches))
        {
            // the branch whose properties.type.const is the value's own "type": its errors say which rule was broken
            string? Discriminator(JsonElement b) => b.TryGetProperty("$ref", out var rr) ? Discriminator(Resolve(rr.GetString()!, root)) : b.TryGetProperty("properties", out var bp) && bp.TryGetProperty("type", out var bt) && bt.TryGetProperty("const", out var bc) ? bc.GetString() : null;
            var own = value.ValueKind == JsonValueKind.Object && value.TryGetProperty("type", out var vt) ? vt.GetString() : null;
            var branch = branches.EnumerateArray().Where(b => own is not null && Discriminator(b) == own).Cast<JsonElement?>().FirstOrDefault();
            if (branch is null) errors.Add($"{at}: its 'type' ({own ?? "missing"}) is none of: {string.Join(", ", branches.EnumerateArray().Select(Discriminator))}");
            else errors.AddRange(Validate(value, branch.Value, root, at));
        }
        if (schema.TryGetProperty("const", out var c) && c.GetRawText() != value.GetRawText()) errors.Add($"{at}: must be {c}");
        if (schema.TryGetProperty("enum", out var en) && !en.EnumerateArray().Any(x => x.GetRawText() == value.GetRawText())) errors.Add($"{at}: {value} is not one of {en}");
        if (value.ValueKind == JsonValueKind.String)
        {
            if (schema.TryGetProperty("minLength", out var ml) && value.GetString()!.Length < ml.GetInt32()) errors.Add($"{at}: shorter than {ml}");
            if (schema.TryGetProperty("pattern", out var pat) && !Regex.IsMatch(value.GetString()!, pat.GetString()!)) errors.Add($"{at}: does not match {pat}");
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("minItems", out var mi) && value.GetArrayLength() < mi.GetInt32()) errors.Add($"{at}: fewer than {mi} items");
            if (schema.TryGetProperty("items", out var items)) { var i = 0; foreach (var x in value.EnumerateArray()) errors.AddRange(Validate(x, items, root, $"{at}[{i++}]")); }
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            var props = schema.TryGetProperty("properties", out var pr) ? pr : default;
            if (schema.TryGetProperty("required", out var req))
                foreach (var name in req.EnumerateArray()) if (!value.TryGetProperty(name.GetString()!, out _)) errors.Add($"{at}: missing '{name.GetString()}'");
            foreach (var p in value.EnumerateObject())
            {
                if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty(p.Name, out var ps)) errors.AddRange(Validate(p.Value, ps, root, $"{at}.{p.Name}"));
                else if (schema.TryGetProperty("additionalProperties", out var ap))
                {
                    if (ap.ValueKind == JsonValueKind.False) errors.Add($"{at}: '{p.Name}' is not allowed here");
                    else if (ap.ValueKind == JsonValueKind.Object) errors.AddRange(Validate(p.Value, ap, root, $"{at}.{p.Name}"));
                }
            }
        }
        return errors;
    }

    static JsonElement Resolve(string reference, JsonElement root)
    {
        var target = root;
        foreach (var part in reference.TrimStart('#', '/').Split('/')) target = target.GetProperty(part);
        return target;
    }

    static List<string> ValidateText(string json) { var s = Schema(); return Validate(JsonDocument.Parse(json).RootElement, s, s); }

    [Fact]
    public void EveryDataFileFollowsTheSchema()
    {
        Assert.NotEmpty(DataFiles());
        foreach (var f in DataFiles()) Assert.True(ValidateText(File.ReadAllText(f)) is { Count: 0 } e, f + "\n" + string.Join("\n", ValidateText(File.ReadAllText(f))));
    }

    [Fact]
    public void TheValidatorRefusesWhatTheSchemaForbids()
    {
        // a validator that accepts everything would make the test above worthless: each of these breaks one rule of the schema and must be refused
        var good = File.ReadAllText(Path.Combine(DataDir(), "tweaks", "services.json"));
        Assert.Empty(ValidateText(good));
        var cases = new (string Name, string Old, string New, string Expect)[]
        {
            ("a missing required property", "\"friendly\": \"Credential Manager\",", "", "missing 'friendly'"),
            ("a property the schema does not list", "\"service\": \"VaultSvc\",", "\"service\": \"VaultSvc\", \"surprise\": 1,", "'surprise' is not allowed"),
            ("a start type that does not exist", "\"kosDefault\": \"manual\",\n      \"windowsDefault\": \"manual\",\n      \"starts\": [\"manual\", \"disabled\"]", "\"kosDefault\": \"sometimes\",\n      \"windowsDefault\": \"manual\",\n      \"starts\": [\"manual\", \"disabled\"]", "is not one of"),
            ("an entry type that does not exist", "\"type\": \"service-choice\"", "\"type\": \"toggle\"", "is none of"),
            ("a single option", "\"starts\": [\"manual\", \"disabled\"]", "\"starts\": [\"manual\"]", "fewer than"),
            ("a bad category name", "\"category\": \"Services\"", "\"category\": \"services\"", "does not match"),
            ("an empty description", "\"description\": \"Stores saved", "\"description\": \"\", \"x0\": \"Stores saved", "shorter than"),
        };
        foreach (var (name, old, @new, expect) in cases)
        {
            var text = good.Replace("\r\n", "\n");
            Assert.True(text.Contains(old), $"{name}: the sample text to break was not found");
            var errors = ValidateText(text.Replace(old, @new));
            Assert.True(errors.Any(e => e.Contains(expect)), $"{name}: expected an error containing '{expect}', got: {string.Join(" | ", errors)}");
        }
    }

    [Fact]
    public void TheSemanticRulesTheSchemaCannotSayHold()
    {
        foreach (var f in DataFiles())
        {
            var root = JsonDocument.Parse(File.ReadAllText(f)).RootElement;
            var groups = root.TryGetProperty("groups", out var g) ? g.EnumerateObject().Select(x => x.Name).ToHashSet() : new HashSet<string>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var types = root.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("type").GetString()).Distinct().ToList();
            Assert.True(types.Count == 1, $"{Path.GetFileName(f)}: a file holds one entry type, found {string.Join(", ", types)}");
            foreach (var e in root.GetProperty("entries").EnumerateArray())
            {
                if (e.GetProperty("type").GetString() == "service-choice")
                {
                    var starts = e.GetProperty("starts").EnumerateArray().Select(x => x.GetString()).ToList();
                    Assert.Contains(e.GetProperty("kosDefault").GetString(), starts);
                    Assert.Contains(e.GetProperty("windowsDefault").GetString(), starts);
                    Assert.Equal(starts.Count, starts.Distinct().Count());
                    Assert.Contains(e.GetProperty("group").GetString()!, groups);
                    Assert.True(names.Add(e.GetProperty("service").GetString()!), $"{Path.GetFileName(f)}: service listed twice");
                }
                else CheckTweakEntry(e, Path.GetFileName(f), names);
            }
        }
    }

    /// <summary>The rules of a "tweak" entry that need more than a shape: option keys, the toggle/choice difference, one option per script.</summary>
    static void CheckTweakEntry(JsonElement e, string file, HashSet<string> ids)
    {
        var id = e.GetProperty("id").GetString()!;
        Assert.True(ids.Add(id), $"{file}: {id} is listed twice");
        var kind = e.GetProperty("kind").GetString();
        var options = kind == "toggle" ? new List<string> { "off", "on" } : e.GetProperty("options").EnumerateArray().Select(o => o.GetProperty("key").GetString()!).ToList();
        Assert.True(kind == "choice" ? e.TryGetProperty("options", out _) : !e.TryGetProperty("options", out _), $"{file}: {id}: a choice has options, a toggle does not");
        Assert.Equal(options.Count, options.Distinct().Count());
        void InOptions(string? key, string what) { if (key is not null) Assert.True(options.Contains(key), $"{file}: {id}: {what} '{key}' is not one of {string.Join(", ", options)}"); }
        foreach (var s in e.GetProperty("settings").EnumerateArray())
        {
            Assert.NotEmpty(s.GetProperty("targets").EnumerateObject());
            foreach (var t in s.GetProperty("targets").EnumerateObject()) InOptions(t.Name, "a target of the option");
        }
        if (e.TryGetProperty("scripts", out var scripts)) foreach (var sc in scripts.EnumerateObject()) InOptions(sc.Name, "the script of the option");
        foreach (var name in new[] { "lessSecureOption", "confirmationOption", "kosDefault", "windowsDefault" }) if (e.TryGetProperty(name, out var v)) InOptions(v.GetString(), name);
        if (e.TryGetProperty("profileDefaults", out var pd)) foreach (var p in pd.EnumerateObject()) InOptions(p.Value.GetString(), "profileDefaults." + p.Name);
        if (e.TryGetProperty("risk", out var risk) && risk.TryGetProperty("alsoOptions", out var also)) foreach (var o in also.EnumerateArray()) InOptions(o.GetString(), "a risk option");
    }

    static IEnumerable<JsonElement> TweakEntries() => DataFiles().Select(f => JsonDocument.Parse(File.ReadAllText(f)).RootElement)
        .SelectMany(r => r.GetProperty("entries").EnumerateArray()).Where(e => e.GetProperty("type").GetString() == "tweak");

    [Fact]
    public void TheOrderFileListsEveryMainListTweakOnceAndNothingElse()
    {
        // the hand-written and the generated entries are one list; data/tweaks/order.json is the order the UI shows them in
        var order = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir(), "tweaks", "order.json"))).RootElement.GetProperty("order").EnumerateArray().Select(x => x.GetString()!).ToList();
        Assert.Equal(order.Count, order.Distinct().Count());
        var handWritten = KosToolbox.Core.Catalog.KosCatalog.HandWrittenTweaks().Select(t => t.Id);
        var generated = TweakEntries().Select(e => e.GetProperty("id").GetString()!);
        var all = handWritten.Concat(generated).ToList();
        Assert.Equal(all.Count, all.Distinct().Count()); // an entry is in C# or in data, not both
        Assert.Equal(order.OrderBy(x => x, StringComparer.Ordinal), all.OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(order, KosToolbox.Core.Catalog.KosCatalog.CatalogOrder());
        // and the catalog really lists them in that order
        var inCatalog = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Select(t => t.Id).Where(order.Contains).ToList();
        Assert.Equal(order, inCatalog);
    }

    /// <summary>A text shorter than this is a word or a short label (None, Windows, Audio, Microsoft Store) that two unrelated places may both use: it is not "the same text" in the sense of the rule; a sentence or a name of this length is.</summary>
    const int MinDuplicateLength = 16;

    [Fact]
    public void ATextLivesInTheDataOrInTxtNeverInBoth()
    {
        // the user's condition for moving texts into data/: one place per text. A text that is a Txt constant is written "@Txt.Name" in the JSON, never copied.
        var txt = typeof(KosToolbox.Core.Text.Txt).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (f.Name, Value: (string)f.GetRawConstantValue()!)).Where(x => x.Value.Length >= MinDuplicateLength).ToList();
        var byValue = txt.GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.First().Name);
        var strings = new List<(string Where, string Text)>();
        void Add(JsonElement owner, string property, string where)
        {
            if (!owner.TryGetProperty(property, out var v)) return;
            if (v.ValueKind == JsonValueKind.String) strings.Add((where + "." + property, v.GetString()!));
            else if (v.ValueKind == JsonValueKind.Array) foreach (var x in v.EnumerateArray()) strings.Add((where + "." + property, x.GetString()!));
        }
        foreach (var f in DataFiles())
        {
            var file = JsonDocument.Parse(File.ReadAllText(f)).RootElement;
            if (file.TryGetProperty("groups", out var groups)) foreach (var gp in groups.EnumerateObject()) strings.Add((Path.GetFileName(f) + " group " + gp.Name, gp.Value.GetString()!));
            foreach (var e in file.GetProperty("entries").EnumerateArray())
            {
                var where = Path.GetFileName(f) + " " + (e.TryGetProperty("id", out var id) ? id.GetString() : e.GetProperty("service").GetString());
                foreach (var p in new[] { "name", "friendly", "description", "securityNote", "confirmationNote", "source", "notes", "tab", "group" }) Add(e, p, where);
                if (e.TryGetProperty("options", out var options)) foreach (var o in options.EnumerateArray()) Add(o, "label", where + ".options");
                if (e.TryGetProperty("risk", out var risk)) Add(risk, "note", where + ".risk");
            }
        }
        Assert.NotEmpty(strings);
        foreach (var (where, text) in strings.Where(s => !s.Text.StartsWith("@Txt.", StringComparison.Ordinal)))
            Assert.False(byValue.TryGetValue(text, out var name), $"{where}: the text \"{(text.Length > 50 ? text[..50] + "..." : text)}\" is also KosToolbox.Core.Text.Txt.{name}: write \"@Txt.{name}\" in the data, or delete the constant");
        // every reference names a constant that exists
        foreach (var (where, text) in strings.Where(s => s.Text.StartsWith("@Txt.", StringComparison.Ordinal)))
            Assert.True(typeof(KosToolbox.Core.Text.Txt).GetField(text["@Txt.".Length..]) is not null, $"{where}: {text} is not a Txt constant");
    }

    // ---------- the generator ----------

    internal static (int Code, string Output) RunGenerator(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Generator() + "\" " + string.Join(" ", args))
        { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        psi.Environment.Remove("PSModulePath");
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(120_000));
        return (p.ExitCode, output);
    }

    internal static string Q(string path) => "\"" + path + "\"";

    [Fact]
    public void TheCommittedGeneratedFilesAreWhatTheGeneratorMakesOfTheData()
    {
        var (code, output) = RunGenerator("-Check");
        Assert.True(code == 0, output);
    }

    [Fact]
    public void TheCheckFailsWhenAGeneratedFileIsStaleMissingOrHasNoJson()
    {
        var dir = Directory.CreateTempSubdirectory("kos-gen-").FullName;
        try
        {
            var data = Path.Combine(dir, "tweaks"); Directory.CreateDirectory(data);
            var outDir = Path.Combine(dir, "out"); Directory.CreateDirectory(outDir);
            File.Copy(Path.Combine(DataDir(), "tweaks", "services.json"), Path.Combine(data, "services.json"));
            Assert.Equal(1, RunGenerator("-Check", "-DataDir", Q(data), "-OutDir", Q(outDir)).Code); // missing
            Assert.Equal(0, RunGenerator("-DataDir", Q(data), "-OutDir", Q(outDir)).Code);
            var generated = Path.Combine(outDir, "KosCatalog.Services.g.cs");
            Assert.Equal(0, RunGenerator("-Check", "-DataDir", Q(data), "-OutDir", Q(outDir)).Code); // up to date
            File.WriteAllText(generated, File.ReadAllText(generated).Replace("Credential Manager", "Credential Manager 2"));
            Assert.Equal(1, RunGenerator("-Check", "-DataDir", Q(data), "-OutDir", Q(outDir)).Code); // stale
            Assert.Equal(0, RunGenerator("-DataDir", Q(data), "-OutDir", Q(outDir)).Code);
            File.WriteAllText(Path.Combine(outDir, "KosCatalog.Gone.g.cs"), "// nothing");
            var (code, output) = RunGenerator("-Check", "-DataDir", Q(data), "-OutDir", Q(outDir));
            Assert.Equal(1, code); Assert.Contains("has no JSON", output); // a generated file whose JSON was deleted
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("\"kosDefault\": \"manual\",\n      \"windowsDefault\": \"manual\",\n      \"starts\": [\"manual\", \"disabled\"]", "\"kosDefault\": \"auto\",\n      \"windowsDefault\": \"manual\",\n      \"starts\": [\"manual\", \"disabled\"]", "kosDefault")]
    [InlineData("\"group\": \"accounts\",", "\"group\": \"nowhere\",", "group")]
    [InlineData("\"service\": \"PEAUTH\"", "\"service\": \"vaultsvc\"", "twice")]
    [InlineData("\"service\": \"VaultSvc\"", "\"service\": \"Vault\\\\Svc\"", "service")] // a backslash would put the Start write under another service key
    [InlineData("\"category\": \"Services\"", "\"category\": [\"Services\", \"Foo\"]", "category")] // -notmatch on an array filters it instead of testing it
    [InlineData("\"category\": \"Services\"", "\"category\": \"services\"", "category")]
    [InlineData("\"friendly\": \"Credential Manager\"", "\"friendly\": 7", "friendly")]
    public void TheGeneratorRefusesDataThatBreaksASemanticRule(string old, string @new, string expect)
    {
        var dir = Directory.CreateTempSubdirectory("kos-gen2-").FullName;
        try
        {
            var data = Path.Combine(dir, "tweaks"); Directory.CreateDirectory(data);
            var text = File.ReadAllText(Path.Combine(DataDir(), "tweaks", "services.json")).Replace("\r\n", "\n");
            Assert.Contains(old, text);
            File.WriteAllText(Path.Combine(data, "services.json"), text.Replace(old, @new));
            var outDir = Path.Combine(dir, "out");
            var (code, output) = RunGenerator("-DataDir", Q(data), "-OutDir", Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains(expect, output);
            Assert.False(Directory.Exists(outDir) && Directory.GetFiles(outDir).Length > 0, "nothing may be written for refused data");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ThereIsNoOtherCopyOfAMigratedEntryInTheHandWrittenCatalog()
    {
        // the entries moved to data/ must not be defined twice: the hand-written catalog files may not name a service that services.json has
        var services = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir(), "tweaks", "services.json"))).RootElement.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("service").GetString()!).ToList();
        var handWritten = Directory.GetFiles(Path.Combine(Repo(), "toolbox", "src", "KosToolbox.Core", "Catalog"), "*.cs", SearchOption.TopDirectoryOnly).Select(File.ReadAllText).ToList();
        foreach (var s in services) Assert.DoesNotContain(handWritten, text => Regex.IsMatch(text, @"ServiceChoice\(""" + Regex.Escape(s) + @""""));
    }
}
