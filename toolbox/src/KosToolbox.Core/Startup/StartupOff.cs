using System.Xml;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using Microsoft.Win32;

namespace KosToolbox.Core.Startup;

/// <summary>A startup entry the user turned off in KOS (<see cref="StartupEntry.Id"/> and its name). <see cref="Dropped"/>: no longer watched, said in the user's
/// file when the administrators' one couldn't be changed.</summary>
public sealed class StartupOffItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Dropped { get; set; }
}

public sealed class StartupOffFile
{
    public List<StartupOffItem> Items { get; set; } = new();
}

/// <summary>
/// Remembers what the user turned off through KOS, to say when something turned it on again (an updated program, usually). KOS never turns it off again by
/// itself. An entry turned on or removed in KOS is forgotten; one that is merely gone stays remembered, as an update can take it away and bring it back.
/// A user's entries are kept with the user's data; those of all users with the administrators' data when the Toolbox runs as administrator, else with the user's.
/// No COM and no reflection: KOS Engine reads it too.
/// </summary>
public static class StartupOff
{
    static readonly object Gate = new();
    static string UserFile => Path.Combine(AppPaths.DataRoot, "startup-off.json");
    static string AdminDirectory => Path.Combine(AppPaths.TheKosRoot, "Toolbox");
    static string AdminFile => Path.Combine(AdminDirectory, "startup-off.json");
    /// <summary>Tests: whether the administrators' file can be written.</summary>
    internal static Func<bool> IsAdmin { get; set; } = () => Elevation.IsAdmin;

    static StartupOffFile Load(string path) => JsonFile.Load(path, KosJson.Default.StartupOffFile);
    static StartupOffFile LoadAdmin() =>
        File.Exists(AdminFile) && (AdminFolder.Problem(AppPaths.TheKosRoot, AdminDirectory) ?? AdminFolder.OwnerProblem(AdminFile)) is null ? Load(AdminFile) : new();

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>What is remembered; the user's file wins over the administrators'.</summary>
    public static IReadOnlyList<StartupOffItem> All()
    {
        lock (Gate)
        {
            var mine = Load(UserFile).Items;
            return mine.Concat(LoadAdmin().Items.Where(a => !mine.Exists(m => Same(m.Id, a.Id)))).Where(i => !i.Dropped && i.Id.Length > 0).ToList();
        }
    }

    public static void Remember(StartupEntry e) => Change(e.Id, new StartupOffItem { Id = e.Id, Name = e.Name }, e.MachineWide && IsAdmin());

    public static void Forget(string id) => Change(id, null, false);

    static void Change(string id, StartupOffItem? item, bool toAdmin)
    {
        lock (Gate)
        {
            var admin = LoadAdmin();
            var had = admin.Items.RemoveAll(i => Same(i.Id, id)) > 0;
            if (IsAdmin() && (had || toAdmin))
            {
                if (toAdmin) admin.Items.Add(item!);
                AdminFolder.Prepare(AppPaths.TheKosRoot, AdminDirectory);
                AdminFolder.ReplaceFile(AdminFile, System.Text.Json.JsonSerializer.Serialize(admin, KosJson.Default.StartupOffFile));
                had = false;
            }
            var user = Load(UserFile);
            var changed = user.Items.RemoveAll(i => Same(i.Id, id)) > 0;
            if (item is not null && !toAdmin) { user.Items.Add(item); changed = true; }
            else if (item is null && had) { user.Items.Add(new StartupOffItem { Id = id, Dropped = true }); changed = true; }
            if (changed) JsonFile.Save(UserFile, user, KosJson.Default.StartupOffFile);
        }
    }

    /// <summary>The remembered entries that are on now. Reads only those (registry values, a task's file): cheap enough for every sign-in.</summary>
    public static IReadOnlyList<StartupOffItem> CameBack() => All().Where(i => IsOn(i.Id) == true).ToList();

    /// <summary>Whether the entry is on; null when it is gone or can't be read. The id says where it is (each provider's own format).</summary>
    internal static bool? IsOn(string id)
    {
        try
        {
            var parts = id.Split('|', 3);
            switch (parts)
            {
                case ["run", var location, var name]:
                {
                    var hive = location.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ? Hive.LocalMachine : Hive.CurrentUser;
                    using var root = StartupApproved.OpenBase(hive);
                    using var key = location.Length > 5 ? root.OpenSubKey(location[5..]) : null;
                    if (key?.GetValue(name) is null) return null;
                    return StartupApproved.Read(hive, location.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase) ? "Run32" : "Run", name).Enabled;
                }
                case ["folder", var file]:
                {
                    if (!File.Exists(file)) return null;
                    var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
                    return StartupApproved.Read(Same(Path.GetDirectoryName(file) ?? "", common) ? Hive.LocalMachine : Hive.CurrentUser, "StartupFolder", Path.GetFileName(file)).Enabled;
                }
                case ["task", var path]:
                    return TaskIsOn(path);
                case ["service" or "driver", var service] when service.Length > 0 && !service.Contains('\\'):
                {
                    using var root = StartupApproved.OpenBase(Hive.LocalMachine);
                    using var key = root.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
                    return key?.GetValue("Start") is int start ? start != 4 : null;
                }
                default: return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or XmlException or ArgumentException)
        {
            Log.Warn($"Startup: {id} couldn't be read: {ex.Message}");
            return null;
        }
    }

    /// <summary>The task's definition file (System32\Tasks): the Task Scheduler's own API is COM, which KOS Engine can't use. Only administrators may read most of them.</summary>
    static bool? TaskIsOn(string path)
    {
        if (!path.StartsWith('\\') || path.Split('\\').Contains("..")) return null;
        var file = Path.Combine(Environment.SystemDirectory, "Tasks") + path;
        return File.Exists(file) ? TaskIsOn(new StringReader(File.ReadAllText(file))) : null;
    }

    /// <summary>Task/Settings/Enabled; on when it isn't written.</summary>
    internal static bool TaskIsOn(TextReader xml)
    {
        var doc = new XmlDocument { XmlResolver = null };
        using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        doc.Load(reader);
        return doc.DocumentElement?.SelectSingleNode("*[local-name()='Settings']/*[local-name()='Enabled']")?.InnerText.Trim() is not ("false" or "0");
    }
}
