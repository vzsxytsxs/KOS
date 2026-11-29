using System.Runtime.InteropServices;
using System.Text;
using KosToolbox.Core.Execution;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Console tools write in the OEM code page (850 on a Portuguese Windows), so "Não" and "Endereço" arrive as single bytes. ProcessRunner reads
/// both streams in that code page unless the caller names an encoding.
/// </summary>
public class ProcessRunnerEncodingTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-enc-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* a test process still holds it: the temp folder is cleaned later */ } }

    static Encoding Cp(int n) => ProcessRunner.EncodingForCodePage(n);

    [DllImport("kernel32.dll")] static extern uint GetOEMCP();

    static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    [Fact]
    public void Code_page_850_and_437_bytes_decode_to_the_right_text()
    {
        // SYNTHETIC tool output: what netsh would print on a Portuguese (850) and an American (437) Windows
        Assert.Equal(850, Cp(850).CodePage);
        Assert.Equal(437, Cp(437).CodePage);
        Assert.Equal("Não", Cp(850).GetString([0x4E, 0xC6, 0x6F]));
        Assert.Equal("Endereço IP", Cp(850).GetString([0x45, 0x6E, 0x64, 0x65, 0x72, 0x65, 0x87, 0x6F, 0x20, 0x49, 0x50]));
        Assert.Equal("Endereço", Cp(437).GetString([0x45, 0x6E, 0x64, 0x65, 0x72, 0x65, 0x87, 0x6F]));
        Assert.Equal("Endereço", Cp(850).GetString([0x45, 0x6E, 0x64, 0x65, 0x72, 0x65, 0x87, 0x6F])); // ç is 0x87 in both
        Assert.NotEqual("Não", Cp(437).GetString([0x4E, 0xC6, 0x6F])); // 0xC6 is a box-drawing character in 437: the page matters
        // an unknown page falls back to UTF-8 (the old default) instead of throwing
        Assert.Equal(Encoding.UTF8.CodePage, Cp(99999).CodePage);
    }

    [Fact]
    public void The_default_is_the_oem_code_page_of_this_machine() => Assert.Equal((int)GetOEMCP(), ProcessRunner.OemEncoding.CodePage);

    string FileWith(Encoding e, string text)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllBytes(path, e.GetBytes(text));
        return path;
    }

    [Fact]
    public async Task Output_from_a_console_tool_is_decoded_in_the_oem_code_page_by_default()
    {
        var oem = Cp((int)GetOEMCP());
        var path = FileWith(oem, "Endereço"); // ç exists in every OEM page of Western Europe and the Americas (437, 850, 860, 863, 865)
        if (!oem.GetString(oem.GetBytes("Endereço")).Equals("Endereço")) return; // an OEM page without ç (not Latin): nothing to prove here
        var r = await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(path)}");
        Assert.Equal(0, r.ExitCode);
        Assert.Equal("Endereço", r.Output.Trim());
        // ... and standard error is read the same way
        var e = await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(path)} 1>&2");
        Assert.Equal("Endereço", e.Output.Trim());
    }

    [Fact]
    public async Task An_explicit_encoding_wins_for_both_streams()
    {
        var path = FileWith(Encoding.UTF8, "Não Endereço");
        var utf8 = await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(path)}", encoding: Encoding.UTF8);
        Assert.Equal("Não Endereço", utf8.Output.Trim());
        var utf8Err = await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(path)} 1>&2", encoding: Encoding.UTF8);
        Assert.Equal("Não Endereço", utf8Err.Output.Trim());
        // the default does not decode UTF-8 as UTF-8 (on any OEM page that is not 65001)
        if (ProcessRunner.OemEncoding.CodePage != Encoding.UTF8.CodePage)
            Assert.NotEqual("Não Endereço", (await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(path)}")).Output.Trim());
        // sfc style: UTF-16 named by the caller
        var utf16 = FileWith(Encoding.Unicode, "Não");
        var r = await ProcessRunner.RunAsync(Cmd, $"/c type {ProcessRunner.Quote(utf16)}", encoding: Encoding.Unicode);
        Assert.Contains("Não", r.Output);
    }
}
