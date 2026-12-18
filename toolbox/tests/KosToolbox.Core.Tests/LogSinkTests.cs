using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The shared log (Toolbox and governor): where each kind of process writes, that the administrators' folder is made with the hardened rule, that nothing is ever written
/// or deleted through a link, and that the old user-writable folder is left alone. L1/L2 in temp folders (junctions by mklink /J; file symbolic links need administrator,
/// so those cases return early in a standard-user shell and run in the elevated dev shell and in CI).
/// </summary>
[Collection("AppPaths.DataRoot")] // one test reads the statics other classes point at their own temp folders
public sealed class LogSinkTests : IDisposable
{
    readonly string _root = TestLinks.NewTemp("kos-logsink-");
    string UserDir => Path.Combine(_root, "user", "Logs");
    readonly ITestOutputHelper _out;
    public LogSinkTests(ITestOutputHelper output) => _out = output;
    public void Dispose() => TestLinks.Delete(_root);

    LogSink Sink(bool elevated, long maxBytes = LogSink.DefaultMaxFileBytes, int days = LogSink.DefaultRetentionDays, int files = LogSink.DefaultMaxFiles, string prefix = "toolbox") =>
        new("Toolbox", prefix, () => _root, () => UserDir, maxBytes, days, files) { IsElevated = () => elevated };

    static string ReadAll(string dir) => string.Concat(Directory.GetFiles(dir, "*.log").OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText));

    static bool TrySymlink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return false; } // no privilege to make one: nothing to test here
    }

    // ---------- where each process writes ----------

    [Fact]
    public void An_elevated_process_writes_the_administrators_folder_which_is_born_protected_and_never_the_old_Logs_folder()
    {
        if (TestLinks.NotElevated(_out)) return; // Prepare gives the Administrators group as owner: only an administrator can
        var s = Sink(elevated: true);
        s.Info("hello");

        var dir = Path.Combine(_root, "ElevatedLogs", "Toolbox");
        Assert.Equal(dir, s.Directory);
        Assert.Equal(dir, s.ElevatedDirectory);
        Assert.Contains("hello", File.ReadAllText(s.CurrentFile));
        Assert.StartsWith(dir, s.CurrentFile);
        Assert.Null(s.Problem);
        foreach (var p in new[] { Path.Combine(_root, "ElevatedLogs"), dir })
        {
            var acl = new DirectoryInfo(p).GetAccessControl();
            Assert.True(acl.AreAccessRulesProtected, p);
            Assert.Equal(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), acl.GetOwner(typeof(SecurityIdentifier)));
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.ChangePermissions;
            foreach (var r in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Where(r => r.IdentityReference == users))
                Assert.Equal((FileSystemRights)0, r.FileSystemRights & write);
        }
        Assert.False(Directory.Exists(Path.Combine(_root, "Logs"))); // the legacy folder is not created, written or opened to users
        Assert.False(Directory.Exists(UserDir));
    }

    [Fact]
    public void A_process_that_is_not_elevated_writes_under_the_users_profile_and_never_touches_ProgramData()
    {
        var s = Sink(elevated: false);
        s.Warn("normal");

        Assert.Equal(UserDir, s.Directory);
        Assert.Contains("[WARN]", File.ReadAllText(s.CurrentFile));
        Assert.StartsWith(UserDir, s.CurrentFile);
        Assert.False(Directory.Exists(Path.Combine(_root, "ElevatedLogs")));
        Assert.False(Directory.Exists(Path.Combine(_root, "Logs")));
    }

    [Fact]
    public void The_toolbox_and_the_governor_log_to_the_paths_of_the_design()
    {
        // Static instances: the sandbox points both roots at a temp folder, so nothing here reaches the host.
        Assert.Equal(Path.Combine(AppPaths.TheKosRoot, "ElevatedLogs", "Toolbox"), Log.ElevatedDirectory);
        Assert.Equal(Path.Combine(AppPaths.DataRoot, "Logs"), Log.UserDirectory);
        Assert.Equal(Elevation.IsAdmin ? Log.ElevatedDirectory : Log.UserDirectory, Log.Directory);
        Assert.StartsWith(Log.Directory, Log.CurrentFile);
        Assert.EndsWith(".log", Log.CurrentFile);
        Assert.Contains("toolbox-", Path.GetFileName(Log.CurrentFile));
    }

    // ---------- links ----------

    [Fact]
    public void A_junction_in_place_of_the_administrators_folder_or_of_its_parent_is_refused_and_nothing_is_written_through_it()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var parentLinked = Path.Combine(_root, "ElevatedLogs");
        TestLinks.Junction(parentLinked, target);

        var s = Sink(elevated: true);
        s.Error("through the parent");
        Assert.NotNull(s.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(target));

        Directory.Delete(parentLinked); // the junction only
        if (TestLinks.NotElevated(_out)) return; // the next part needs the folders to be made first
        Directory.CreateDirectory(parentLinked);
        TestLinks.OwnByAdministrators(parentLinked);
        TestLinks.Junction(Path.Combine(parentLinked, "Toolbox"), target);
        var s2 = Sink(elevated: true);
        s2.Initialize();
        s2.Error("through the folder");
        Assert.NotNull(s2.Problem);
        Assert.Contains("link", s2.Problem, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [Fact]
    public void A_junction_in_place_of_the_users_folder_is_refused_too()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(UserDir)!);
        TestLinks.Junction(UserDir, target);

        var s = Sink(elevated: false);
        s.Info("x");

        Assert.NotNull(s.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_folder_swapped_for_a_junction_after_it_was_prepared_is_refused_on_the_next_line(bool elevated)
    {
        if (elevated && TestLinks.NotElevated(_out)) return;
        var s = Sink(elevated);
        s.Info("prepared");
        Assert.Null(s.Problem);
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        Directory.Delete(s.Directory, true);
        TestLinks.Junction(s.Directory, target);

        s.Info("must not go through the new link");

        Assert.NotNull(s.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_append_never_goes_through_a_log_file_that_is_a_link(bool elevated)
    {
        if (elevated && TestLinks.NotElevated(_out)) return;
        var s = Sink(elevated);
        s.Info("first line makes the folder");
        var file = s.CurrentFile;
        var target = Path.Combine(_root, "target.txt");
        File.WriteAllText(target, "untouched");
        File.Delete(file);
        if (!TrySymlink(file, target)) return;

        s.Info("must not reach the target");

        Assert.Equal("untouched", File.ReadAllText(target));
        Assert.NotNull(s.Problem);
        Assert.Contains("link", s.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prune_never_deletes_through_a_folder_that_is_a_link(bool elevated)
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var old = Path.Combine(target, "toolbox-20200101.log");
        File.WriteAllText(old, "x");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-400));
        var s = Sink(elevated);
        var dir = s.Directory;
        Directory.CreateDirectory(Path.GetDirectoryName(dir)!);
        TestLinks.Junction(dir, target);

        Assert.Empty(s.Prune());
        s.Initialize(); // prepares and prunes: both refuse

        Assert.True(File.Exists(old));
    }

    [Fact]
    public void Prune_leaves_a_file_that_is_a_link_alone_and_does_not_count_it()
    {
        var s = Sink(elevated: false, files: 2);
        Directory.CreateDirectory(UserDir);
        var outside = Path.Combine(_root, "outside.log");
        File.WriteAllText(outside, "x");
        var link = Path.Combine(UserDir, "toolbox-20200101.log");
        if (!TrySymlink(link, outside)) return;
        File.SetLastWriteTime(link, DateTime.Now.AddDays(-400)); // would be removed by age, if it were counted
        var now = DateTime.Now;
        for (var i = 0; i < 2; i++) { var f = Path.Combine(UserDir, $"toolbox-2026010{i}.log"); File.WriteAllText(f, "x"); File.SetLastWriteTime(f, now.AddHours(-i)); }

        var removed = s.Prune();

        Assert.Empty(removed);
        Assert.True(File.Exists(outside));
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal(3, Directory.GetFiles(UserDir).Length);
    }

    // ---------- the folder rule ----------

    [Fact]
    public void A_folder_owned_by_a_user_is_refused_and_its_ACL_is_not_rewritten()
    {
        var parent = Directory.CreateDirectory(Path.Combine(_root, "ElevatedLogs")).FullName;
        var dir = Directory.CreateDirectory(Path.Combine(parent, "Toolbox")).FullName;
        TestLinks.OwnByCurrentUser(dir);
        var before = TestLinks.Sddl(dir);
        var s = Sink(elevated: true);

        s.Info("not here");

        Assert.NotNull(s.Problem);
        Assert.Empty(Directory.GetFiles(dir));
        Assert.Equal(before, TestLinks.Sddl(dir));
    }

    [Fact]
    public void Prune_never_throws_even_when_the_folder_cannot_be_worked_out_and_an_unreadable_path_only_reports_a_problem()
    {
        // The engine calls Prune at start: an unexpected error must not escape.
        var broken = new LogSink("Toolbox", "toolbox", () => throw new IOException("the root can't be read"), () => UserDir) { IsElevated = () => true };
        Assert.Empty(broken.Prune());

        var unreadable = new LogSink("Toolbox", "toolbox", () => @"C:\foo:bar", () => UserDir) { IsElevated = () => true };
        unreadable.Initialize();
        unreadable.Error("nowhere to go");
        Assert.NotNull(unreadable.Problem);
        Assert.Empty(unreadable.Prune());
    }

    [Fact]
    public void A_TheKOS_root_owned_by_a_user_makes_the_elevated_log_refuse()
    {
        TestLinks.OwnByCurrentUser(_root); // the "TheKOS" folder of this sink
        var s = Sink(elevated: true);

        s.Initialize();
        s.Error("not under a root a user owns");

        Assert.NotNull(s.Problem);
        Assert.False(Directory.Exists(Path.Combine(_root, "ElevatedLogs")));
    }

    [Fact]
    public void An_existing_administrators_folder_is_used_as_it_is_and_its_ACL_never_changes()
    {
        if (TestLinks.NotElevated(_out)) return;
        var parent = Directory.CreateDirectory(Path.Combine(_root, "ElevatedLogs")).FullName;
        var dir = Directory.CreateDirectory(Path.Combine(parent, "Toolbox")).FullName;
        TestLinks.OwnByAdministrators(parent); // explicit: the default owner of an elevated token depends on the PC
        TestLinks.OwnByAdministrators(dir);
        var info = new DirectoryInfo(dir);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(acl);
        var before = TestLinks.Sddl(dir);
        var beforeParent = TestLinks.Sddl(parent);
        var s = Sink(elevated: true);

        s.Initialize();
        s.Info("fine");

        Assert.Null(s.Problem);
        Assert.Contains("fine", File.ReadAllText(s.CurrentFile));
        Assert.Equal(before, TestLinks.Sddl(dir));
        Assert.Equal(beforeParent, TestLinks.Sddl(parent));
    }

    [Fact]
    public void The_old_user_writable_folder_is_never_written_pruned_or_changed_by_an_elevated_process()
    {
        if (TestLinks.NotElevated(_out)) return;
        var legacy = Directory.CreateDirectory(Path.Combine(_root, "Logs", "Toolbox")).FullName;
        var oldFile = Path.Combine(legacy, "toolbox-20200101.log");
        File.WriteAllText(oldFile, "history");
        File.SetLastWriteTime(oldFile, DateTime.Now.AddDays(-400)); // old enough for the retention to delete it, were it in this sink's folder
        var before = TestLinks.Sddl(legacy);
        var s = Sink(elevated: true);

        s.Initialize();
        s.Info("new line");
        s.Prune();

        Assert.Equal("history", File.ReadAllText(oldFile));
        Assert.Equal(new[] { oldFile }, Directory.GetFiles(legacy));
        Assert.Equal(before, TestLinks.Sddl(legacy));
        Assert.DoesNotContain("new line", ReadAll(legacy));
    }

    // ---------- behaviour kept from the old logs ----------

    [Fact]
    public void A_full_file_rolls_over_to_the_next_part_and_every_line_is_kept()
    {
        var s = Sink(elevated: false, maxBytes: 300);
        for (var i = 0; i < 12; i++) s.Info($"line number {i} with some padding to fill the file {new string('x', 40)}");

        var files = Directory.GetFiles(UserDir, "toolbox-*.log");
        Assert.True(files.Length >= 3, string.Join(", ", files.Select(Path.GetFileName)));
        Assert.Contains(files, f => f.EndsWith(".1.log"));
        var all = ReadAll(UserDir);
        for (var i = 0; i < 12; i++) Assert.Contains($"line number {i} ", all);
        Assert.All(files.Where(f => !f.EndsWith(DateTime.Now.ToString("yyyyMMdd") + ".log")), f => Assert.True(new FileInfo(f).Length < 600));
    }

    [Fact]
    public void Retention_keeps_the_newest_files_of_the_folder_within_the_age_and_count_limits_with_the_prefix_of_the_sink()
    {
        var s = Sink(elevated: false, days: 10, files: 3, prefix: "governor");
        Directory.CreateDirectory(UserDir);
        var now = DateTime.Now;
        for (var i = 0; i < 6; i++) { var f = Path.Combine(UserDir, $"governor-2026010{i}.log"); File.WriteAllText(f, "x"); File.SetLastWriteTime(f, now.AddDays(-i)); }
        var old = Path.Combine(UserDir, "governor-20200101.log");
        File.WriteAllText(old, "x");
        File.SetLastWriteTime(old, now.AddDays(-11));
        var other = Path.Combine(UserDir, "toolbox-20200101.log"); // another app's file in the same folder: not this sink's to prune
        File.WriteAllText(other, "x");
        File.SetLastWriteTime(other, now.AddDays(-400));

        var removed = s.Prune();

        Assert.Equal(4, removed.Count);
        Assert.Contains(old, removed);
        Assert.Equal(3, Directory.GetFiles(UserDir, "governor-*.log").Length);
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Initialize_creates_the_folder_and_applies_the_retention_to_it()
    {
        var s = Sink(elevated: false, days: 5);
        Directory.CreateDirectory(UserDir);
        var old = Path.Combine(UserDir, "toolbox-20200101.log");
        File.WriteAllText(old, "x");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-30));

        s.Initialize();

        Assert.Null(s.Problem);
        Assert.False(File.Exists(old));
        Assert.True(Directory.Exists(UserDir));
    }

    [Fact]
    public void The_problem_is_reported_once_and_cleared_when_writing_works_again()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(UserDir)!);
        TestLinks.Junction(UserDir, target);
        var s = Sink(elevated: false);
        var changes = 0;
        s.ProblemChanged += () => changes++;

        s.Info("a");
        s.Info("b"); // same problem: no new event
        Assert.NotNull(s.Problem);
        Assert.Equal(1, changes);

        Directory.Delete(UserDir); // the junction only
        s.Info("c");

        Assert.Null(s.Problem);
        Assert.Equal(2, changes);
        Assert.Contains("c", File.ReadAllText(s.CurrentFile));
    }

    // ---------- text from outside ----------

    [Fact]
    public void Text_from_outside_can_not_start_a_line_of_its_own_or_hide_in_control_characters()
    {
        // what a paired phone could send as a setting name, a file or device name could carry: forged entries, terminal escapes, NUL, Unicode
        // breaks, characters that hide or reorder text (zero-width, bidi, BOM, soft hyphen, a tag character, which is a surrogate pair)
        var s = Sink(elevated: false);
        var forged = "2026-01-01 00:00:00.000 [INFO] [pid 4, admin] forged";
        var normal = "caf\u00E9 \u00FC \u65E5\u672C \uD83D\uDE00" + @" C:\Program Files\x \u0041"; // real accents, CJK and an emoji, then backslashes and text that only looks like an escape: all written as they are
        s.Warn($"a\r\n{forged}|b\n{forged}|c\r{forged}|d\u0085e\u2028f\u2029g|\u001b[31mred\0nul\u007f\u009b|\u202Eevil\u2066|tab\tkept|" +
            $"z\u200Bw\u200Ex\uFEFFy\u00ADv\u061Cu\U000E0041t|{normal}");
        s.Error("failed", new InvalidOperationException("line one\nline two"));

        var text = File.ReadAllText(s.CurrentFile);
        var lines = text.Split(Environment.NewLine);
        Assert.Equal("", lines[^1]); // the file ends with a line break
        var entry = new System.Text.RegularExpressions.Regex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} \[(WARN|ERROR)\] \[pid " + Environment.ProcessId + @"\] ");
        Assert.Equal(2, lines.Count(l => entry.IsMatch(l))); // the two real entries, and no other line starts like one
        Assert.All(lines[..^1], l => Assert.True(entry.IsMatch(l) || l.StartsWith(LogSink.Continuation, StringComparison.Ordinal), l));
        var stamp = new System.Text.RegularExpressions.Regex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}"); // any entry, whatever its pid
        Assert.Equal(2, lines.Count(l => stamp.IsMatch(l.TrimStart()))); // a parser that trims spaces still finds no forged entry
        Assert.Equal(3, lines.Count(l => l.StartsWith(LogSink.Continuation + forged, StringComparison.Ordinal))); // CR LF, LF and CR alone each continue it
        var rest = text.Replace(Environment.NewLine, "").Replace("\t", "");
        Assert.DoesNotContain(rest, c => char.IsControl(c) || (int)c is 0x2028 or 0x2029
            || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format); // the tag pair: by its escape below
        foreach (var shown in new[] { @"d\u0085e\u2028f\u2029g", @"\u001B[31mred\u0000nul\u007F\u009B", @"\u202Eevil\u2066", "tab\tkept",
            @"z\u200Bw\u200Ex\uFEFFy\u00ADv\u061Cu\uDB40\uDC41t", normal }) Assert.Contains(shown, text);
        Assert.Contains(LogSink.Continuation + "line two", text); // an exception's own lines stay readable, under its entry
        Assert.Equal("", LogSink.Clean(null));
    }

    // ---------- the elevated job ----------

    [Theory]
    [InlineData(ElevatedJob.ExitRefused)]
    [InlineData(ElevatedJob.ExitFailed)]
    [InlineData(1)]
    public void A_failed_elevated_task_points_at_the_elevated_log_folder_not_the_callers(int code)
    {
        // The caller of an elevated task is the NORMAL process: show it as one (an elevated test shell would otherwise make "its own folder" the elevated one).
        var was = Log.Sink.IsElevated;
        Log.Sink.IsElevated = () => false;
        try
        {
            Assert.Equal(Log.UserDirectory, Log.Directory);
            var text = ElevatedJob.ExitProblem(code);

            Assert.NotNull(text);
            Assert.Contains(Log.ElevatedDirectory, text);
            Assert.DoesNotContain(Log.UserDirectory, text); // the elevated process wrote ElevatedLogs, not the user's folder
        }
        finally { Log.Sink.IsElevated = was; }
    }

    [Theory]
    [InlineData(ElevatedJob.ExitOk)]
    [InlineData(ElevatedJob.ExitScriptCode)]
    [InlineData(ElevatedJob.ExitPartial)]
    public void The_exit_codes_that_mean_it_ran_have_no_problem_text(int code) => Assert.Null(ElevatedJob.ExitProblem(code));

    [Fact]
    public void An_older_client_asking_to_prepare_the_logs_is_refused_by_the_elevated_job_and_nothing_runs()
    {
        // PrepareLogs no longer exists: the property is ignored when the request is read, and a request with no kind of change is refused.
        var job = JsonSerializer.Deserialize<ElevatedJob>("{\"PrepareLogs\":true}")!;
        Assert.Throws<InvalidOperationException>(() => job.Validate());
    }
}
