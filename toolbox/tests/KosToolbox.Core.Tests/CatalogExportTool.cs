using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// One-off tool of Phase 3 item 1 (deleted when the migration is done): writes the hand-written catalog entries as the JSON the data files use, read from the live objects, so no entry is
/// transcribed by hand. Runs only when KOS_EXPORT_CATALOG names a folder. The hardware sources are fixed, like the golden's.
/// </summary>
public class CatalogExportTool
{
    static readonly JsonWriterOptions Options = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The value of every Txt constant, to write a text that IS a Txt constant as a reference to it ("@Txt.Name") and not as a copy.</summary>
    static Dictionary<string, string> TxtConstants()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in typeof(Txt).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)).OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            var v = (string)f.GetRawConstantValue()!;
            if (v.Length >= 3 && !map.ContainsKey(v)) map[v] = f.Name;
        }
        return map;
    }

    [Fact]
    public void ExportTheHandWrittenCatalogWhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("KOS_EXPORT_CATALOG");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var txt = TxtConstants();
        string Text(string s) => txt.TryGetValue(s, out var n) ? "@Txt." + n : s;
        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        _ = KosCatalog.Tweaks;
        var amd = AmdGpus.ClassKeys;
        List<Tweak> tweaks;
        try
        {
            AmdGpus.ClassKeys = () => new();
            KosCatalog.NvidiaAdapterSource = () => new();
            tweaks = KosCatalog.HandWrittenTweaks();
        }
        finally { AmdGpus.ClassKeys = amd; KosCatalog.NvidiaAdapterSource = null; }

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, Options))
        {
            w.WriteStartArray();
            foreach (var t in tweaks) WriteTweak(w, t, Text, windir);
            w.WriteEndArray();
        }
        File.WriteAllBytes(Path.Combine(dir, "all-tweaks.json"), ms.ToArray());
    }

    static void WriteTweak(Utf8JsonWriter w, Tweak t, Func<string, string> text, string windir)
    {
        w.WriteStartObject();
        w.WriteString("type", "tweak");
        w.WriteString("id", t.Id);
        w.WriteString("kind", t.Kind == TweakKind.Toggle ? "toggle" : "choice");
        w.WriteString("name", text(t.Name));
        w.WriteString("description", text(t.Description));
        w.WriteString("page", t.Page);
        if (t.Tab is not null) w.WriteString("tab", t.Tab);
        if (t.Group is not null) w.WriteString("group", t.Group);
        if (t.Kind == TweakKind.Choice)
        {
            w.WriteStartArray("options");
            foreach (var o in t.Options) { w.WriteStartObject(); w.WriteString("key", o.Key); w.WriteString("label", text(o.Label)); w.WriteEndObject(); }
            w.WriteEndArray();
        }
        else if (!t.Options.Select(o => (o.Key, o.Label)).SequenceEqual(new[] { (Tweak.Off, Txt.Disabled), (Tweak.On, Txt.Enabled) }))
            throw new InvalidOperationException($"{t.Id}: a toggle whose options are not the standard two");

        w.WriteStartArray("settings");
        foreach (var spec in t.Specs) WriteSpec(w, spec, windir);
        w.WriteEndArray();

        if (t.Scripts.Count > 0)
        {
            w.WriteStartObject("scripts");
            foreach (var (option, s) in t.Scripts)
            {
                w.WriteStartObject(option);
                w.WriteString("path", s.RelativePath);
                w.WriteString("sha256", s.Sha256);
                if (s.Args != "") w.WriteString("args", s.Args);
                if (s.Stdin is not null) w.WriteString("stdin", s.Stdin);
                if (!s.RequiresAdmin) w.WriteBoolean("requiresAdmin", false);
                if (s.Timeout != TimeSpan.FromMinutes(5)) w.WriteNumber("timeoutSeconds", (int)s.Timeout.TotalSeconds);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }

        if (t.RequiresReboot) w.WriteBoolean("requiresReboot", true);
        if (t.RestartExplorer) w.WriteBoolean("restartExplorer", true);
        if (!t.Restorable) w.WriteBoolean("restorable", false);
        if (t.SecurityNote is not null) w.WriteString("securityNote", text(t.SecurityNote));
        if (t.LessSecureOption is not null) w.WriteString("lessSecureOption", t.LessSecureOption);
        if (t.ConfirmationOption is not null) w.WriteString("confirmationOption", t.ConfirmationOption);
        if (t.ConfirmationNote is not null) w.WriteString("confirmationNote", text(t.ConfirmationNote));
        if (t.KosDefault is not null) w.WriteString("kosDefault", t.KosDefault);
        if (t.ProfileDefaults is { } pd)
        {
            w.WriteStartObject("profileDefaults");
            if (pd.Basic is not null) w.WriteString("basic", pd.Basic); else w.WriteNull("basic");
            if (pd.Advanced is not null) w.WriteString("advanced", pd.Advanced); else w.WriteNull("advanced");
            w.WriteEndObject();
        }
        if (t.WindowsDefault is not null) w.WriteString("windowsDefault", t.WindowsDefault);
        if (t.Source != "") w.WriteString("source", text(t.Source));
        if (t.Risk == TweakRisk.High)
        {
            w.WriteStartObject("risk");
            w.WriteString("note", text(t.RiskNote!));
            if (t.RiskAlsoOptions.Count > 0) { w.WriteStartArray("alsoOptions"); foreach (var o in t.RiskAlsoOptions) w.WriteStringValue(o); w.WriteEndArray(); }
            w.WriteEndObject();
        }
        Delegate("compatibility", t.Compatibility);
        Delegate("refuse", t.Refuse);
        Delegate("prepare", t.Prepare);
        Delegate("securityDetail", t.SecurityDetail);
        w.WriteEndObject();

        void Delegate(string name, Delegate? d)
        {
            if (d is null) return;
            if (d.Method.Name.Contains('<')) throw new InvalidOperationException($"{t.Id}: {name} is a lambda; it must be a named method first");
            var owner = d.Method.DeclaringType!;
            w.WriteString(name, owner == typeof(KosCatalog) ? d.Method.Name : $"{owner.Name}.{d.Method.Name}");
        }
    }

    static void WriteSpec(Utf8JsonWriter w, SettingSpec spec, string windir)
    {
        w.WriteStartObject();
        switch (spec.Setting)
        {
            case RegistrySetting r when IsServiceStart(r, out var service):
                w.WriteString("type", "service-start");
                w.WriteString("service", service);
                break;
            case RegistrySetting r:
                w.WriteString("type", "registry");
                w.WriteString("hive", r.Hive.ToString());
                w.WriteString("path", r.Path);
                w.WriteString("name", r.Name);
                w.WriteString("kind", r.Kind.ToString());
                if (r.RequiredKey is not null) w.WriteString("requiredKey", r.RequiredKey);
                if (r.RequiredKeyMessage is not null) w.WriteString("requiredKeyMessage", r.RequiredKeyMessage);
                break;
            case var s:
                w.WriteString("type", "custom");
                w.WriteString("class", s.GetType().Name);
                w.WritePropertyName("args");
                WriteArgs(w, s, windir);
                break;
        }
        if (spec.Optional) w.WriteBoolean("optional", true);
        w.WriteStartObject("targets");
        foreach (var (option, target) in spec.Targets)
        {
            w.WritePropertyName(option);
            if (target.Ignore) { w.WriteStartObject(); w.WriteBoolean("any", true); w.WriteEndObject(); }
            else if (target.AbsentAlsoMatches) { w.WriteStartObject(); w.WriteString("setOrAbsent", target.Value); w.WriteEndObject(); }
            else if (target.Value is null) w.WriteNullValue();
            else w.WriteStringValue(target.Value);
        }
        w.WriteEndObject();
        w.WriteEndObject();
    }

    static bool IsServiceStart(RegistrySetting r, out string service)
    {
        service = r.Path.StartsWith(@"SYSTEM\CurrentControlSet\Services\", StringComparison.Ordinal) ? r.Path[@"SYSTEM\CurrentControlSet\Services\".Length..] : "";
        return service.Length > 0 && !service.Contains('\\') && r.Hive == Hive.LocalMachine && r.Name == "Start" && r.Kind == RegistryValueKind.DWord
               && r.RequiredKey == r.Path && r.RequiredKeyMessage == $"The {service} service doesn't exist on this installation.";
    }

    /// <summary>The constructor arguments of a custom setting, read back from what it exposes: a Key or Display it builds from them, a property, or a captured field.</summary>
    static void WriteArgs(Utf8JsonWriter w, ISetting s, string windir)
    {
        w.WriteStartArray();
        switch (s)
        {
            case BcdSetting b: w.WriteStringValue(b.Element); break;
            case DxSetting: w.WriteStringValue(s.Key["dx:".Length..]); break;
            case RegistryKeySetting k: w.WriteStringValue(k.Path); break;
            case PowerSetting p:
                w.WriteStartObject(); w.WriteString("guid", p.Subgroup.ToString()); w.WriteEndObject();
                w.WriteStartObject(); w.WriteString("guid", p.SettingId.ToString()); w.WriteEndObject();
                const string pre = "Active plan → ", post = " (AC)";
                w.WriteStringValue(s.Display[pre.Length..^post.Length]);
                break;
            case FirewallRuleSetting: foreach (var id in s.Key["fwrule:".Length..].Split(',')) w.WriteStringValue(id); break;
            case OptionalFeatureSetting:
                w.WriteStringValue(s.Key["feature:".Length..]);
                var enabledByDefault = s.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Single(f => f.FieldType == typeof(bool)).GetValue(s);
                if (enabledByDefault is true) w.WriteBooleanValue(true);
                break;
            case RenamedExeSetting:
                w.WriteStringValue(s.Key);
                var exe = s.Display[..^" (.old = off)".Length];
                if (!exe.StartsWith(windir + @"\", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("RenamedExeSetting outside the Windows folder: " + exe);
                w.WriteStartObject(); w.WriteString("windowsFolder", exe[(windir.Length + 1)..]); w.WriteEndObject();
                break;
            default:
                // no arguments: the constructor takes none (checked: the type has a public parameterless constructor)
                if (s.GetType().GetConstructor(Type.EmptyTypes) is null) throw new InvalidOperationException($"{s.GetType().Name} takes arguments the exporter does not know");
                break;
        }
        w.WriteEndArray();
    }
}
