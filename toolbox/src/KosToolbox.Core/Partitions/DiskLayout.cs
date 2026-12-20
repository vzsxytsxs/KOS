using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Execution;

namespace KosToolbox.Core.Partitions;

/// <summary>A volume's BitLocker state: <see cref="Unknown"/> when it couldn't be read (the WMI class needs administrator).</summary>
public enum BitLockerState { Unknown, Off, Encrypted }

public sealed class PartitionInfo
{
    public int DiskNumber { get; set; }
    public int PartitionNumber { get; set; }
    public long Offset { get; set; }
    public long Size { get; set; }
    /// <summary>Storage API type name: Basic, System, Reserved, Recovery, IFS, FAT32, Unknown...</summary>
    public string Type { get; set; } = "";
    public string? GptType { get; set; }
    public int? MbrType { get; set; }
    public bool IsSystem { get; set; }
    public bool IsBoot { get; set; }
    public bool IsActive { get; set; }
    public char? DriveLetter { get; set; }
    public List<string> AccessPaths { get; set; } = new();
    public string? FileSystem { get; set; }
    public string? Label { get; set; }
    public long? SizeRemaining { get; set; }
    public BitLockerState BitLocker { get; set; }
    /// <summary>Not on the disk yet: a pending change of the page will create it (<see cref="PendingChanges"/>). Never read from a disk.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Planned { get; set; }

    public const string EspGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}", MsrGuid = "{e3c9e316-0b5c-4db8-817d-f92df00215ae}",
        BasicDataGuid = "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}", LdmMetadataGuid = "{5808c8aa-7e8f-42e0-85d2-e1e90434cfb3}", LdmDataGuid = "{af9b60a0-1431-4f62-bc68-3311714a69ad}";

    public bool IsEsp => string.Equals(GptType, EspGuid, StringComparison.OrdinalIgnoreCase) || Type == "System";
    /// <summary>A dynamic-disk (LDM) partition: MBR type 0x42 or the two LDM GPT types.</summary>
    public bool IsDynamic => MbrType == 0x42 || string.Equals(GptType, LdmMetadataGuid, StringComparison.OrdinalIgnoreCase) || string.Equals(GptType, LdmDataGuid, StringComparison.OrdinalIgnoreCase);
    /// <summary>The running Windows depends on it: its boot (Windows) or system (boot files) partition, or the one with the system drive.</summary>
    public bool RunsWindows(char? systemDrive) => IsSystem || IsBoot || (DriveLetter is { } l && systemDrive is { } s && char.ToUpperInvariant(l) == char.ToUpperInvariant(s));
}

public sealed class DiskInfo
{
    public int Number { get; set; }
    public string FriendlyName { get; set; } = "";
    public string? SerialNumber { get; set; }
    public string? UniqueId { get; set; }
    public long Size { get; set; }
    public long LargestFreeExtent { get; set; }
    /// <summary>RAW, MBR or GPT.</summary>
    public string PartitionStyle { get; set; } = "";
    /// <summary>Storage API bus name: NVMe, SATA, USB, RAID, Spaces, File Backed Virtual, SAS...</summary>
    public string BusType { get; set; } = "";
    public bool IsSystem { get; set; }
    public bool IsBoot { get; set; }
    public bool IsOffline { get; set; }
    public bool IsReadOnly { get; set; }
    /// <summary>For a virtual disk, the file it is attached from.</summary>
    public string? Location { get; set; }
    /// <summary>The disk is a member of a Storage Spaces pool.</summary>
    public bool InPool { get; set; }
    /// <summary>Storage Spaces couldn't be read: whether the disk is in a pool is unknown (the elevated side refuses it).</summary>
    public bool PoolUnread { get; set; }
    /// <summary>
    /// The volume snapshot filter (volsnap) isn't among the Volume class's upper filters, as the KOS image leaves them: Windows then
    /// fails every shrink and extend ("Failed"), so resizing is refused with the reason. The same for every disk of this PC.
    /// </summary>
    public bool NoVolumeSnapshotFilter { get; set; }
    public List<PartitionInfo> Partitions { get; set; } = new();

    public bool IsUsb => BusType.Equals("USB", StringComparison.OrdinalIgnoreCase);
    public bool IsVirtualFile => BusType.Replace(" ", "").Equals("FileBackedVirtual", StringComparison.OrdinalIgnoreCase);
    /// <summary>The disk the running Windows boots or runs from.</summary>
    public bool IsWindowsDisk(char? systemDrive) => IsSystem || IsBoot || Partitions.Any(p => p.RunsWindows(systemDrive));

    /// <summary>"238.5 GB": what the confirmation shows and the user types (invariant culture, 1 decimal, 1 GB = 1024³).</summary>
    public static string SizeText(long bytes) => bytes >= 1L << 40
        ? (bytes / (double)(1L << 40)).ToString("0.0", CultureInfo.InvariantCulture) + " TB"
        : bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
        : (bytes / (double)(1L << 20)).ToString("0", CultureInfo.InvariantCulture) + " MB";

    /// <summary>What the user types to confirm a change of this disk: its number and size, as shown.</summary>
    public string ConfirmationText => $"DISK {Number} {SizeText(Size)}";

    /// <summary>
    /// Identifies this disk and its exact layout: the elevated side recomputes it from a fresh read and refuses when it differs
    /// (another disk under the same number, or a partition added since, is refused). For a pending list's first step on a disk it is
    /// the fingerprint of the read the user saw; a later step sends the one read just before it, and what ties that step to what the
    /// user saw is <see cref="PendingChanges"/>' layout check (LaidOutAs).
    /// </summary>
    public string Fingerprint
    {
        get
        {
            var sb = new StringBuilder($"{Number}|{UniqueId}|{SerialNumber}|{Size}|{PartitionStyle}|{BusType}");
            foreach (var p in Partitions.OrderBy(p => p.Offset))
                sb.Append($"|{p.PartitionNumber}:{p.Offset}:{p.Size}:{p.GptType}:{p.MbrType}:{p.DriveLetter}:{p.FileSystem}");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..32];
        }
    }
}

/// <summary>The disks, partitions and volumes of this PC, read through the Windows storage cmdlets (read only).</summary>
public static class DiskLayout
{
    static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>
    /// Runs a PowerShell script passed as -EncodedCommand (no quoting of its text on the command line). A terminating error prints
    /// only its message (not PowerShell's CLIXML error record) and exits 1.
    /// </summary>
    internal static Task<ProcessResult> RunScriptAsync(string script, TimeSpan timeout, Action<string>? onLine = null, IReadOnlyDictionary<string, string>? environment = null) =>
        ProcessRunner.RunAsync(PowerShell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "$ProgressPreference = 'SilentlyContinue'\ntry {\n" + script + "\n} catch { [Console]::Out.WriteLine('ERROR: ' + $_.Exception.Message); exit 1 }")),
            timeout: timeout, onLine: onLine, environment: environment);

    /// <summary>One volume of Win32_EncryptableVolume → 0 Unknown, 1 Off, 2 Encrypted (the <see cref="BitLockerState"/> numbers). Fails closed:
    /// any encryption or protection status but 0 (on, or 2 when the volume is locked) counts as encrypted, and otherwise a missing status
    /// is Unknown (refused elevated). <c>BlWorst</c> keeps the most restrictive of two states (Encrypted, then Unknown, then Off).</summary>
    internal const string BitLockerStateFunction = """
        function BlState($conversion, $protection) {
          if (($null -ne $conversion -and [int]$conversion -ne 0) -or ($null -ne $protection -and [int]$protection -ne 0)) { return 2 }
          if ($null -eq $conversion -or $null -eq $protection) { return 0 }
          return 1
        }
        function BlWorst($a, $b) { if ($a -eq 2 -or $b -eq 2) { 2 } elseif ($a -eq 0 -or $b -eq 0) { 0 } else { 1 } }
        """;

    // BitLocker's WMI class needs administrator: unelevated it fails and every volume stays Unknown.
    internal const string ReadScript = BitLockerStateFunction + """

        $ErrorActionPreference = 'Stop'
        $bl = @{}
        # No such namespace: this Windows has no BitLocker, so nothing can be encrypted (Off). Any other failure (access denied unelevated) stays Unknown.
        try { Get-CimInstance -Namespace root\cimv2\Security\MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume -ErrorAction Stop | ForEach-Object { $bl[$_.DeviceID.ToLowerInvariant()] = BlState $_.ConversionStatus $_.ProtectionStatus } ; $blOk = $true }
        catch { $blOk = [bool]($_.Exception.Message -match 'Invalid namespace' -or $_.FullyQualifiedErrorId -match '0x8004100e|HRESULT 0x8004100e') }
        $pool = @(); $poolOk = $true
        # A pool that couldn't be read is reported (PoolUnread): the elevated side then refuses, as for an unread BitLocker state.
        # Filtered in the pipeline: "-IsPrimordial $false" throws ObjectNotFound on every PC without a pool (seen in the VM), which isn't a failure.
        try { $pool = @(Get-StoragePool -ErrorAction Stop | Where-Object { -not $_.IsPrimordial } | Get-PhysicalDisk -ErrorAction Stop | ForEach-Object { [string]$_.DeviceId }) } catch { $poolOk = $false }
        $vf = @((Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{71a27cdd-812a-11d0-bec7-08002be2092f}' -Name UpperFilters -ErrorAction SilentlyContinue).UpperFilters)
        $noSnap = -not ($vf -contains 'volsnap')
        $vols = @{}
        Get-Volume | ForEach-Object { if ($_.Path) { $vols[$_.Path.ToLowerInvariant()] = $_ } }
        $disks = @(Get-Disk | ForEach-Object {
          $d = $_
          $parts = @(Get-Partition -DiskNumber $d.Number -ErrorAction SilentlyContinue | ForEach-Object {
            $p = $_; $v = $null; $state = if ($blOk) { 1 } else { 0 }
            foreach ($a in @($p.AccessPaths)) { $k = ([string]$a).ToLowerInvariant(); if ($vols.ContainsKey($k)) { $v = $vols[$k] }; if ($blOk -and $bl.ContainsKey($k)) { $state = BlWorst $state $bl[$k] } }
            [ordered]@{ DiskNumber = [int]$p.DiskNumber; PartitionNumber = [int]$p.PartitionNumber; Offset = [int64]$p.Offset; Size = [int64]$p.Size; Type = [string]$p.Type
              GptType = [string]$p.GptType; MbrType = $p.MbrType; IsSystem = [bool]$p.IsSystem; IsBoot = [bool]$p.IsBoot; IsActive = [bool]$p.IsActive
              DriveLetter = if ($p.DriveLetter -and [int][char]$p.DriveLetter -ne 0) { [string]$p.DriveLetter } else { $null }; AccessPaths = @($p.AccessPaths | ForEach-Object { [string]$_ })
              FileSystem = if ($v) { [string]$v.FileSystem } else { $null }; Label = if ($v) { [string]$v.FileSystemLabel } else { $null }; SizeRemaining = if ($v) { [int64]$v.SizeRemaining } else { $null }; BitLocker = $state }
          })
          [ordered]@{ Number = [int]$d.Number; FriendlyName = [string]$d.FriendlyName; SerialNumber = [string]$d.SerialNumber; UniqueId = [string]$d.UniqueId; Size = [int64]$d.Size
            LargestFreeExtent = [int64]$d.LargestFreeExtent; PartitionStyle = [string]$d.PartitionStyle; BusType = [string]$d.BusType; IsSystem = [bool]$d.IsSystem; IsBoot = [bool]$d.IsBoot
            IsOffline = [bool]$d.IsOffline; IsReadOnly = [bool]$d.IsReadOnly; Location = [string]$d.Location; InPool = $pool -contains [string]$d.Number; PoolUnread = -not $poolOk; NoVolumeSnapshotFilter = $noSnap; Partitions = $parts }
        })
        ConvertTo-Json -InputObject $disks -Depth 6 -Compress
        """;

    /// <summary>Reads every disk; throws with PowerShell's message when the read fails.</summary>
    public static async Task<List<DiskInfo>> ReadAsync()
    {
        var r = await RunScriptAsync(ReadScript, TimeSpan.FromSeconds(90)).ConfigureAwait(false);
        if (r.TimedOut || r.ExitCode != 0) throw new InvalidOperationException($"Couldn't read the disks: {r.Output.Trim()}");
        return Parse(r.Output);
    }

    /// <summary>The JSON the read script prints (from the first line that starts with '['; a warning may come before it).</summary>
    internal static List<DiskInfo> Parse(string output)
    {
        var lines = output.Split('\n').Select(l => l.Trim()).ToList();
        var start = lines.FindIndex(l => l.StartsWith('['));
        if (start < 0) throw new InvalidOperationException("The disk read printed no list.");
        // One JSON value only: PowerShell may print more after it (its progress records as CLIXML).
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(string.Join("\n", lines.Skip(start))));
        using var doc = JsonDocument.ParseValue(ref reader);
        var disks = new List<DiskInfo>();
        foreach (var d in doc.RootElement.EnumerateArray())
        {
            var disk = new DiskInfo
            {
                Number = d.GetProperty("Number").GetInt32(),
                FriendlyName = Str(d, "FriendlyName") ?? "",
                SerialNumber = Str(d, "SerialNumber")?.Trim(),
                UniqueId = Str(d, "UniqueId"),
                Size = d.GetProperty("Size").GetInt64(),
                LargestFreeExtent = Long(d, "LargestFreeExtent") ?? 0,
                PartitionStyle = Str(d, "PartitionStyle") ?? "",
                BusType = Str(d, "BusType") ?? "",
                IsSystem = Bool(d, "IsSystem"), IsBoot = Bool(d, "IsBoot"), IsOffline = Bool(d, "IsOffline"), IsReadOnly = Bool(d, "IsReadOnly"),
                Location = Str(d, "Location"),
                InPool = Bool(d, "InPool"),
                PoolUnread = Bool(d, "PoolUnread"),
                NoVolumeSnapshotFilter = Bool(d, "NoVolumeSnapshotFilter"),
            };
            if (d.TryGetProperty("Partitions", out var parts) && parts.ValueKind == JsonValueKind.Array)
                foreach (var p in parts.EnumerateArray())
                    disk.Partitions.Add(new PartitionInfo
                    {
                        DiskNumber = disk.Number,
                        PartitionNumber = p.GetProperty("PartitionNumber").GetInt32(),
                        Offset = p.GetProperty("Offset").GetInt64(),
                        Size = p.GetProperty("Size").GetInt64(),
                        Type = Str(p, "Type") ?? "",
                        GptType = Str(p, "GptType") is { Length: > 0 } g ? g : null,
                        MbrType = Long(p, "MbrType") is { } m ? (int)m : null,
                        IsSystem = Bool(p, "IsSystem"), IsBoot = Bool(p, "IsBoot"), IsActive = Bool(p, "IsActive"),
                        DriveLetter = Str(p, "DriveLetter") is { Length: 1 } l && char.IsAsciiLetter(l[0]) ? char.ToUpperInvariant(l[0]) : null,
                        AccessPaths = p.TryGetProperty("AccessPaths", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new(),
                        FileSystem = Str(p, "FileSystem") is { Length: > 0 } fs ? fs : null,
                        Label = Str(p, "Label"),
                        SizeRemaining = Long(p, "SizeRemaining"),
                        BitLocker = (Long(p, "BitLocker") ?? 0) switch { 1 => BitLockerState.Off, 2 => BitLockerState.Encrypted, _ => BitLockerState.Unknown },
                    });
            disk.Partitions.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            disks.Add(disk);
        }
        return disks.OrderBy(d => d.Number).ToList();
    }

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static long? Long(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
    static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>The Storage Spaces driver (spaceport) isn't running: Windows' storage API (Get-Disk, MSFT_Disk) then lists no disk at all.
    /// KOS disables it (42-services-disable.cmd); found in the Phase 5 VM round. The running driver counts, not its start type: a change of
    /// the start type only takes effect at the next restart.</summary>
    public static bool StorageApiOff() => StorageApiOff(Interop.ServiceControl.State("spaceport"));

    /// <summary>A driver state that can't be read (no such driver) counts as off.</summary>
    internal static bool StorageApiOff(uint? driverState) => driverState != Interop.ServiceControl.StateRunning;

    /// <summary>The system drive's letter (C), from where System32 is: an environment variable could be set to anything by whoever started the process.</summary>
    public static char? SystemDrive => Path.GetPathRoot(Environment.SystemDirectory) is { Length: >= 1 } s && char.IsAsciiLetter(s[0]) ? char.ToUpperInvariant(s[0]) : null;
}
