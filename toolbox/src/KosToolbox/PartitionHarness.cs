#if KOS_TESTUPDATE
using System.IO;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Partitions;
using KosToolbox.Core.Tweaks;

namespace KosToolbox;

/// <summary>
/// Test build only (Phase 5 L3, in a VMware test VM; refused elsewhere): "--partition-harness &lt;folder&gt;" writes the disks as read to
/// disks.json; with "partition|install &lt;json file&gt;" it fills in the request's fingerprint and the typed confirmation from a fresh read
/// (what the page does after Show plan and the user's typing, unless the file sets them), sends it through the real elevated entry
/// (<see cref="ElevatedJob.ExecuteFromArgumentAsync"/>: validation, fresh read, refusals, script) and writes the exit code, the result
/// and the disks read again. No window, no console.
/// </summary>
static class PartitionHarness
{
    public static int Run(string[] args)
    {
        var folder = args[1];
        Directory.CreateDirectory(folder);
        if (HarnessGuard.ProblemHere() is { } problem) { File.WriteAllText(Path.Combine(folder, "refused.txt"), problem); return 3; }
        var options = new JsonSerializerOptions { WriteIndented = true };
        try
        {
            var disks = DiskLayout.ReadAsync().GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(folder, "disks-before.json"), JsonSerializer.Serialize(disks, options));
            if (args.Length < 4) return 0;
            var json = File.ReadAllText(args[3]);
            var job = new ElevatedJob();
            int disk;
            if (args[2] == "partition")
            {
                var p = JsonSerializer.Deserialize<PartitionJob>(json)!;
                disk = p.Op.Disk;
                var d = disks.FirstOrDefault(x => x.Number == disk);
                if (p.Fingerprint.Length == 0) p.Fingerprint = d?.Fingerprint ?? "";
                if (p.Typed.Length == 0) p.Typed = d?.ConfirmationText ?? "";
                if (p.RunId.Length == 0) p.RunId = Guid.NewGuid().ToString();
                job.Partition = p;
            }
            else
            {
                var i = JsonSerializer.Deserialize<InstallJob>(json)!;
                disk = i.Disk;
                var d = disks.FirstOrDefault(x => x.Number == disk);
                if (i.Fingerprint.Length == 0) i.Fingerprint = d?.Fingerprint ?? "";
                if (i.Typed.Length == 0) i.Typed = d?.ConfirmationText ?? "";
                if (i.RunId.Length == 0) i.RunId = Guid.NewGuid().ToString();
                job.Install = i;
            }
            var payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(job));
            var code = ElevatedJob.ExecuteFromArgumentAsync(payload).GetAwaiter().GetResult();
            var result = job.Partition is { } pj ? PartitionOps.LoadResult(pj.RunId) : WindowsInstall.LoadResult(job.Install!.RunId);
            File.WriteAllText(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(new { Exit = code, Result = result }, options));
            File.WriteAllText(Path.Combine(folder, "disks-after.json"), JsonSerializer.Serialize(DiskLayout.ReadAsync().GetAwaiter().GetResult(), options));
            return code;
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(folder, "error.txt"), ex.ToString(), Encoding.UTF8); return 2; }
    }
}
#endif
