using System.Text;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>.kosprofile: the file is read strictly (size, format, version, shapes) and the tweak plan only uses this PC's catalog.</summary>
public class ProfileFileTests
{
    static ProfileFile Read(string json) => ProfileFile.Read(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void WhatIsWrittenReadsBackTheSame()
    {
        var f = new ProfileFile { Created = new DateTime(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc), App = "KOS Toolbox 4.1.0" };
        f.Tweaks["nagle"] = "off"; f.Tweaks["hags"] = "on";
        f.Toolbox["EnableAnimations"] = false;
        f.Governor.Add("""{"Profile":{"Name":"A"},"Masks":[]}""");
        f.Gpu.Add("""{"Name":"Quiet","FanMode":"auto"}""");
        var back = ProfileFile.Read(f.Write());
        Assert.Equal(f.Tweaks, back.Tweaks);
        Assert.Equal(f.Toolbox, back.Toolbox);
        Assert.Equal(f.Created, back.Created.ToUniversalTime());
        Assert.Equal("KOS Toolbox 4.1.0", back.App);
        Assert.Contains("\"A\"", Assert.Single(back.Governor));
        Assert.Contains("Quiet", Assert.Single(back.Gpu));
        Assert.Empty(back.Unknown);
    }

    [Theory]
    [InlineData("not json", "isn't valid JSON")]
    [InlineData("[]", "isn't a .kosprofile")]
    [InlineData("""{"format":"other","version":1}""", "isn't a .kosprofile")]
    [InlineData("""{"format":"kosprofile"}""", "isn't a .kosprofile")]
    [InlineData("""{"format":"kosprofile","version":2}""", "newer KOS")]
    [InlineData("""{"format":"kosprofile","version":1,"tweaks":[]}""", "\"tweaks\"")]
    [InlineData("""{"format":"kosprofile","version":1,"tweaks":{"nagle":1}}""", "\"tweaks\"")]
    [InlineData("""{"format":"kosprofile","version":1,"governor":{}}""", "\"governor\"")]
    [InlineData("""{"format":"kosprofile","version":1,"gpu":["x"]}""", "\"gpu\"")]
    public void AFileThatIsntAProfileOrHasAWrongSectionIsRefusedWhole(string json, string expected) =>
        Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => Read(json)).Message);

    [Fact]
    public void SizeAndDepthAreCapped()
    {
        var big = new byte[ProfileFile.MaxBytes + 1];
        Assert.Equal(Txt.ProfileTooBig, Assert.Throws<InvalidDataException>(() => ProfileFile.Read(big)).Message);
        var deep = """{"format":"kosprofile","version":1,"x":""" + string.Concat(Enumerable.Repeat("[", 40)) + string.Concat(Enumerable.Repeat("]", 40)) + "}";
        Assert.Contains("isn't valid JSON", Assert.Throws<InvalidDataException>(() => Read(deep)).Message);
        var many = """{"format":"kosprofile","version":1,"gpu":[""" + string.Join(",", Enumerable.Repeat("{}", ProfileFile.MaxListItems + 1)) + "]}";
        Assert.Throws<InvalidDataException>(() => Read(many));
        string Tweaks(int n) => """{"format":"kosprofile","version":1,"tweaks":{""" + string.Join(",", Enumerable.Range(0, n).Select(i => $"\"t{i}\":\"on\"")) + "}}";
        Assert.Equal(ProfileFile.MaxTweaks, Read(Tweaks(ProfileFile.MaxTweaks)).Tweaks.Count);
        Assert.Throws<InvalidDataException>(() => Read(Tweaks(ProfileFile.MaxTweaks + 1)));
        // a section repeated would get a cap of its own each time: the whole file is refused
        var sixty = string.Join(",", Enumerable.Repeat("{}", ProfileFile.MaxListItems));
        var twice = """{"format":"kosprofile","version":1,"gpu":[""" + sixty + """],"gpu":[""" + sixty + "]}";
        Assert.Contains("more than once", Assert.Throws<InvalidDataException>(() => Read(twice)).Message);
        Assert.Throws<InvalidDataException>(() => Read("""{"format":"kosprofile","version":1,"version":1}"""));
    }

    [Fact]
    public void OnlyAllowlistedPreferencesComeIn_AndUnknownSectionsAreListedNotUsed()
    {
        var f = Read("""{"format":"kosprofile","version":1,"toolbox":{"EnableAnimations":false,"UpdateChecks":true,"LastUpdateCheck":"2026-01-01","NavCollapsed":"yes"},"scripts":["rm -rf"]}""");
        Assert.Equal(new Dictionary<string, bool> { ["EnableAnimations"] = false }, f.Toolbox);   // the update consent is per PC; a non-boolean is ignored
        Assert.Equal(new[] { "scripts" }, f.Unknown);
        Assert.DoesNotContain("UpdateChecks", ProfileFile.SettingKeys);
    }

    sealed class Mem(string? value) : ISetting
    {
        public string Key { get; } = "mem:" + Guid.NewGuid().ToString("N");
        public string Display => "test";
        public bool MachineWide => false;
        public string? Unavailable() => null;
        public string? Read() => value;
        public void Write(string? v) => throw new InvalidOperationException("a plan never writes");
    }

    static Tweak Toggle(string id, string? value, bool highRisk = false)
    {
        var t = Tweak.Toggle(id, id.ToUpperInvariant(), "test", "Windows");
        t.Add(new Mem(value), (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.LessSecureOption = Tweak.Off;
        if (highRisk) t.HighRisk("The protection is removed.");
        return t;
    }

    [Fact]
    public void ThePlanUsesOnlyThisPcsCatalogAndOptionsAndSaysWhatIsSkipped()
    {
        var catalog = new[] { Toggle("a", "1"), Toggle("b", "1", highRisk: true), Toggle("c", "0"), Toggle("d", "7") };
        TweakState Query(Tweak t) => t.Id == "c" ? TweakState.Unavailable("no such device") : TweakEvaluator.Evaluate(t);
        var wanted = new Dictionary<string, string> { ["a"] = "on", ["b"] = "off", ["c"] = "on", ["d"] = "off", ["gone"] = "on", ["a2"] = "x" };
        catalog = catalog.Append(Toggle("a2", "1")).ToArray();

        var plan = ProfilePlans.Tweaks(wanted, id => catalog.FirstOrDefault(t => t.Id == id), Query);

        Assert.Equal(1, plan.AlreadySet);   // a
        Assert.Equal(new[] { "b", "d" }, plan.Changes.Select(c => c.Tweak.Id));
        var b = plan.Changes[0];
        Assert.True(b.HighRisk);
        Assert.Equal("Enabled", b.Current);
        Assert.Equal("Disabled", b.OptionLabel);
        Assert.False(plan.Changes[1].HighRisk);
        Assert.Equal(new[] { "A2", "C", "gone" }, plan.Skipped.Select(s => s.What).OrderBy(s => s, StringComparer.Ordinal));
        Assert.Contains(plan.Skipped, s => s.What == "gone" && s.Why == Txt.ProfileSkipNotHere);
        Assert.Contains(plan.Skipped, s => s.What == "A2" && s.Why == Txt.ProfileSkipOption("x"));
        Assert.Contains(plan.Skipped, s => s.What == "C" && s.Why == "no such device");
    }

    [Fact]
    public void TheExportHoldsOnlyWhatReadsAsAnOption()
    {
        var catalog = new[] { Toggle("a", "1"), Toggle("b", "0"), Toggle("c", "7") };
        var tweaks = ProfilePlans.CurrentTweaks(catalog, TweakEvaluator.Evaluate);
        Assert.Equal(new Dictionary<string, string> { ["a"] = "on", ["b"] = "off" }, tweaks);
    }
}
