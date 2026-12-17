using KosToolbox.Core.Audio;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

public class EqRegistrationTests
{
    const string Other = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", OtherEfx = "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}";
    const string DriverLfx = "{C9453E73-8C5C-4463-9984-AF8BAB2F5447}", DriverGfx = "{13AB3EBD-137E-4903-9D89-60BE8277FD17}";

    static Dictionary<string, FxValue> Fx(params (int Pid, FxValue Value)[] values) =>
        values.ToDictionary(v => EqRegistration.FxKey(v.Pid), v => v.Value, StringComparer.OrdinalIgnoreCase);

    static FxValue? After(EqFxPlan plan, string name) => plan.Changes.Single(c => c.Name == name).After;

    [Fact]
    public void TheUpdateMovesTheRegistrationOnlyFromKosEqualizersOldFolderToKosToolboxs()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.Equal(Path.Combine(pf, "KOS", "toolbox", "KosEqApo.dll"), EqRegistration.InstalledDll);  // beside KosToolbox.exe since Phase 17
        Assert.Equal(Path.Combine(pf, "KOS", "equalizer", "KosEqApo.dll"), EqRegistration.OldDll);
        var (old, now) = (EqRegistration.OldDll, EqRegistration.InstalledDll);
        Assert.True(EqRegistration.MovesRegistration(old, old, now));
        Assert.True(EqRegistration.MovesRegistration(old.ToUpperInvariant(), old, now));        // the registry's case doesn't matter
        Assert.False(EqRegistration.MovesRegistration(now, old, now));                          // moved already
        Assert.False(EqRegistration.MovesRegistration(null, old, now));                         // never registered (turned on nowhere)
        Assert.False(EqRegistration.MovesRegistration(@"D:\elsewhere\KosEqApo.dll", old, now)); // not KOS Setup's path: left as it is
    }

    [Fact]
    public void ReplacingTheOtherEqualizerPutsBackWhatItWrappedAndTakesTheEndpointSlot()
    {
        // This PC's headset as the other equalizer left it, with its record of the originals.
        var fx = Fx((5, FxValue.String(Other)), (6, FxValue.String(DriverGfx)), (7, FxValue.String(OtherEfx)));
        var record = new Dictionary<string, string>
        {
            [EqRegistration.FxKey(1)] = "!VALUE", [EqRegistration.FxKey(5)] = DriverLfx, [EqRegistration.FxKey(6)] = DriverGfx, [EqRegistration.FxKey(7)] = "!VALUE",
        };
        var plan = EqRegistration.Plan(fx, record);
        Assert.Null(plan.Refused);
        Assert.True(plan.ReplacesOther);
        Assert.Equal(DriverLfx, After(plan, EqRegistration.FxKey(5))!.Text);
        Assert.Equal(EqRegistration.ClsidText, After(plan, EqRegistration.FxKey(7))!.Text);
        Assert.Equal(EqRegistration.ModeDefault, After(plan, EqRegistration.ModesKey(7))!.Text);
        Assert.DoesNotContain(plan.Changes, c => c.Name == EqRegistration.FxKey(6)); // the driver's own effect stays
    }

    [Fact]
    public void WithoutTheOtherEqualizersRecordItsSlotIsEmptied()
    {
        var plan = EqRegistration.Plan(Fx((5, FxValue.String(Other))), null);
        Assert.True(plan.ReplacesOther);
        Assert.Null(After(plan, EqRegistration.FxKey(5)));
    }

    [Fact]
    public void ACleanEndpointGetsOnlyTheEndpointEffect()
    {
        var plan = EqRegistration.Plan(Fx((5, FxValue.String(DriverLfx))), null);
        Assert.False(plan.ReplacesOther);
        Assert.Equal([EqRegistration.FxKey(7), EqRegistration.ModesKey(7)], plan.Changes.Select(c => c.Name));
        Assert.All(plan.Changes, c => Assert.Null(c.Before));
    }

    [Fact]
    public void ADriversOwnEndpointEffectIsRefused()
    {
        Assert.NotNull(EqRegistration.Plan(Fx((7, FxValue.String(DriverGfx))), null).Refused);
        Assert.NotNull(EqRegistration.Plan(Fx((15, FxValue.Multi([DriverGfx]))), null).Refused);
        // The other equalizer's entry in a composite list comes out; nothing of the driver's left there, so it goes on.
        var plan = EqRegistration.Plan(Fx((15, FxValue.Multi([OtherEfx]))), null);
        Assert.Null(plan.Refused);
        Assert.Null(After(plan, EqRegistration.FxKey(15)));
    }

    [Fact]
    public void ADriverEndpointEffectTheOtherEqualizerHostsIsRefused()
    {
        var fx = Fx((5, FxValue.String(Other)), (7, FxValue.String(OtherEfx)));
        var record = new Dictionary<string, string> { [EqRegistration.FxKey(5)] = DriverLfx, [EqRegistration.FxKey(7)] = DriverGfx };
        Assert.Contains("hosted by", EqRegistration.Plan(fx, record).Refused);
        record[EqRegistration.FxKey(7)] = "!VALUE";
        Assert.Null(EqRegistration.Plan(fx, record).Refused);
    }

    [Fact]
    public void AnUninstalledOtherEqualizerIsNotPutBack()
    {
        var fx = Fx((5, FxValue.String(Other)), (7, FxValue.String(OtherEfx)));
        var plan = EqRegistration.Plan(fx, new Dictionary<string, string> { [EqRegistration.FxKey(5)] = DriverLfx });
        var now = Fx((5, FxValue.String(DriverLfx)), (7, FxValue.String(EqRegistration.ClsidText)));
        now[EqRegistration.ModesKey(7)] = FxValue.Multi([EqRegistration.ModeDefault]);
        var undo = EqRegistration.Undo(plan.Changes, now, new List<string>(), clsid => false);
        // Slot 5 keeps the driver's effect KOS put back; KOS's own endpoint effect and modes key go.
        Assert.DoesNotContain(undo, c => c.Name == EqRegistration.FxKey(5));
        Assert.Null(undo.Single(c => c.Name == EqRegistration.FxKey(7)).After);
        Assert.Null(undo.Single(c => c.Name == EqRegistration.ModesKey(7)).After);
        // Still installed: it all goes back.
        Assert.Equal(Other, EqRegistration.Undo(plan.Changes, now, new List<string>(), clsid => true).Single(c => c.Name == EqRegistration.FxKey(5)).After!.Text);
    }

    [Fact]
    public void EndpointsMatchByFlowAndGuid()
    {
        Assert.True(EqRegistration.SameEndpoint("{0.0.0.00000000}.{3718CD90-BA40-40AE-9DFC-93593F73D916}", "{0.0.0.00000000}.{3718cd90-ba40-40ae-9dfc-93593f73d916}"));
        Assert.False(EqRegistration.SameEndpoint("{0.0.0.00000000}.{3718cd90-ba40-40ae-9dfc-93593f73d916}", "{0.0.1.00000000}.{3718cd90-ba40-40ae-9dfc-93593f73d916}"));
        Assert.False(EqRegistration.SameEndpoint("x", "x"));
    }

    [Fact]
    public void ANarrowBoostBetweenCheckPointsOrNearTheTopIsCaught()
    {
        var between = new EqProfile { Preamp = 2, Bands = { new EqBand { Type = EqFilterType.Peak, Frequency = 2022.7, Gain = 30, Q = 30 } } };
        var top = new EqProfile { Preamp = -5, Bands = { new EqBand { Type = EqFilterType.Peak, Frequency = 22000, Gain = 30, Q = 30 } } };
        Assert.InRange(EqSettingsFile.Peak(between), 31.9, 32.1);
        Assert.InRange(EqSettingsFile.Peak(top), 24.9, 25.1);
        Assert.NotNull(EqSettingsFile.Problem(between));
        Assert.NotNull(EqSettingsFile.Problem(top));
    }

    [Fact]
    public void UndoPutsBackOnlyWhatStillHoldsWhatKosWrote()
    {
        var fx = Fx((5, FxValue.String(Other)), (7, FxValue.String(OtherEfx)));
        var plan = EqRegistration.Plan(fx, new Dictionary<string, string> { [EqRegistration.FxKey(5)] = DriverLfx });
        // Applied, then a driver update rewrote slot 5; the modes key was never written (a halfway failure).
        var now = Fx((5, FxValue.String(DriverGfx)), (7, FxValue.String(EqRegistration.ClsidText)));
        var changed = new List<string>();
        var undo = EqRegistration.Undo(plan.Changes, now, changed);
        Assert.Equal([EqRegistration.FxKey(5)], changed);
        var efx = Assert.Single(undo);
        Assert.Equal(OtherEfx, efx.After!.Text);
    }

    [Fact]
    public void EndpointIdsMapToTheirKeyAndFile()
    {
        const string id = "{0.0.0.00000000}.{3718CD90-BA40-40AE-9DFC-93593F73D916}";
        Assert.Equal(("Render", "{3718cd90-ba40-40ae-9dfc-93593f73d916}"), EqRegistration.Endpoint(id));
        Assert.Equal("Capture", EqRegistration.Endpoint("{0.0.1.00000000}.{3718cd90-ba40-40ae-9dfc-93593f73d916}").Flow);
        Assert.EndsWith(@"Eq\3718cd90-ba40-40ae-9dfc-93593f73d916.eq", EqSettingsFile.PathFor(id));
        Assert.Equal("", EqSettingsFile.FileName(@"..\..\x"));
        Assert.Throws<ArgumentException>(() => EqRegistration.Endpoint(@"{0.0.0.00000000}.{..\..\Windows}"));
    }

    [Fact]
    public void SettingsFileHoldsThePreampAndEnabledBandsAndRefusesBigBoosts()
    {
        var p = new EqProfile
        {
            Name = "Bass\r\npreamp 30",
            Preamp = -3.5,
            Bands =
            {
                new EqBand { Type = EqFilterType.LowShelf, Frequency = 105, Gain = 4.25, Q = 0.7 },
                new EqBand { Type = EqFilterType.Peak, Frequency = 1000, Gain = 6, Q = 1.41, Enabled = false },
            },
        };
        Assert.Equal("# KOS Equalizer: Bass??preamp 30\r\npreamp -3.5\r\nlowshelf 105 4.25 0.7\r\n", EqSettingsFile.Format(p));
        Assert.Null(EqSettingsFile.Problem(p));
        p.Bands.Add(new EqBand { Type = EqFilterType.Peak, Frequency = 1000, Gain = 20, Q = 1 });
        p.Preamp = 10;
        Assert.NotNull(EqSettingsFile.Problem(p));
    }

    [Fact]
    public void ABluetoothEndpointTakesTheStreamEffectSlot()
    {
        // The slot values of a Soundcore Life Q30's A2DP endpoint: Windows' own LFX/GFX, nothing in the endpoint slot.
        const string VendorEffect = "{11111111-2222-3333-4444-555555555555}";
        var fx = Fx((5, FxValue.String(DriverLfx)), (6, FxValue.String(DriverGfx)));
        var plan = EqRegistration.Plan(fx, null, slot: 5);
        Assert.Null(plan.Refused);
        Assert.Equal(EqRegistration.ClsidText, After(plan, EqRegistration.FxKey(5))!.Text);
        Assert.Equal(EqRegistration.ModeDefault, After(plan, EqRegistration.ModesKey(5))!.Text);
        Assert.DoesNotContain(plan.Changes, c => c.Name == EqRegistration.FxKey(7)); // the endpoint slot stays empty
        // A driver's own stream effect is refused, and so is its own endpoint effect.
        Assert.NotNull(EqRegistration.Plan(Fx((5, FxValue.String(VendorEffect))), null, slot: 5).Refused);
        Assert.NotNull(EqRegistration.Plan(Fx((5, FxValue.String(DriverLfx)), (7, FxValue.String(VendorEffect))), null, slot: 5).Refused);
        // Windows' own effect hosted by the other equalizer is fine, a driver's isn't.
        var other = Fx((5, FxValue.String(Other)));
        Assert.Null(EqRegistration.Plan(other, new Dictionary<string, string> { [EqRegistration.FxKey(5)] = DriverLfx }, slot: 5).Refused);
        Assert.Contains("hosted by", EqRegistration.Plan(other, new Dictionary<string, string> { [EqRegistration.FxKey(5)] = VendorEffect }, slot: 5).Refused);
        // Turning it off puts Windows' effect back and removes what KOS added.
        var now = new Dictionary<string, FxValue>(fx)
        {
            [EqRegistration.FxKey(5)] = FxValue.String(EqRegistration.ClsidText), [EqRegistration.ModesKey(5)] = FxValue.Multi([EqRegistration.ModeDefault]),
        };
        var undo = EqRegistration.Undo(plan.Changes, now, new List<string>());
        Assert.Equal(DriverLfx, undo.Single(c => c.Name == EqRegistration.FxKey(5)).After!.Text);
        Assert.Null(undo.Single(c => c.Name == EqRegistration.ModesKey(5)).After);
    }

    [Fact]
    public void OnlyABluetoothPlaybackEndpointTakesTheStreamSlot_AMicrophoneAlwaysTheEndpointSlot()
    {
        const string bt = @"{2}.\\?\BTHENUM#{0000110B-0000-1000-8000-00805F9B34FB}_VID&0001000F_PID&1200";
        Assert.Equal(5, EqRegistration.EffectSlot("Render", bt));
        Assert.Equal(7, EqRegistration.EffectSlot("Capture", bt.Replace("110B", "111E"))); // a headset's microphone: raw streams skip a stream effect
        Assert.Equal(7, EqRegistration.EffectSlot("Render", @"{1}.HDAUDIO\FUNC_01&VEN_10EC"));
        Assert.Equal(7, EqRegistration.EffectSlot("Capture", null));
        Assert.Equal(7, EqRegistration.EffectSlot("not an endpoint id")); // read failures: the endpoint slot
    }

    [Fact]
    public void AMicrophoneGetsTheEndpointEffectAndTurningItOffLeavesItAsFound()
    {
        // A USB microphone's FxProperties as found on this PC: no values at all. KOS Mic is the same effect in the endpoint slot.
        var found = Fx();
        var plan = EqRegistration.Plan(found, null, EqRegistration.EffectSlot("Capture", @"{1}.USB\VID_1234&PID_5678&MI_00"));
        Assert.Null(plan.Refused);
        Assert.Equal([EqRegistration.FxKey(7), EqRegistration.ModesKey(7)], plan.Changes.Select(c => c.Name));
        var now = Fx((7, FxValue.String(EqRegistration.ClsidText)));
        now[EqRegistration.ModesKey(7)] = FxValue.Multi([EqRegistration.ModeDefault]);
        var changed = new List<string>();
        var undo = EqRegistration.Undo(plan.Changes, now, changed);
        Assert.Empty(changed);
        Assert.All(undo, c => Assert.Null(c.After)); // both values go: the key is as it was found
        Assert.Equal(2, undo.Count);
        // A microphone whose driver has its own endpoint effect is refused, as on a playback device.
        Assert.NotNull(EqRegistration.Plan(Fx((7, FxValue.String(DriverGfx))), null, 7).Refused);
    }

    [Fact]
    public void TheUninstallerTurnsOffEveryJournaledDevice_MicrophonesIncluded_PastAFailure()
    {
        // --equalizer-uninstall (Program.cs) calls DeactivateAll, which takes the journal's records as they are.
        const string speakers = "{0.0.0.00000000}.{aaaaaaaa-0000-0000-0000-000000000001}", mic = "{0.0.1.00000000}.{bbbbbbbb-0000-0000-0000-000000000002}",
            headset = "{0.0.1.00000000}.{cccccccc-0000-0000-0000-000000000003}";
        var records = new[] { speakers, mic, headset }.Select((id, i) => new EqEndpointRecord { EndpointId = id, Name = $"device {i}" }).ToList();
        var off = new List<string>();
        var failures = EqRegistration.DeactivateAll(records, id =>
        {
            off.Add(id);
            return id == mic ? throw new InvalidOperationException("the key is gone") : new List<string>();
        });
        Assert.Equal([speakers, mic, headset], off);           // the microphones too, and the one after a failure
        Assert.Equal(["device 1: the key is gone"], failures); // the uninstaller then returns 1 and KOS Toolbox stays
    }

    [Fact]
    public void FxValuesCompareByKindAndText()
    {
        Assert.True(FxValue.Same(FxValue.String(Other.ToLowerInvariant()), FxValue.String(Other)));
        Assert.False(FxValue.Same(FxValue.String(Other), FxValue.Multi([Other])));
        Assert.True(FxValue.Same(null, null));
        Assert.Equal([Other, OtherEfx], FxValue.Multi([Other, OtherEfx]).Items);
        Assert.Equal(RegistryValueKind.MultiString, FxValue.Multi([Other]).Kind);
    }
}
