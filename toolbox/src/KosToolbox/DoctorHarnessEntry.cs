#if KOS_TESTUPDATE
using System.IO;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Tweaks;

namespace KosToolbox;

/// <summary>
/// Test build only, in a VM: "--doctor-harness &lt;folder&gt; [mine=id:option]". With mine, that entry is first changed through the engine
/// (so the check lists it as the user's own toolbox choice). Then KOS Doctor runs as the page does: a check, its plan
/// (<see cref="KosDoctor.Plan"/>), catalog items through the engine at their KOS option and the rest through <see cref="KosStateFix"/>,
/// and a check again. There are no dialogs here: the plan's "asks first" items are applied as confirmed and logged as such (the
/// question itself is covered by the L1 tests). Everything goes to &lt;folder&gt;\doctor.txt. It refuses to run outside a VMware test VM.
/// </summary>
static class DoctorHarnessEntry
{
    public static int Run(string[] args)
    {
        var folder = args[1];
        Directory.CreateDirectory(folder);
        var log = Path.Combine(folder, "doctor.txt");
        void W(string line) => File.AppendAllText(log, line + Environment.NewLine);
        if (HarnessGuard.ProblemHere() is { } problem) { File.WriteAllText(Path.Combine(folder, "refused.txt"), problem); return 3; }
        var mine = args.Skip(2).FirstOrDefault(a => a.StartsWith("mine=", StringComparison.Ordinal))?[5..].Split(':');
        var engine = TweakEngine.Instance;
        try
        {
            if (mine is [var mineId, var mineOption])
            {
                var t = KosCatalog.Find(mineId) ?? throw new InvalidOperationException($"{mineId} isn't in the catalog");
                var r = engine.ApplyAsync(t, mineOption, default, null, confirmed: true).GetAwaiter().GetResult();
                W($"toolbox change {mineId} -> {mineOption}: {(r.Success ? "ok" : "FAILED " + r.Message)}");
            }
            var report = KosCheck.Run();
            W($"check: {report.Compared} compared, {report.Items.Count} differ, {report.Unreadable} unreadable");
            foreach (var i in report.Items) W($"  {i.Section} {i.Id} | {i.Title} | now {i.Current} | kos {i.Expected}{(i.NotFixable is null ? "" : " | not fixable: " + i.NotFixable)}");
            var plan = KosDoctor.Plan(report, KosCatalog.Find, t => t.DefaultFor(KosProfiles.Current));
            W($"plan: {plan.Repair.Count} to repair, {plan.NotFixable.Count} not fixable, {plan.Other} other, {plan.LeftAsChosen} left as chosen");
            foreach (var row in plan.Repair) W($"  repair {row.Item.Id}{(row.AsksFirst ? " (asks first: applied as confirmed here)" : "")}");

            foreach (var row in plan.Repair.Where(x => x.Item.TweakId is not null))
            {
                var t = KosCatalog.Find(row.Item.TweakId!)!;
                var option = row.Item.Option ?? t.DefaultFor(KosProfiles.Current)!;
                var r = engine.ApplyAsync(t, option, default, null, confirmed: true).GetAwaiter().GetResult();
                W($"apply {t.Id} -> {option}: {(r.Success ? "ok" : "FAILED " + r.Message)}");
            }
            var raw = plan.Repair.Where(x => x.Item.TweakId is null).Select(x => x.Item.Id).ToList();
            engine.RunExclusiveAsync(async () => { await KosStateFix.ApplyAsync(raw, engine.RunElevated); return true; }).GetAwaiter().GetResult();
            W($"raw items sent to KosStateFix: {raw.Count}");

            var after = KosCheck.Run();
            var still = after.Items.ToDictionary(i => i.Id);
            var failed = 0;
            foreach (var row in plan.Repair)
            {
                var ok = !still.ContainsKey(row.Item.Id);
                if (!ok) failed++;
                W($"after {row.Item.Id}: {(ok ? "PASS (matches the KOS)" : $"FAIL (still {still[row.Item.Id].Current})")}");
            }
            foreach (var i in report.Items.Where(i => i.Section == KosSection.Toolbox))
            {
                var same = still.TryGetValue(i.Id, out var a) && a.Section == KosSection.Toolbox && a.Current == i.Current;
                if (!same) failed++;
                W($"toolbox choice {i.Id}: {(same ? "PASS (left as chosen)" : "FAIL (changed)")}");
            }
            W(failed == 0 ? "RESULT PASS" : $"RESULT FAIL ({failed})");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception ex) { W("ERROR " + ex); return 2; }
    }
}
#endif
