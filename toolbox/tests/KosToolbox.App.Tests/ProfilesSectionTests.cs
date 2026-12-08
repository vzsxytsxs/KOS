using System.IO;
using System.Text;
using KosGovernor.Core;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Settings › Profiles with a fake host: in-memory settings, catalog and files, tweak cards over a fake engine. Nothing on the system
/// is read or written. A preview changes nothing; Apply goes through each card (High-risk asks) and counts what reads back.
/// </summary>
[Collection("AppPaths.DataRoot")] // toasts and the backups' data folder are statics
public sealed class ProfilesSectionTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));

    public ProfilesSectionTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    sealed class MemorySetting(string? value) : ISetting
    {
        public string? Value { get; set; } = value;
        public string Key { get; } = "test:" + Guid.NewGuid().ToString("N");
        public string Display => "in-memory test value";
        public bool MachineWide => false;
        public string? Unavailable() => null;
        public string? Read() => Value;
        public void Write(string? value) => Value = value;
    }

    sealed class FakeConfirmer(bool answer) : IRiskConfirmer
    {
        public int Asked;
        public bool Confirm(string title, string consequence, string applyText) { Asked++; return answer; }
    }

    sealed class Host : IProfileHost
    {
        public readonly Dictionary<string, MemorySetting> Values = new();
        public readonly List<Tweak> Tweaks = new();
        public readonly Dictionary<string, bool> Settings = new() { ["EnableAnimations"] = true, ["ReadMemoryOnStart"] = true, ["NavCollapsed"] = false, ["SaveFramesAutomatically"] = false };
        public readonly List<string> Applied = new();
        public FakeConfirmer Confirmer = new(true);
        public bool ApplyFails;
        public bool Admin = true;
        public GovernorConfig Governor = new();
        public int GovernorSaves;
        public GpuProfileStore Gpu = new() { Profiles = { new GpuProfile { Name = "Quiet" } }, Selected = "Quiet" };
        public byte[]? File;
        public byte[]? Written;

        public Tweak Add(string id, string value, bool highRisk = false)
        {
            var s = new MemorySetting(value);
            var t = Tweak.Toggle(id, id.ToUpperInvariant(), "test", "Windows");
            t.Add(s, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
            t.LessSecureOption = Tweak.Off;
            if (highRisk) t.HighRisk("The protection is removed.");
            Values[id] = s; Tweaks.Add(t);
            return t;
        }

        public string? PickSave(string suggestedName) => "out.kosprofile";
        public string? PickOpen() => File is null ? null : "in.kosprofile";
        public byte[] Read(string path) => File!;
        public void Write(string path, byte[] bytes) => Written = bytes;
        public IEnumerable<Tweak> Catalog => Tweaks;
        public Tweak? Find(string id) => Tweaks.FirstOrDefault(t => t.Id == id);
        public TweakState Query(Tweak tweak) => TweakEvaluator.Evaluate(tweak);
        public TweakViewModel Card(Tweak tweak) => new(tweak, Confirmer, (t, option, ct, started, confirmed) =>
        {
            Applied.Add($"{t.Id}={option} confirmed={confirmed}");
            if (ApplyFails) return Task.FromResult(new OperationResult(false, "failed (fake)", default!));
            Values[t.Id].Value = option == Tweak.On ? "1" : "0";
            return Task.FromResult(new OperationResult(true, "applied (fake)", default!));
        });
        public bool IsAdmin => Admin;
        public bool GetSetting(string key) => Settings[key];
        public void SetSettings(IReadOnlyDictionary<string, bool> values) { foreach (var (k, v) in values) Settings[k] = v; }
        public GovernorConfig LoadGovernor() => Governor;
        public void SaveGovernor(GovernorConfig config) { Governor = config; GovernorSaves++; }
        public GpuProfileStore LoadGpu() => Gpu;
        public void SaveGpu(GpuProfileStore store) => Gpu = store;
        public List<string> InUse = new();
        public IEnumerable<string> GpuNamesInUse() => InUse;
        public string? Start;
        public KosToolbox.Core.Phone.PhoneApiState Phone = new();
        public KosToolbox.Core.Audio.EqConfig Eq = new();
        public string? ReadStart() => Start;
        public void WriteStart(string json) => Start = json;
        public KosToolbox.Core.Phone.PhoneApiState LoadPhone() => Phone;
        public void AddDeck(IReadOnlyList<KosToolbox.Core.Phone.DeckButton> buttons)
        {
            foreach (var b in buttons) Assert.Null(KosToolbox.Core.Phone.PhoneDeck.Save(Phone, b)); // checked again on the way in, as the real host does
        }
        public KosToolbox.Core.Audio.EqConfig LoadEq() => Eq;
        public void SaveEq(KosToolbox.Core.Audio.EqConfig config) => Eq = config;
    }

    static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    static byte[] Profile(string tweaks, string toolbox = "{}", string governor = "[]", string gpu = "[]") =>
        Encoding.UTF8.GetBytes($$"""{"format":"kosprofile","version":1,"tweaks":{{tweaks}},"toolbox":{{toolbox}},"governor":{{governor}},"gpu":{{gpu}}}""");

    static string GovernorProfile()
    {
        var c = new GovernorConfig();
        c.Profiles[0].Name = "Ranked";
        c.Profiles[0].Rules.Add(new ProcessRule { Exe = "updater.exe", Action = RuleAction.Terminate });
        c.Profiles[0].OnEnable.Start.Add(new StartEntry { Path = @"C:\x\overlay.exe" });
        return ProfileTransfer.ExportAll(c)[0];
    }

    [Fact]
    public async Task ThePreviewChangesNothing_ApplyGoesThroughEachCardAndCountsWhatReadsBack()
    {
        var host = new Host();
        host.Add("a", "1"); host.Add("b", "1", highRisk: true); host.Add("c", "0");
        host.File = Profile("""{"a":"on","b":"off","c":"on","gone":"on"}""", """{"EnableAnimations":false,"UpdateChecks":false}""",
            "[" + GovernorProfile() + "]", """[{"Name":"Quiet","FanMode":"curve"},{"Name":"Bad","FanMode":"turbo"}]""");
        var vm = new ProfilesViewModel(host);

        vm.ImportCommand.Execute(null);
        await WaitUntil(() => vm.HasPreview && !vm.IsBusy);
        var rows = vm.Preview.SelectMany(g => g.Rows).ToList();
        Assert.Contains(Txt.ProfileTweakRow("B", "Enabled", "Disabled", true), rows);
        Assert.Contains(Txt.ProfileTweakRow("C", "Disabled", "Enabled", false), rows);
        Assert.Contains(Txt.ProfileAlreadySet(1), rows);
        Assert.Contains(rows, r => r.StartsWith("gone: "));
        Assert.Contains(Txt.ProfileSettingRow(Txt.PrefAnimations, true, false), rows);
        Assert.Contains(rows, r => r.StartsWith("Ranked: added"));
        Assert.Contains(Txt.ProfileGovernorStartsDropped("Ranked", "overlay.exe"), rows);
        Assert.Contains(Txt.ProfileGovernorTerminates("Ranked", "updater.exe"), rows);
        Assert.Contains(Txt.ProfileGpuRow("Quiet (2)"), rows);
        Assert.Contains(rows, r => r.StartsWith("Bad: unknown fan mode"));
        // nothing changed by the preview
        Assert.Empty(host.Applied);
        Assert.True(host.Settings["EnableAnimations"]);
        Assert.Equal(0, host.GovernorSaves);
        Assert.Single(host.Gpu.Profiles);

        vm.ApplyCommand.Execute(null);
        await WaitUntil(() => !vm.IsBusy && !vm.HasChanges);
        Assert.Equal(new[] { "b=off confirmed=True", "c=on confirmed=True" }, host.Applied);
        Assert.Equal(1, host.Confirmer.Asked);   // the High-risk one asked
        Assert.False(host.Settings["EnableAnimations"]);
        Assert.Equal(1, host.GovernorSaves);
        Assert.Equal(new[] { "Profile 1", "Ranked" }, host.Governor.Profiles.Select(p => p.Name));
        Assert.Empty(host.Governor.Profiles[1].OnEnable.Start);
        Assert.Equal(new[] { "Quiet", "Quiet (2)" }, host.Gpu.Profiles.Select(p => p.Name));
        Assert.Equal("Quiet", host.Gpu.Selected);   // a profile from a file is never chosen to apply at start
        Assert.Equal(Txt.ProfileApplied(5, 0, 0), vm.Status);
    }

    [Fact]
    public async Task ADeclinedHighRiskOptionIsCountedAndNotApplied_AndUnelevatedGovernorIsLeftOut()
    {
        var host = new Host { Confirmer = new FakeConfirmer(false), Admin = false };
        host.Add("b", "1", highRisk: true);
        host.File = Profile("""{"b":"off"}""", governor: "[" + GovernorProfile() + "]");
        var vm = new ProfilesViewModel(host);
        vm.ImportCommand.Execute(null);
        await WaitUntil(() => vm.HasPreview && !vm.IsBusy);
        Assert.Contains(Txt.ProfileGovernorNeedsAdmin, vm.Preview.SelectMany(g => g.Rows));
        vm.ApplyCommand.Execute(null);
        await WaitUntil(() => !vm.IsBusy && !vm.HasChanges);
        Assert.Empty(host.Applied);
        Assert.Equal("1", host.Values["b"].Value);
        Assert.Equal(0, host.GovernorSaves);
        Assert.Equal(Txt.ProfileApplied(0, 0, 1), vm.Status);
    }

    [Fact]
    public async Task AHighRiskOptionConfirmedButFailedIsAFailureNotADecline()
    {
        var host = new Host { ApplyFails = true };
        host.Add("b", "1", highRisk: true);
        host.File = Profile("""{"b":"off"}""");
        var vm = new ProfilesViewModel(host);
        vm.ImportCommand.Execute(null);
        await WaitUntil(() => vm.HasPreview && !vm.IsBusy);
        vm.ApplyCommand.Execute(null);
        await WaitUntil(() => !vm.IsBusy && !vm.HasChanges);
        Assert.Equal(1, host.Confirmer.Asked);
        Assert.Equal("1", host.Values["b"].Value);
        Assert.Equal(Txt.ProfileApplied(0, 1, 0), vm.Status);
    }

    [Fact]
    public async Task ABrokenFileIsRefusedWithItsReasonAndNothingIsPlanned()
    {
        var host = new Host { File = Encoding.UTF8.GetBytes("""{"format":"kosprofile","version":9}""") };
        var vm = new ProfilesViewModel(host);
        vm.ImportCommand.Execute(null);
        await WaitUntil(() => vm.IsError);
        Assert.Equal(Txt.ProfileImportFailed(Txt.ProfileNewer(9)), vm.Status);
        Assert.False(vm.HasPreview);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheExportWritesWhatReadsNow()
    {
        var host = new Host();
        host.Add("a", "1"); host.Add("c", "7");
        host.Governor.Profiles[0].Name = "Main";
        var vm = new ProfilesViewModel(host);
        vm.ExportCommand.Execute(null);
        await WaitUntil(() => host.Written is not null && !vm.IsBusy);
        var back = ProfileFile.Read(host.Written!);
        Assert.Equal(new Dictionary<string, string> { ["a"] = "on" }, back.Tweaks);
        Assert.Equal(ProfileFile.SettingKeys.OrderBy(k => k), back.Toolbox.Keys.OrderBy(k => k));
        Assert.Contains("\"Main\"", Assert.Single(back.Governor));
        Assert.Contains("Quiet", Assert.Single(back.Gpu));
    }

    [Fact]
    public async Task GamesStartDeckAndEqualizerGoFromOnePcToAnother_TheDeckWaitsForConfirmation()
    {
        var from = new Host();
        from.Governor.Profiles[0].Name = "Ranked";
        from.Governor.AutoGamemode.PerGame = [new() { Name = "cs2", Profile = "Ranked", FpsLimit = 240 }];
        from.Start = """{"version":1,"layout":"B1","quick":["wifi","gamemode"],"pins":["KOS Toolbox","Steam"],"folders":["downloads","D:\\Games"],"animations":"off"}""";
        from.Phone.Deck.Add(new() { Id = "abc", Name = "OBS", Path = @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", Arguments = "--startreplaybuffer" });
        from.Eq.Devices.Add(new() { EndpointId = "e1", Name = "Headset", Profiles = [new() { Name = "Shooter", Preamp = -3, Bands = { new() { Frequency = 3000, Gain = 3 } } }] });
        var export = new ProfilesViewModel(from);
        export.ExportCommand.Execute(null);
        await WaitUntil(() => from.Written is not null && !export.IsBusy);

        var to = new Host { File = from.Written };
        to.Governor.Profiles[0].Name = "Ranked";                         // taken here: the imported one becomes "Ranked (2)"
        to.Start = """{"version":1,"layout":"B5c","animations":"on"}""";
        to.Eq.Devices.Add(new() { EndpointId = "other", Name = "Speakers" });
        var vm = new ProfilesViewModel(to);
        vm.ImportCommand.Execute(null);
        await WaitUntil(() => vm.HasPreview && !vm.IsBusy);
        var rows = vm.Preview.SelectMany(g => g.Rows).ToList();
        Assert.Contains(Txt.ProfileGameRow("cs2.exe", "profile Ranked (2), 240 FPS limit"), rows);
        Assert.Contains(Txt.ProfileStartLayout("B5c", "B1"), rows);
        Assert.Contains(Txt.ProfileDeckRow("OBS", @"C:\Program Files\obs-studio\bin\64bit\obs64.exe --startreplaybuffer"), rows);
        Assert.Contains(Txt.ProfileEqRow("Shooter", 1), rows);
        Assert.Null(to.Governor.AutoGamemode.PerGame);                  // the preview changes nothing
        Assert.Empty(to.Phone.Deck);

        vm.ApplyCommand.Execute(null);
        await WaitUntil(() => !vm.IsBusy && !vm.HasChanges);
        Assert.Equal("Ranked (2)", Assert.Single(to.Governor.AutoGamemode.PerGame!).Profile);
        var start = System.Text.Json.Nodes.JsonNode.Parse(to.Start!)!;
        Assert.Equal(("B1", "on", "D:\\Games"), ((string)start["layout"]!, (string)start["animations"]!, (string)start["folders"]![1]!)); // animations stay this PC's
        var b = Assert.Single(to.Phone.Deck);
        Assert.True(b.Unconfirmed);
        Assert.NotEqual("abc", b.Id);
        Assert.Equal(-3, to.Eq.Devices[0].Find("Shooter")!.Preamp);
        Assert.False(vm.IsError, vm.Status);
    }

    [Theory]
    [InlineData("""{"Name":"","FanMode":"auto"}""")]
    [InlineData("""{"Name":"x","Core":"100; rm","FanMode":"auto"}""")]
    [InlineData("""{"Name":"x","FanMode":"turbo"}""")]
    [InlineData("""{"Name":"x","FanMode":"curve","Curve":[null]}""")]
    public void AGpuProfileOutOfShapeIsSkipped(string json)
    {
        var (add, skipped) = GpuProfileTransfer.Plan(new GpuProfileStore(), new[] { json });
        Assert.Empty(add);
        Assert.Single(skipped);
    }

    [Fact]
    public void AnImportNeverTakesANameChosenElsewhere()
    {
        // "Fast" is the start profile and "Game" gamemode's, both missing from the list: an import named so would be applied unchosen
        var store = new GpuProfileStore { Selected = "Fast" };
        var (add, _) = GpuProfileTransfer.Plan(store, new[] { """{"Name":"Fast","FanMode":"auto"}""", """{"Name":"Game","FanMode":"auto"}""" }, new[] { "Game" });
        Assert.Equal(new[] { "Fast (2)", "Game (2)" }, add.Select(p => p.Name));
    }
}
