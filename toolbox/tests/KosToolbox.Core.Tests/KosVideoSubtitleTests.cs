using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video's subtitles (shell\video\Subtitles.cpp), through shell\bin\KosVideoCore.dll: reading .srt and .vtt, the encodings,
/// the markup, which lines are on screen at a time, and which files beside a video are its own. A subtitle file is untrusted:
/// broken, huge, negative and out of order files are read as far as they make sense and never crash (a crash ends the test run).
/// </summary>
public sealed class KosVideoSubtitleTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoSubtitleTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleParse(byte[] bytes, int length, uint codePage, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleLoad(string path, uint codePage, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleActive(byte[] bytes, int length, long ms, long delay, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSubtitleMatch(string video, string names, string language, string iso3, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoReadSubtitleChoice(string? key);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSaveSubtitleChoice(string? key, int size, int on);

    readonly string _key = @"Software\KosTests\VideoSubtitles-" + Guid.NewGuid().ToString("N");
    readonly string _file = Path.Combine(Path.GetTempPath(), "KosVideoSubtitleTests-" + Guid.NewGuid().ToString("N") + ".srt");
    readonly char[] _buffer = new char[1 << 23];

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        File.Delete(_file);
    }

    string Out(int n)
    {
        Assert.True(n >= 0, "the answer didn't fit");
        return new string(_buffer, 0, n);
    }
    string[] Parse(byte[] bytes) => Out(KosVideoSubtitleParse(bytes, bytes.Length, 1252, _buffer, _buffer.Length)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    string[] Parse(string text) => Parse(Encoding.UTF8.GetBytes(text));
    string Active(string text, long ms, long delay = 0)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return Out(KosVideoSubtitleActive(bytes, bytes.Length, ms, delay, _buffer, _buffer.Length));
    }
    static string Cue(string time, string text) => $"1\r\n{time}\r\n{text}\r\n\r\n";

    // ---- reading ----

    [Fact]
    public void Srt_numbers_lines_and_times()
    {
        var srt = "1\r\n00:00:01,500 --> 00:00:03,000\r\nOlá, mundo\r\nsegunda linha\r\n\r\n2\r\n01:02:03,004 --> 01:02:04,000\r\nfim";
        Assert.Equal(["1500-3000|Olá, mundo¶segunda linha||", "3723004-3724000|fim||"], Parse(srt));
    }

    [Fact]
    public void Vtt_header_notes_names_and_settings()
    {
        var vtt = "WEBVTT - x\n\nNOTE a comment\nmore of it\n\nSTYLE\n::cue { color: red }\n\nintro\n00:01.000 --> 00:02.500 line:0 align:start\n<v Ana>Oi</v> <c.loud>gente</c><00:00:02.000>!\n";
        Assert.Equal(["1000-2500|Oi gente!||"], Parse(vtt));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r")]
    public void Any_line_ending(string nl) =>
        Assert.Equal(["0-1000|a¶b||"], Parse(string.Join(nl, "1", "00:00:00,000 --> 00:00:01,000", "a", "b", "")));

    [Fact]
    public void A_cue_without_an_empty_line_before_it_keeps_its_number_out_of_the_text() =>
        Assert.Equal(["0-1000|a||", "2000-3000|b||"], Parse("1\n00:00:00,000 --> 00:00:01,000\na\n2\n00:00:02,000 --> 00:00:03,000\nb\n"));

    [Fact]
    public void A_number_that_is_the_text_stays() =>
        Assert.Equal(["0-1000|1984||"], Parse(Cue("00:00:00,000 --> 00:00:01,000", "1984")));

    [Theory]
    [InlineData(3999)]
    [InlineData(5000)]     // longer than what is kept of a cue: taking it back off once threw, and closed the player
    public void A_number_longer_than_the_cue_holds_is_taken_back(int digits)
    {
        var srt = "00:00:01,000 --> 00:00:02,000\n" + new string('1', digits) + "\n00:00:03,000 --> 00:00:04,000\nhi\n";
        Assert.Equal(["3000-4000|hi||"], Parse(srt));
        File.WriteAllText(_file, srt);
        Assert.Equal("3000-4000|hi||\n", Out(KosVideoSubtitleLoad(_file, 1252, _buffer, _buffer.Length)));
    }

    [Fact]
    public void At_most_64_styled_stretches_in_a_cue()
    {
        var line = Assert.Single(Parse(Cue("00:00:01,000 --> 00:00:02,000", string.Concat(Enumerable.Repeat("<i>x</i> ", 200)))));
        Assert.Equal(64, line.Split('|')[2].Split(',', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    // ---- encodings ----

    public static TheoryData<byte[]> Encodings()
    {
        var text = Cue("00:00:01,000 --> 00:00:02,000", "Ação, três, você, à, õ");
        byte[] With(Encoding e) => [.. e.GetPreamble(), .. e.GetBytes(text)];
        return new()
        {
            With(new UTF8Encoding(false)), With(new UTF8Encoding(true)), With(new UnicodeEncoding(false, true)), With(new UnicodeEncoding(true, true)),
            With(new UnicodeEncoding(false, false)), With(CodePagesEncodingProvider.Instance.GetEncoding(1252)!),
        };
    }

    [Theory]
    [MemberData(nameof(Encodings))]
    public void The_accents_are_right_in_every_encoding(byte[] file) => Assert.Equal(["1000-2000|Ação, três, você, à, õ||"], Parse(file));

    // ---- markup ----

    [Theory]
    [InlineData("<i>um</i> dois", "um dois|0+2,|")]
    [InlineData("um <B>dois</b>", "um dois||3+4,")]
    [InlineData("<i><b>um</b></i>", "um|0+2,|0+2,")]
    [InlineData("<i>um\r\ndois</i>", "um¶dois|0+7,|")]
    [InlineData("<i>sem fim", "sem fim|0+7,|")]
    [InlineData("fim</i> solto", "fim solto||")]
    [InlineData("<font color=\"#fff\">cor</font> <u>sub</u>", "cor sub||")]
    [InlineData("{\\an8}em cima", "em cima||")]
    [InlineData("a < b > c <3", "a < b > c <3||")]
    [InlineData("x { y }", "x { y }||")]
    [InlineData("Tom &amp; Jerry &lt;3 &desconhecido;", "Tom & Jerry <3 &desconhecido;||")]
    [InlineData("<font>\r\nabaixo", "abaixo||")]
    public void Italic_and_bold_work_and_other_marks_go(string text, string expected) =>
        Assert.Equal(["0-1000|" + expected], Parse(Cue("00:00:00,000 --> 00:00:01,000", text)));

    // ---- broken and hostile ----

    [Theory]
    [InlineData("")]
    [InlineData("nothing here")]
    [InlineData("-->")]
    [InlineData("1\n-00:00:01,000 --> 00:00:02,000\nnegative")]
    [InlineData("1\n00:00:01,000 --> -00:00:02,000\nnegative")]
    [InlineData("1\n00:00:02,000 --> 00:00:01,000\nbackwards")]
    [InlineData("1\n00:00:02,000 --> 00:00:02,000\nempty")]
    [InlineData("1\n00:99:00,000 --> 00:99:01,000\nminutes")]
    [InlineData("1\n999999999999:00:00,000 --> 999999999999:00:01,000\nhuge")]
    [InlineData("1\n00:00:01,000 --> 00:00:02,000\n<i></i>")]
    [InlineData("1\n00:00:01,000 -> 00:00:02,000\narrow")]
    public void A_broken_cue_is_skipped(string text) => Assert.Empty(Parse(text));

    [Fact]
    public void A_broken_cue_does_not_take_the_others_with_it() =>
        Assert.Equal(["5000-6000|bom||"], Parse(Cue("00:00:xx --> 00:00:02,000", "ruim") + Cue("00:00:05,000 --> 00:00:06,000", "bom")));

    [Fact]
    public void Out_of_order_cues_come_by_start() =>
        Assert.Equal(["1000-2000|a||", "5000-6000|b||"], Parse(Cue("00:00:05,000 --> 00:00:06,000", "b") + Cue("00:00:01,000 --> 00:00:02,000", "a")));

    [Fact]
    public void Huge_files_are_bounded()
    {
        var many = new StringBuilder();
        for (var i = 0; i < 40_000; i++) many.Append("00:00:01,000 --> 00:00:02,000\nx\n\n");
        Assert.Equal(30_000, Parse(many.ToString()).Length);
        var longLine = Parse(Cue("00:00:01,000 --> 00:00:02,000", new string('a', 2_000_000)));
        Assert.Equal("1000-2000|" + new string('a', 1000) + "||", Assert.Single(longLine));
        Assert.Single(Parse(Cue("00:00:01,000 --> 00:00:02,000", new string('<', 1_000_000) + "a")));
        Assert.Single(Parse(Cue("00:00:01,000 --> 00:00:02,000", string.Concat(Enumerable.Repeat("{\\", 500_000)) + "a")));
        // past 8 MB nothing is read
        Assert.Empty(Parse(Encoding.ASCII.GetBytes(Cue("00:00:01,000 --> 00:00:02,000", "x") + new string('\n', 9 * 1024 * 1024))));
    }

    [Fact]
    public void Random_bytes_never_crash()
    {
        var random = new Random(1);
        var pieces = new[] { "00:00:01,000 --> 00:00:02,000", "<i>", "</i>", "</b>", "<", ">", "{\\", "}", "&", "\n", "\n\n", "1", " --> ", "é" };
        for (var round = 0; round < 3000; round++)
        {
            var bytes = new byte[random.Next(0, 300)];
            random.NextBytes(bytes);
            Parse(bytes);
            Parse(string.Concat(Enumerable.Range(0, random.Next(0, 40)).Select(_ => pieces[random.Next(pieces.Length)])));
        }
    }

    [Fact]
    public void A_file_is_read_from_disk_and_one_too_big_is_not()
    {
        File.WriteAllText(_file, Cue("00:00:01,000 --> 00:00:02,000", "oi"));
        Assert.Equal("1000-2000|oi||\n", Out(KosVideoSubtitleLoad(_file, 1252, _buffer, _buffer.Length)));
        using (var f = new FileStream(_file, FileMode.Open)) f.SetLength(9 * 1024 * 1024);
        Assert.Equal("", Out(KosVideoSubtitleLoad(_file, 1252, _buffer, _buffer.Length)));
        Assert.Equal("", Out(KosVideoSubtitleLoad(_file + ".missing", 1252, _buffer, _buffer.Length)));
    }

    // ---- the clock ----

    static readonly string Timed = Cue("00:00:01,000 --> 00:00:05,000", "a") + Cue("00:00:02,000 --> 00:00:03,000", "b") + Cue("00:00:06,000 --> 00:00:07,000", "c");

    [Theory]
    [InlineData(999, 0, "")]
    [InlineData(1000, 0, "0")]
    [InlineData(2000, 0, "0,1")]    // two at once
    [InlineData(2999, 0, "0,1")]
    [InlineData(3000, 0, "0")]      // the end is not in
    [InlineData(5000, 0, "")]
    [InlineData(6500, 0, "2")]
    [InlineData(1000, 100, "")]     // 0.1 s later
    [InlineData(1100, 100, "0")]
    [InlineData(5050, 100, "0")]
    [InlineData(900, -100, "0")]    // 0.1 s earlier
    [InlineData(4950, -100, "")]
    public void The_lines_on_screen_at_a_time(long ms, long delay, string expected) => Assert.Equal(expected, Active(Timed, ms, delay));

    [Fact]
    public void At_most_six_cues_at_once() =>
        Assert.Equal("0,1,2,3,4,5", Active(string.Concat(Enumerable.Repeat(Cue("00:00:00,000 --> 00:00:09,000", "x"), 20)), 1000));

    // ---- the files beside a video ----

    string[] Match(string video, params string[] names) =>
        Out(KosVideoSubtitleMatch(video, string.Join('\n', names), "pt-BR", "por", _buffer, _buffer.Length)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Only_the_videos_own_files_best_first() =>
        Assert.Equal(
            ["film.pt-BR.srt|pt-BR", "Film.por.srt|por", "film.pt.vtt|pt", "FILM.SRT|", "film.en.forced.srt|en.forced", "film.es-419.srt|es-419"],
            Match("Film.mp4", "film.es-419.srt", "film.pt.vtt", "film.en.forced.srt", "FILM.SRT", "Film.por.srt", "film.pt-BR.srt",
                "film.2.srt", "film 2.srt", "films.srt", "film.srt.txt", "film.ass", "other.srt", "film.x.srt"));

    [Fact]
    public void A_dotted_video_name_keeps_its_dots() =>
        Assert.Equal(["a.b.2024.srt|", "a.b.2024.en.srt|en"], Match("a.b.2024.mkv", "a.b.2024.en.srt", "a.b.2024.srt", "a.b.srt"));

    // ---- what is remembered ----

    [Fact]
    public void The_size_and_whether_subtitles_are_used_are_remembered()
    {
        Assert.Equal(11, KosVideoReadSubtitleChoice(_key)); // medium, on
        Assert.Equal(1, KosVideoSaveSubtitleChoice(_key, 2, 0));
        Assert.Equal(2, KosVideoReadSubtitleChoice(_key));
        Assert.Equal(1, KosVideoSaveSubtitleChoice(_key, 0, 1));
        Assert.Equal(10, KosVideoReadSubtitleChoice(_key));
        using (var k = Registry.CurrentUser.CreateSubKey(_key))
        {
            k.SetValue("VideoSubtitleSize", 3, RegistryValueKind.DWord);
            k.SetValue("VideoSubtitles", "0", RegistryValueKind.String);
        }
        Assert.Equal(11, KosVideoReadSubtitleChoice(_key));
        Assert.Equal(-1, KosVideoReadSubtitleChoice(""));
        Assert.Equal(0, KosVideoSaveSubtitleChoice(null, 1, 1));
    }
}
