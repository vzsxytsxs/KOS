using KosToolbox.Core.Audio;
using Xunit;

namespace KosGovernor.Core.Tests;

public sealed class EngineAudioTests
{
    // Expected hashes from certutil -hashfile ... SHA256 over the same bytes (UTF-8, no BOM), not from this code.
    [Fact]
    public void An_id_is_the_first_12_lowercase_hex_digits_of_the_UTF8_SHA256()
    {
        Assert.Equal("ba7816bf8f01", EngineAudio.Id("abc"));
        Assert.Equal("0e0cc1a93fe5", EngineAudio.Id("Música"));
        Assert.Equal("bbc5e661e106", EngineAudio.SystemSoundsId);
    }

    [Fact]
    public void An_app_id_hashes_the_lowercased_path()
    {
        Assert.Equal("4cee57f2a02b", EngineAudio.AppId(@"C:\Windows\Explorer.EXE"));
        Assert.Equal(EngineAudio.AppId(@"c:\windows\explorer.exe"), EngineAudio.AppId(@"C:\WINDOWS\EXPLORER.EXE"));
    }

    [Theory]
    [InlineData("Spotify Music", @"C:\Apps\Spotify.exe", "Spotify Music")]
    [InlineData("@%SystemRoot%\\System32\\AudioSrv.Dll,-202", @"C:\Apps\Game.exe", "Game")]
    [InlineData("", @"C:\Program Files\Mozilla Firefox\firefox.exe", "firefox")]
    [InlineData("   ", @"C:\Apps\x.exe", "x")]
    [InlineData(null, @"C:\Apps\Discord.exe", "Discord")]
    public void An_app_is_named_by_its_session_unless_that_is_empty_or_a_resource(string? display, string path, string expected) =>
        Assert.Equal(expected, EngineAudio.AppName(display, path));

    [Theory]
    [InlineData(-5, 0f)]
    [InlineData(0, 0f)]
    [InlineData(47, 0.47f)]
    [InlineData(100, 1f)]
    [InlineData(250, 1f)]
    public void Written_volumes_clamp_to_0_100(int percent, float scalar) => Assert.Equal(scalar, EngineAudio.Scalar(percent), 5);

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.004f, 0)]
    [InlineData(0.005f, 1)]
    [InlineData(0.474f, 47)]
    [InlineData(0.476f, 48)]
    [InlineData(1f, 100)]
    [InlineData(1.2f, 100)]
    [InlineData(-0.1f, 0)]
    public void Read_volumes_round_to_whole_percent(float scalar, int percent) => Assert.Equal(percent, EngineAudio.Percent(scalar));

    [Fact]
    public void Every_whole_percent_written_reads_back_the_same()
    {
        for (var p = 0; p <= 100; p++) Assert.Equal(p, EngineAudio.Percent(EngineAudio.Scalar(p)));
    }

    [Fact]
    public void A_program_with_several_sessions_is_listed_once_with_its_first_and_the_list_stops_at_24()
    {
        var apps = new[] { new AudioApp("a", "A", 10, false), new AudioApp("b", "B", 20, true), new AudioApp("a", "A", 90, true) }
            .Concat(Enumerable.Range(0, 40).Select(i => new AudioApp($"x{i}", "X", 50, false)));
        var list = EngineAudio.Distinct(apps);
        Assert.Equal(EngineAudio.MaxApps, list.Length);
        Assert.Equal(24, EngineAudio.MaxApps);
        Assert.Equal(new AudioApp("a", "A", 10, false), list[0]);
        Assert.Equal("b", list[1].Id);
        Assert.Single(list, a => a.Id == "a");
        Assert.Equal(list.Length, list.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void Unknown_ids_are_refused_without_touching_the_sound()
    {
        var audio = new EngineAudio();
        if (PlaybackDevices().Count == 0) return; // no sound on this PC (CI): no default output to look in
        Assert.Equal("audio-unknown", audio.SetDefault("000000000000"));
        Assert.Equal("audio-unknown", audio.SetVolume("000000000000", 50));
        Assert.Equal("audio-unknown", audio.SetMute("000000000000", true));
    }

    // Live, on this PC: compared with the toolbox's own reading of the devices (built-in COM, another code path).
    [Fact]
    public void Read_matches_Windows_and_writing_the_current_values_back_reads_the_same()
    {
        var devices = PlaybackDevices();
        var audio = new EngineAudio();
        var now = audio.Read();
        if (devices.Count == 0) { Assert.Empty(now.Outputs); return; } // no sound on this PC (CI)

        Assert.Equal(devices.Count, now.Outputs.Length);
        Assert.Single(now.Outputs, o => o.Default);
        var main = devices.Single(d => d.Default);
        var output = now.Outputs.Single(o => o.Default);
        Assert.Equal(EngineAudio.Id(main.Id), output.Id);
        Assert.Equal(main.Name, output.Name);
        Assert.All(now.Outputs, o => Assert.Matches("^[0-9a-f]{12}$", o.Id));
        Assert.Equal(EngineAudio.Percent(main.Volume), now.Volume);
        Assert.Equal(main.Muted, now.Muted);
        Assert.True(now.Apps.Length <= EngineAudio.MaxApps);
        Assert.All(now.Apps, a => { Assert.Matches("^[0-9a-f]{12}$", a.Id); Assert.InRange(a.Volume, 0, 100); Assert.False(string.IsNullOrEmpty(a.Name)); });

        // The same values written back. Other programs' sessions are left alone (the own-session test writes to its own); the endpoint is
        // put back from the toolbox's reading in any case, so a broken write (or the rounding to whole percent) never stays on the user's PC.
        try
        {
            Assert.Null(audio.SetVolume(null, now.Volume));
            Assert.Null(audio.SetMute(null, now.Muted));
            // Already the default for every role: setting it again changes nothing. (Not run when the communications default is another
            // device: SetDefault would move it, and the user's setup must stay as it was.)
            if (main.DefaultCommunications) Assert.Null(audio.SetDefault(output.Id));
            var after = audio.Read();
            Assert.Equal(now.Volume, after.Volume);
            Assert.Equal(now.Muted, after.Muted);
            Assert.Equal(output.Id, after.Outputs.Single(o => o.Default).Id);
        }
        finally
        {
            // Only what changed: the toolbox's SetMute takes S_FALSE ("already so") as a failure.
            var back = PlaybackDevices().Single(d => d.Id == main.Id);
            if (back.Volume != main.Volume) AudioDevices.SetVolume(main.Id, main.Volume);
            if (back.Muted != main.Muted) AudioDevices.SetMute(main.Id, main.Muted);
        }
    }

    // Live: this test process plays silence, so its own session (nobody hears it) is changed and read back, then the stop ends it.
    [Fact]
    public void The_test_process_own_silent_session_is_listed_and_its_volume_and_mute_change()
    {
        if (PlaybackDevices().Count == 0) return; // no sound on this PC (CI)
        var audio = new EngineAudio();
        var id = EngineAudio.AppId(Environment.ProcessPath!);
        var wav = SilentWav();
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(wav, System.Runtime.InteropServices.GCHandleType.Pinned);
        AudioApp? mine = null;
        try
        {
            Assert.True(PlaySound(pin.AddrOfPinnedObject(), 0, SndMemory | SndAsync | SndLoop | SndNoDefault));
            for (var i = 0; i < 50 && mine is null; i++)
            {
                Thread.Sleep(100);
                mine = audio.Read().Apps.FirstOrDefault(a => a.Id == id);
            }
            Assert.NotNull(mine);
            Assert.Equal(Path.GetFileNameWithoutExtension(Environment.ProcessPath!), mine.Name);

            Assert.Null(audio.SetVolume(id, 37));
            Assert.Null(audio.SetMute(id, true));
            Assert.Equal((37, true), audio.Read().Apps.Where(a => a.Id == id).Select(a => (a.Volume, a.Muted)).Single());
            Assert.Null(audio.SetVolume(id, 140));
            Assert.Null(audio.SetMute(id, false));
            Assert.Equal((100, false), audio.Read().Apps.Where(a => a.Id == id).Select(a => (a.Volume, a.Muted)).Single());
        }
        finally
        {
            if (mine is not null) { audio.SetVolume(id, mine.Volume); audio.SetMute(id, mine.Muted); } // Windows remembers a program's volume
            PlaySound(0, 0, 0);
            pin.Free();
        }
    }

    static byte[] SilentWav()
    {
        const int rate = 44100, data = rate * 4; // 1 s of 16-bit stereo zeros
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + data); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(data); w.Write(new byte[data]);
        w.Flush();
        return ms.ToArray();
    }

    const uint SndAsync = 0x1, SndNoDefault = 0x2, SndMemory = 0x4, SndLoop = 0x8;
    [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern bool PlaySound(nint sound, nint module, uint flags);

    [Fact]
    public void Reading_works_from_a_thread_that_is_already_STA()
    {
        var expected = PlaybackDevices().Count;
        AudioNow? read = null;
        var t = new Thread(() => read = new EngineAudio().Read());
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Equal(expected, read!.Outputs.Length);
    }

    static List<AudioDevice> PlaybackDevices()
    {
        try { return AudioDevices.List().Where(d => d.Flow == AudioFlow.Playback).ToList(); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return []; } // no audio service (CI runner): nothing to compare with
    }
}
