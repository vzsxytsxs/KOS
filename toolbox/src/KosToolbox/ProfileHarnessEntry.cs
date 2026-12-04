#if KOS_TESTUPDATE
using System.IO;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Tweaks;

namespace KosToolbox;

/// <summary>
/// Test build only, in a VM: "--profile-harness &lt;folder&gt; ids=a,b,c". For each id it picks an option the tweak doesn't read as now,
/// writes those choices to a .kosprofile, reads the file back (<see cref="ProfileFile.Read"/>), plans it (<see cref="ProfilePlans.Tweaks"/>),
/// applies each planned change through the engine, reads it back, restores the state before and reads again. Everything goes to
/// &lt;folder&gt;\profile.txt. It refuses to run outside a VMware test VM (<see cref="HarnessGuard"/>).
/// </summary>
static class ProfileHarnessEntry
{
    public static int Run(string[] args)
    {
        var folder = args[1];
        Directory.CreateDirectory(folder);
        var log = Path.Combine(folder, "profile.txt");
        void W(string line) => File.AppendAllText(log, line + Environment.NewLine);
        if (HarnessGuard.ProblemHere() is { } problem) { File.WriteAllText(Path.Combine(folder, "refused.txt"), problem); return 3; }
        var ids = args.Skip(2).FirstOrDefault(a => a.StartsWith("ids=", StringComparison.Ordinal))?[4..].Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var engine = TweakEngine.Instance;
        try
        {
            var file = new ProfileFile { Created = DateTime.UtcNow, App = "profile harness" };
            foreach (var id in ids)
            {
                var t = KosCatalog.Find(id) ?? throw new InvalidOperationException($"{id} isn't in the catalog");
                var now = engine.Query(t);
                var pick = t.Options.First(o => !(now.Status == TweakStatus.Matched && now.Option == o.Key)).Key;
                file.Tweaks[id] = pick;
                W($"before {id}: {now.Status} {now.Option} -> profile asks {pick}");
            }
            var path = Path.Combine(folder, "test.kosprofile");
            File.WriteAllBytes(path, file.Write());
            var read = ProfileFile.Read(File.ReadAllBytes(path));
            var plan = ProfilePlans.Tweaks(read.Tweaks, KosCatalog.Find, engine.Query);
            W($"plan: {plan.Changes.Count} changes, {plan.AlreadySet} already set, {plan.Skipped.Count} skipped");
            foreach (var s in plan.Skipped) W($"  skipped {s.What}: {s.Why}");
            var failed = 0;
            foreach (var c in plan.Changes)
            {
                var before = engine.Query(c.Tweak);
                var r = engine.ApplyAsync(c.Tweak, c.Option, default, null, confirmed: true).GetAwaiter().GetResult();
                var after = engine.Query(c.Tweak);
                var ok = after is { Status: TweakStatus.Matched } && after.Option == c.Option;
                W($"apply {c.Tweak.Id} {c.Current} -> {c.Option}: {(r.Success ? "ok" : "FAILED " + r.Message)}; reads back {after.Status} {after.Option} => {(ok ? "PASS" : "FAIL")}");
                var rr = engine.RestoreAsync(c.Tweak, RestoreTarget.Previous, default, null, confirmed: true).GetAwaiter().GetResult();
                var back = engine.Query(c.Tweak);
                var same = back.Status == before.Status && back.Option == before.Option;
                W($"restore {c.Tweak.Id}: {(rr.Success ? "ok" : "FAILED " + rr.Message)}; reads {back.Status} {back.Option} => {(same ? "PASS (as before)" : "FAIL")}");
                if (!ok || !same) failed++;
            }
            W(failed == 0 && plan.Changes.Count == ids.Length ? "RESULT PASS" : $"RESULT FAIL ({failed} failed)");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception ex) { W("ERROR " + ex); return 2; }
    }
}
#endif
