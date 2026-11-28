using KosToolbox.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// A folder name a user chose must stay text in every PowerShell command KOS Setup builds. PowerShell ends a single-quoted string at U+2018, U+2019, U+201A and U+201B as well as
/// at the ASCII apostrophe, so a name like x’;New-Item marker.txt;’y would run a command if only the ASCII one were doubled. The scripts are the .iss's own (IssPowershell), run
/// on temp folders with such names and a marker the injected command would create; Inno is not run.
/// </summary>
public sealed class InstallerQuotingTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-quoting-");
    readonly string _cwd;
    readonly ITestOutputHelper _out;

    public InstallerQuotingTests(ITestOutputHelper output)
    {
        _out = output;
        _cwd = Directory.CreateDirectory(Path.Combine(_root, "cwd")).FullName; // where an injected New-Item marker.txt would land
    }

    public void Dispose() => TestLinks.Delete(_root);

    /// <summary>
    /// A folder whose name closes the quote and runs a command, then comments out the rest of the (one-line) script. The part before the quote is a folder that exists, as an
    /// attacker would make it, so the first statement of a script that takes the unescaped name still succeeds and the injected one is reached. Shape 0 suits a statement at the top
    /// level; shape 1 first closes the "try {" that FolderTreeProblem is in; shape 2 first closes a method call, as in CheckTree's Push('...'). In a script a shape doesn't fit,
    /// the line doesn't parse and nothing runs (also safe): the premise test names the shape that does run for each script.
    /// </summary>
    string EvilFolder(char quote, int shape)
    {
        Directory.CreateDirectory(Path.Combine(_root, "x")); // a folder named x, so the path up to the quote exists
        var name = shape switch
        {
            0 => $"x{quote};New-Item marker.txt;#",
            1 => $"x{quote};New-Item marker.txt;}}catch{{}};#",
            _ => $"x{quote});New-Item marker.txt;#",
        };
        var dir = Path.Combine(_root, name);
        AdminFolder.Prepare(_root, dir); // born protected, owned by the Administrators
        return dir;
    }

    string Found() => Path.Combine(_root, "found-" + Guid.NewGuid().ToString("N") + ".txt");

    public static IEnumerable<object[]> Quotes() =>
        new[] { '\'', '\u2018', '\u2019', '\u201A', '\u201B' }.SelectMany(c => new[] { new object[] { c, 0 }, new object[] { c, 1 }, new object[] { c, 2 } });

    [Theory]
    [MemberData(nameof(Quotes))]
    public void A_folder_name_with_any_of_the_five_quote_characters_stays_text_in_every_script_that_takes_a_path(char quote, int shape)
    {
        if (TestLinks.NotElevated(_out)) return;
        var dir = EvilFolder(quote, shape);
        var values = new Dictionary<string, string> { ["Dir"] = dir, ["Quoted"] = dir, ["Found"] = Found(), ["Own"] = "$false" };

        // each shape against the scripts it fits (the premise test below shows those four DO run the name when the quoting is only ASCII); LockOne takes shape 0 and, as its
        // Get-Acl is inside parentheses, shows the other safe outcome: a line that doesn't parse
        var scripts = shape switch
        {
            0 => new[] { ("OwnedByAdmins", (string?)null), ("CheckFolder", null), ("LockOne", "$w = ") },
            1 => new[] { ("FolderTreeProblem", (string?)null) },
            _ => new[] { ("CheckTree", (string?)null) },
        };
        foreach (var (procedure, marker) in scripts)
        {
            var (exit, stdout, stderr) = IssPowershell.Run(IssPowershell.Script(procedure, marker, values), _cwd);

            Assert.False(File.Exists(Path.Combine(_cwd, "marker.txt")), $"{procedure}: the name was run as a command (quote U+{(int)quote:X4}, shape {shape})");
            Assert.True(exit == 0, $"{procedure}: exit {exit} [stdout: {stdout.Trim()}] [stderr: {stderr.Trim()}]"); // a clean admin-owned folder still passes: the name was read as a name
        }
    }

    [Theory]
    [InlineData("FolderTreeProblem", 1)]
    [InlineData("OwnedByAdmins", 0)]
    [InlineData("CheckFolder", 0)]
    [InlineData("CheckTree", 2)]
    public void The_premise_a_script_that_doubles_only_the_ASCII_quote_runs_a_U2019_name(string procedure, int shape)
    {
        // If this didn't create the marker, the test above would prove nothing. The script is the .iss's, with the old escaping (ASCII apostrophe only) put in for PsQuote.
        if (TestLinks.NotElevated(_out)) return;
        var dir = EvilFolder('\u2019', shape);
        var script = IssPowershell.Script(procedure, null, new Dictionary<string, string> { ["Dir"] = "unused", ["Found"] = Found(), ["Own"] = "$false" })
            .Replace(IssPowershell.PsQuote("unused"), dir.Replace("'", "''"));

        var r = IssPowershell.Run(script, _cwd);

        Assert.True(File.Exists(Path.Combine(_cwd, "marker.txt")), $"an ASCII-only doubling should have run the name: exit {r.Exit} [stdout: {r.Stdout.Trim()}] [stderr: {r.Stderr.Trim()}]");
    }

    [Fact]
    public void PsQuote_doubles_all_five_quote_characters()
    {
        foreach (var q in new[] { '\'', '\u2018', '\u2019', '\u201A', '\u201B' })
            Assert.Equal($"a{q}{q}b", IssPowershell.PsQuote($"a{q}b"));
        Assert.Equal("plain C:\\x\\$y`z", IssPowershell.PsQuote("plain C:\\x\\$y`z")); // nothing else is special inside single quotes
        Assert.Equal("\u2019\u2019''\u2018\u2018", IssPowershell.PsQuote("\u2019'\u2018")); // a mix stays in aligned pairs
    }

    [Fact]
    public void Every_PowerShell_the_script_builds_gets_its_names_from_PsQuote_and_the_ASCII_only_doubling_is_gone()
    {
        var iss = IssPowershell.Iss();
        var withoutHelper = iss.Replace(IssPowershell.Procedure("PsQuote"), "");
        Assert.DoesNotContain("StringChangeEx(", withoutHelper); // no private quote doubling left anywhere else
        foreach (var (procedure, assignment) in new[]
        {
            ("InstallRuntime", "Quoted := PsQuote("), ("InstallRuntime", "Signer := PsQuote("), ("CheckFolder", "Dir := PsQuote("), ("OwnedByAdmins", "Dir := PsQuote("),
            ("CheckTree", "Dir := PsQuote("), ("CheckTree", "Found := PsQuote("), ("LockOne", "Quoted := PsQuote("), ("FolderTreeProblem", "Dir := PsQuote("), ("FolderTreeProblem", "Found := PsQuote("),
        })
            Assert.Contains(assignment, IssPowershell.Procedure(procedure));
        // the walk over a folder a user can add to also keeps names that aren't plain ASCII out of every command
        var guarded = IssPowershell.Procedure("DelDataGuarded");
        Assert.Contains("PlainName(Find.Name)", guarded);
        Assert.True(guarded.IndexOf("PlainName(Find.Name)", StringComparison.Ordinal) < guarded.IndexOf("SafeToDelete(Path)", StringComparison.Ordinal));
    }

    // ---------- generic rights in the permission read-back ----------

    [Theory]
    [InlineData("GA")] // GENERIC_ALL (0x10000000)
    [InlineData("GW")] // GENERIC_WRITE (0x40000000)
    public void The_permission_read_back_of_LockOne_refuses_a_Users_entry_with_generic_all_or_generic_write(string generic)
    {
        if (TestLinks.NotElevated(_out)) return;
        var dir = Path.Combine(_root, "locked");
        AdminFolder.Prepare(_root, dir);
        var values = new Dictionary<string, string> { ["Dir"] = dir, ["Quoted"] = dir, ["Found"] = Found(), ["Own"] = "$false" };
        Assert.Equal(0, IssPowershell.Run(IssPowershell.Script("LockOne", "$w = ", values), _cwd).Exit); // as set: passes

        TestLinks.Icacls($"\"{dir}\" /grant *S-1-5-32-545:({generic})");

        var (exit, stdout, stderr) = IssPowershell.Run(IssPowershell.Script("LockOne", "$w = ", values), _cwd);

        Assert.True(exit == 1, $"exit {exit} [stdout: {stdout.Trim()}] [stderr: {stderr.Trim()}]");
    }
}
