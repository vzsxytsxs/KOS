#if KOS_TESTUPDATE
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;

namespace KosToolbox;

/// <summary>The command line of the tweak harness (test build only, see <see cref="TweakHarness"/>). No window and no console: everything goes to files.</summary>
static class TweakHarnessEntry
{

    public static int Run(string[] args)
    {
        var folder = args[1];
        System.IO.Directory.CreateDirectory(folder);
        if (HarnessGuard.ProblemHere() is { } problem)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "refused.txt"), problem);
            return 3;
        }
        string[] only = [], skip = [];
        int from = 0, count = int.MaxValue;
        var allowFirewall = false;
        var perTweak = TimeSpan.FromSeconds(900);   // the first servicing (DISM) change after a snapshot revert takes ~15 min: timeout=<seconds> raises it
        foreach (var a in args.Skip(2))
        {
            var i = a.IndexOf('=');
            if (i < 0) continue;
            var (k, v) = (a[..i], a[(i + 1)..]);
            if (k == "only") only = v.Split(',', StringSplitOptions.RemoveEmptyEntries);
            else if (k == "skip") skip = v.Split(',', StringSplitOptions.RemoveEmptyEntries);
            else if (k == "from") from = int.Parse(v);
            else if (k == "count") count = int.Parse(v);
            else if (k == "allow-firewall") allowFirewall = v == "1";
            else if (k == "timeout") perTweak = TimeSpan.FromSeconds(int.Parse(v));
        }

        var tweaks = KosCatalog.Tweaks.Where(t => only.Length == 0 || only.Contains(t.Id)).ToList();
        var results = System.IO.Path.Combine(folder, "results.jsonl");
        var progress = System.IO.Path.Combine(folder, "progress.txt");
        var rows = new List<HarnessRow>();
        var ops = TweakHarness.RealOps();
        for (var i = from; i < tweaks.Count && i < from + count; i++)
        {
            var t = tweaks[i];
            System.IO.File.WriteAllText(progress, $"{i}\t{t.Id}\t{DateTime.UtcNow:O}");
            HarnessRow row;
            if (skip.Contains(t.Id)) row = new(t.Id, t.Name, HarnessStatus.Skipped, "skipped by the command line", [], null);
            else if (TweakHarness.SkipReason(t, allowFirewall) is { } why) row = new(t.Id, t.Name, HarnessStatus.Skipped, why, [], null);
            else
            {
                var task = Task.Run(() => TweakHarness.RunOneAsync(t, ops));
                if (!task.Wait(perTweak))
                {
                    System.IO.File.AppendAllText(results, TweakHarness.ToJsonLine(new(t.Id, t.Name, HarnessStatus.Error, $"timed out after {perTweak.TotalSeconds:0} s at index {i}", [], null)) + "\n");
                    System.IO.File.AppendAllText(progress, $"\nTIMEOUT at {i}");
                    return 4; // the engine's queue may be stuck: the runner starts again with from={i + 1}
                }
                row = task.Result;
            }
            rows.Add(row);
            System.IO.File.AppendAllText(results, TweakHarness.ToJsonLine(row) + "\n");
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "summary.txt"), $"total in catalog: {tweaks.Count}; run: from {from}\n" + TweakHarness.Summary(rows));
        return rows.Any(r => r.Status is HarnessStatus.Fail or HarnessStatus.Error) ? 1 : 0;
    }
}
#endif
