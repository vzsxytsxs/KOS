using System.Diagnostics;
using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The "Take Ownership" Explorer verbs (TheKOS_reg.reg) start bin\2\TakeOwnership.ps1 with the path as ONE argument of -File. The path of a file
/// is chosen by whoever made the file, so a name must never become code (PowerShell or cmd) and never several arguments. The tests run the real
/// command line of each verb, as Explorer would build it, with the helper's -Plan switch (it prints the commands and runs nothing).
/// </summary>
public class TakeOwnershipVerbTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-own-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* a test process still holds it: the temp folder is cleaned later */ } }

    const string FileVerb = @"HKEY_CLASSES_ROOT\*\shell\KosTakeOwnership\command";
    const string DirectoryVerb = @"HKEY_CLASSES_ROOT\Directory\shell\runas\command";
    const string DriveVerb = @"HKEY_CLASSES_ROOT\Drive\shell\runas\command";

    const string PowerShellInReg = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
    const string HelperInReg = @"C:\ProgramData\TheKOS\bin\2\TakeOwnership.ps1";

    static string Helper => Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "2", "TakeOwnership.ps1");
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>Names an attacker can give a file (NTFS has no " in names, so none here): quotes of every kind, $, `, &amp;, ;, %, ^, spaces, %NAME%.</summary>
    public static IEnumerable<object[]> Names() =>
    [
        ["it's"], ["\u2018curly\u2019"], ["\u201Alow\u201B"], ["a$b"], ["a`b"], ["a&b"], ["a;b"], ["100%"], ["%PATH%"], ["%SystemRoot%"], ["a^b"], ["a b"],
        ["(x)"], ["a!b"], ["a,b"], ["a=b"], ["';Remove-Item x;'"], ["$(Get-Date)"],
    ];

    static (int Exit, string Output, string Error) Exec(string file, string rawArguments)
    {
        var psi = new ProcessStartInfo(file, rawArguments)
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
        using var p = Process.Start(psi)!;
        var e = p.StandardError.ReadToEndAsync(); var o = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000), "powershell did not finish");
        return (p.ExitCode, o, e.Result);
    }

    /// <summary>The verb's own command line with %1 filled in and -Plan added, started as Explorer starts it (the image's fixed paths pointed at this checkout).</summary>
    static (int Exit, List<string[]> Steps) RunVerb(string verb, string path)
    {
        var command = ImageLanguageTests.RegCommand(verb, "@");
        Assert.StartsWith(PowerShellInReg + " ", command);
        var rest = command[(PowerShellInReg.Length + 1)..].Replace("%1", path).Replace(HelperInReg, Helper) + " -Plan";
        var (exit, output, _) = Exec(PowerShell, rest);
        return (exit, output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r').Split('\t')).ToList());
    }

    static string System32(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    [Theory]
    [InlineData(FileVerb)]
    [InlineData(DirectoryVerb)]
    [InlineData(DriveVerb)]
    public void EveryVerbStartsTheHelperWithFixedPathsAndNoCodeOfItsOwn(string verb)
    {
        var command = ImageLanguageTests.RegCommand(verb, "@");
        Assert.Equal(command, ImageLanguageTests.RegCommand(verb, "IsolatedCommand"));
        Assert.StartsWith(PowerShellInReg + " -NoProfile -NonInteractive -ExecutionPolicy Bypass ", command);
        Assert.Contains($"-File \"{HelperInReg}\" \"%1", command);
        Assert.DoesNotContain("-Command", command, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cmd", command, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%SystemRoot%", command); // an environment variable of the user must not choose the program
        Assert.Equal(1, command.Split("%1").Length - 1); // the name is in the command once, as the last argument
        Assert.EndsWith(verb == DriveVerb ? "\"%1\\\"" : "\"%1\"", command);
        // folder and drive verbs are named runas: that is what makes Explorer ask for administrator rights. The file verb is not (a file type's own runas verb would hide
        // it, and Start-Process -Verb RunAs on a .txt would take its ownership): it is KosTakeOwnership and the helper elevates. The old verb names are removed.
        var reg = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "bin", "2", "TheKOS_reg.reg"));
        Assert.Contains(@"[-HKEY_CLASSES_ROOT\*\shell\TakeOwnership]", reg);
        Assert.Contains(@"[-HKEY_CLASSES_ROOT\*\shell\runas]", reg);
        Assert.DoesNotContain(@"[HKEY_CLASSES_ROOT\*\shell\runas", reg);
        Assert.Contains(@"[-HKEY_CLASSES_ROOT\Directory\shell\TakeOwnership]", reg);
        Assert.DoesNotContain(@"[HKEY_CLASSES_ROOT\Directory\shell\TakeOwnership", reg);
    }

    [Theory, MemberData(nameof(Names))]
    public void ADirectoryNameReachesTakeownAndIcaclsAsOneLiteralArgument(string name)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(path);
        var (exit, steps) = RunVerb(DirectoryVerb, path);
        Assert.Equal(0, exit);
        Assert.Equal(2, steps.Count);
        Assert.Equal([System32("takeown.exe"), "/f", path, "/a", "/r", "/d", ImageLanguageTests.RealYesLetter()], steps[0]);
        Assert.Equal([System32("icacls.exe"), path, "/grant", "*S-1-5-32-544:F", "/t", "/c", "/l", "/q"], steps[1]);
        Assert.True(Directory.Exists(path)); // nothing was run: the name was not code
    }

    [Theory, MemberData(nameof(Names))]
    public void AFileNameReachesTakeownAndIcaclsAsOneLiteralArgument(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, "x");
        var (exit, steps) = RunVerb(FileVerb, path);
        Assert.Equal(0, exit);
        Assert.Equal(2, steps.Count);
        Assert.Equal([System32("takeown.exe"), "/f", path, "/a"], steps[0]);
        Assert.Equal([System32("icacls.exe"), path, "/grant", "*S-1-5-32-544:F", "/t", "/c", "/l"], steps[1]);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void ADriveRootKeepsItsBackslashAndIsTakenRecursively()
    {
        var (exit, steps) = RunVerb(DriveVerb, @"C:\");
        Assert.Equal(0, exit);
        Assert.Equal([System32("takeown.exe"), "/f", @"C:\", "/a", "/r", "/d", ImageLanguageTests.RealYesLetter()], steps[0]);
        Assert.Equal(@"C:\", steps[1][1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"relative\path")]
    [InlineData(@"C:\a\""b")] // what the command line looks like for C:\a"b
    public void APathThatIsNotRootedOrHasAQuoteIsRefusedWithoutAPlan(string argument)
    {
        var (exit, output, _) = Exec(PowerShell, $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Helper}\" \"{argument}\" -Plan");
        Assert.Equal(2, exit);
        Assert.Equal("", output.Trim());
    }

    /// <summary>The helper's own functions, dot-sourced in a PowerShell that prints in UTF-8.</summary>
    static string RunFunctions(string body)
    {
        var script = $"[Console]::OutputEncoding = [Text.Encoding]::UTF8; . '{Helper}'; {body}";
        var (exit, output, error) = Exec(PowerShell, $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {Convert.ToBase64String(Encoding.Unicode.GetBytes(script))}");
        Assert.True(exit == 0, error);
        return output.Replace("\r\n", "\n").TrimEnd('\n');
    }

    /// <summary>A PowerShell single-quoted string: ' and the curly quotes U+2018..U+201B all end it, so each is doubled.</summary>
    static string PsLiteral(string s) => "'" + new string(s.SelectMany(c => c is '\'' or '‘' or '’' or '‚' or '‛' ? new[] { c, c } : new[] { c }).ToArray()) + "'";

    [Fact]
    public void TheArgumentsArriveInAProgramExactlyAsTheyAreInThePlan()
    {
        // Invoke-Native is what runs takeown/icacls; here it runs a script that prints the arguments it received
        var dump = Path.Combine(_dir, "dump.ps1");
        File.WriteAllText(dump, "foreach ($a in $args) { 'ARG=' + $a }");
        var paths = new[] { @"C:\plain", @"C:\it's", "C:\\\u2018curly\u2019", @"C:\a$b", @"C:\a`b", @"C:\a&b;c", @"C:\100%", @"C:\%PATH%", @"C:\a^b", @"C:\a b", @"C:\a b\", @"D:\" };
        var body = $"foreach ($p in @({string.Join(",", paths.Select(PsLiteral))})) {{ " +
                   $"$steps = Get-Steps $p 'Y'; $null = Invoke-Native '{PowerShell}' @('-NoProfile', '-NonInteractive', '-File', '{dump}', $steps[0].Args[1]) }}";
        var got = RunFunctions(body).Split('\n').ToList();
        Assert.Equal(paths.Select(p => "ARG=" + p).ToList(), got);
    }

    [Theory]
    [InlineData(@"C:\plain", @"C:\plain")]
    [InlineData(@"C:\a b\c.txt", @"C:\a b\c.txt")]
    [InlineData(@"D:\", @"D:\\")] // the backslash before the closing quote is doubled
    [InlineData(@"C:\a b\", @"C:\a b\\")]
    public void TheElevatedRelaunchGetsThePathAsOneQuotedArgumentAndTheMarkerThatStopsALoop(string path, string quoted)
    {
        var line = RunFunctions($@"Get-ElevationArguments 'C:\ProgramData\TheKOS\bin\2\TakeOwnership.ps1' '{path}'");
        Assert.Equal("-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"C:\\ProgramData\\TheKOS\\bin\\2\\TakeOwnership.ps1\" \"" + quoted + "\" -Elevated", line);
    }

    [Fact]
    public void TheYesLetterIsTheOneChoiceOfThisWindowsPrints() =>
        Assert.Equal(ImageLanguageTests.RealYesLetter(), RunFunctions("Get-YesLetter"));

    [Fact]
    public void TheYesLetterIsReadFromTheChoicePromptAndDefaultsToY()
    {
        // SYNTHETIC prompts: what choice prints on a Portuguese, a German and a Cyrillic Windows, and text that is no prompt
        var got = RunFunctions("'[S,N]?', '[J,N]?', '[\u0414,\u041D]?', ' [s,n]?', '', 'no prompt', '[,N]?', '[SS,N]?' | ForEach-Object { Get-LetterFromPrompt $_ }");
        Assert.Equal(["S", "J", "\u0414", "s", "Y", "Y", "Y", "Y"], got.Split('\n'));
    }
}
