using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The "Hash" Explorer verbs (TheKOS_reg.reg, HKCR\*\shell\hash) start bin\3\Hash.ps1 with the path as ONE argument of -File. They used to
/// run <c>powershell -noexit get-filehash -literalpath '%1' ...</c>, and a downloaded file named <c>a';New-Item pwned;echo '.txt</c> ran its code
/// as the user who picked Hash. The tests run each verb's real command line, as Explorer builds it, on such names.
/// </summary>
public class HashVerbTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-hash-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* a test process still holds it: the temp folder is cleaned later */ } }

    const string PowerShellInReg = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
    const string HelperInReg = @"C:\ProgramData\TheKOS\bin\3\Hash.ps1";
    const string Marker = "pwned"; // what the names below create in the working folder if PowerShell runs them as code

    static string Helper => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "3", "Hash.ps1");
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    static string Verb(string menu) => $@"HKEY_CLASSES_ROOT\*\shell\hash\shell\{menu}\command";

    static readonly string[] All = ["SHA1", "SHA256", "SHA384", "SHA512", "MACTripleDES", "MD5", "RIPEMD160"];

    public static TheoryData<string, string> Verbs() => new()
    {
        { "01menu", "SHA1" }, { "02menu", "SHA256" }, { "03menu", "SHA384" }, { "04menu", "SHA512" },
        { "05menu", "MACTripleDES" }, { "06menu", "MD5" }, { "07menu", "RIPEMD160" }, { "08menu", "All" },
    };

    /// <summary>Names that break out of a single-quoted PowerShell literal (the first one ran New-Item through the old verbs) or are code in other ways.</summary>
    public static TheoryData<string> Names() => new()
    {
        $"a';New-Item {Marker};echo '.txt", $"a';ni {Marker};#.txt", $"$(New-Item {Marker}).txt", $"a\u2019;ni {Marker};#.txt", $"a`;ni {Marker};#.txt",
    };

    [Theory, MemberData(nameof(Verbs))]
    public void EveryVerbStartsTheHelperWithFixedPathsAndThePathAsOneArgument(string menu, string algorithm) =>
        Assert.Equal($"{PowerShellInReg} -NoProfile -NoExit -ExecutionPolicy Bypass -File \"{HelperInReg}\" \"%1\" {algorithm}", ImageLanguageTests.RegCommand(Verb(menu), "@"));

    [Fact]
    public void TheHelperLivesInAFolderThatStays()
    {
        Assert.True(File.Exists(Helper));
        Assert.False(File.Exists(Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "2", "Hash.ps1")));
    }

    /// <summary>The verb's own command line with %1 filled in, started as Explorer starts it (the helper's fixed path pointed at this checkout) in
    /// <see cref="_dir"/>. -NoExit stays: with stdin closed PowerShell ends after the script, as the window would wait for the user.</summary>
    (int Exit, string Output, string Error) RunVerb(string menu, string path)
    {
        var command = ImageLanguageTests.RegCommand(Verb(menu), "@");
        Assert.StartsWith(PowerShellInReg + " ", command);
        return Exec(command[(PowerShellInReg.Length + 1)..].Replace(HelperInReg, Helper).Replace("%1", path));
    }

    (int Exit, string Output, string Error) Exec(string arguments)
    {
        var psi = new ProcessStartInfo(PowerShell, arguments)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = _dir,
        };
        psi.Environment.Remove("PSModulePath"); // Windows PowerShell then uses its default module folders, the same set Explorer's system value gives; a PowerShell 7 parent (CI) would hand down 7's modules
        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var e = p.StandardError.ReadToEndAsync(); var o = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000), "powershell did not finish");
        return (p.ExitCode, o, e.Result);
    }

    /// <summary>The Format-List blocks of the output as (algorithm, hash); whitespace is dropped first, as Format-List wraps long values.</summary>
    static List<(string Algorithm, string Hash)> Blocks(string output) =>
        Regex.Matches(Regex.Replace(output, @"\s", ""), "Algorithm:(\\w+)Hash:([0-9A-F]+)Path:").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

    static string? Known(string algorithm, byte[] data) => algorithm switch
    {
        "SHA1" => Convert.ToHexString(SHA1.HashData(data)),
        "SHA256" => Convert.ToHexString(SHA256.HashData(data)),
        "SHA384" => Convert.ToHexString(SHA384.HashData(data)),
        "SHA512" => Convert.ToHexString(SHA512.HashData(data)),
        "MD5" => Convert.ToHexString(MD5.HashData(data)),
        _ => null, // RIPEMD160 is not in .NET 8; MACTripleDES gets a random key on every run
    };

    static void AssertHashes(string[] algorithms, string output, byte[] data)
    {
        var blocks = Blocks(output);
        Assert.Equal(algorithms.Select(a => a.ToUpperInvariant()), blocks.Select(b => b.Algorithm)); // Get-FileHash prints MACTRIPLEDES
        foreach (var (algorithm, hash) in blocks)
        {
            Assert.Equal(algorithm switch { "MACTRIPLEDES" => 16, "MD5" => 32, "SHA1" or "RIPEMD160" => 40, "SHA256" => 64, "SHA384" => 96, _ => 128 }, hash.Length);
            if (Known(algorithm, data) is { } expected) Assert.Equal(expected, hash);
        }
    }

    [Theory, MemberData(nameof(Verbs))]
    public void EveryVerbPrintsTheHashOfAFileWhoseNameIsCodeAndRunsNothingElse(string menu, string algorithm)
    {
        var path = Path.Combine(_dir, $"a';New-Item {Marker};echo '.txt");
        var data = Encoding.UTF8.GetBytes("kos hash " + algorithm);
        File.WriteAllBytes(path, data);
        var (exit, output, error) = RunVerb(menu, path);
        Assert.True(error.Trim().Length == 0, "stderr: " + error);
        Assert.Equal(0, exit);
        AssertHashes(algorithm == "All" ? All : [algorithm], output, data);
        Assert.False(File.Exists(Path.Combine(_dir, Marker)), "the file name ran as code");
    }

    [Theory, MemberData(nameof(Names))]
    public void ANameIsOneLiteralPathWhateverItHolds(string name)
    {
        var path = Path.Combine(_dir, name);
        var data = Encoding.UTF8.GetBytes(name);
        File.WriteAllBytes(path, data);
        var (exit, output, error) = RunVerb("02menu", path);
        Assert.True(error.Trim().Length == 0, "stderr: " + error);
        Assert.Equal(0, exit);
        AssertHashes(["SHA256"], output, data);
        Assert.Equal([path], Directory.GetFileSystemEntries(_dir)); // nothing was created, renamed or deleted
    }

    [Theory]
    [InlineData("SHA256;New-Item pwned")]
    [InlineData("SHA3")]
    public void AnAlgorithmNotInTheMenuIsRefused(string algorithm)
    {
        var path = Path.Combine(_dir, "x.txt");
        File.WriteAllText(path, "x");
        var (exit, output, error) = Exec($"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Helper}\" \"{path}\" \"{algorithm}\"");
        Assert.NotEqual(0, exit);
        Assert.Empty(Blocks(output));
        Assert.Contains("'Algorithm'", error); // the parameter's name is in the error in any Windows language
        Assert.Equal([path], Directory.GetFileSystemEntries(_dir));
    }
}
