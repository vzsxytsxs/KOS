using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// No .reg file of the image writes the same value twice with different data or types: regedit keeps the last one, so the earlier line lies about
/// what the install has. A deletion ([-key] or "value"=-) is not a conflict, and what is written after it starts over.
/// </summary>
public class RegFileConflictTests
{
    /// <summary>"key | value: line 3 = ..., line 9 = ..." for each value written again with something else.</summary>
    static List<string> Conflicts(string path)
    {
        var lines = File.ReadAllLines(path); // the BOM picks UTF-16 or UTF-8
        var written = new Dictionary<(string Key, string Name), (int Line, string Data)>();
        var conflicts = new List<string>();
        string? key = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var at = i + 1;
            var line = lines[i].Trim();
            if (line.StartsWith("[-", StringComparison.Ordinal))
            {
                var gone = KeyOf(line[2..]);
                foreach (var k in written.Keys.Where(k => k.Key == gone || k.Key.StartsWith(gone + "\\", StringComparison.Ordinal)).ToList()) written.Remove(k);
                key = null;
                continue;
            }
            if (line.StartsWith('[')) { key = KeyOf(line[1..]); continue; }
            var m = Regex.Match(line, """^(?:@|"((?:[^"\\]|\\.)*)")\s*=\s*(.*)$""");
            if (key is null || !m.Success) continue;
            var data = m.Groups[2].Value;
            if (data.StartsWith("hex", StringComparison.OrdinalIgnoreCase))
                while (data.EndsWith('\\') && i + 1 < lines.Length) data = data[..^1] + lines[++i].Trim();
            var id = (key, m.Groups[1].Value.ToLowerInvariant()); // the default value (@) has the empty name
            data = Normalize(data);
            if (data == "-") { written.Remove(id); continue; }
            if (written.TryGetValue(id, out var before) && before.Data != data)
                conflicts.Add($"{key} | {(id.Item2.Length == 0 ? "@" : id.Item2)}: line {before.Line} = {before.Data}, line {at} = {data}");
            written[id] = (at, data);
        }
        return conflicts;
    }

    /// <summary>Case and the control set aside: CurrentControlSet is ControlSet001 on an installed Windows (Generate-KosExpected.ps1 reads them as one too).</summary>
    static string KeyOf(string rest) =>
        Regex.Replace(rest[..rest.LastIndexOf(']')].TrimEnd('\\').ToLowerInvariant(), @"^hkey_local_machine\\system\\controlset001(?=\\|$)", @"hkey_local_machine\system\currentcontrolset");

    /// <summary>The same data written another way is equal: number case and leading zeros, spaces in a hex list, a comment after the value. Text keeps its case.</summary>
    static string Normalize(string data)
    {
        if (Regex.Match(data, """^"(?:[^"\\]|\\.)*""" + "\"") is { Success: true } text) return text.Value;
        data = Regex.Replace(data.Split(';')[0], @"\s+", "").ToLowerInvariant();
        return data.StartsWith("dword:", StringComparison.Ordinal) ? "dword:" + data[6..].PadLeft(8, '0') : data;
    }

    [Fact]
    public void NoRegFileOfTheImageWritesAValueTwiceWithDifferentData()
    {
        var root = ImageImportTests.ImageRoot();
        var files = Directory.EnumerateFiles(root, "*.reg", SearchOption.AllDirectories).ToList();
        Assert.True(files.Count >= 9, $"Expected the image's 9 .reg files, found {files.Count}.");
        var conflicts = files.SelectMany(f => Conflicts(f).Select(c => $"{Path.GetRelativePath(root, f)}: {c}")).ToList();
        Assert.True(conflicts.Count == 0, "Only the last write counts; delete the others:\n" + string.Join("\n", conflicts));
    }

    [Theory]
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=\"2000\"\n[hkey_current_user\\a]\n\"v\"=\"1\"", 1)]                         // other data; case doesn't matter
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=\"1\"\n\"V\"=dword:00000001", 1)]                                               // other type
    [InlineData("[HKEY_CURRENT_USER\\A]\n@=\"x\"\n@=\"y\"", 1)]                                                                // the default value
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=hex:01,\\\n  02\n\"V\"=hex:01,\\\n  03", 1)]                                   // the difference is on the continued line
    [InlineData("[HKEY_LOCAL_MACHINE\\SYSTEM\\ControlSet001\\A]\n\"V\"=\"1\"\n[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\A]\n\"V\"=\"2\"", 1)]
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=\"C:\\\\\"\n\"W\"=\"1\"\n\"W\"=\"2\"", 1)]                                      // text ending in \ isn't a continuation
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=hex:0A,\\\n  02\n\"V\"=hex:0a,02\n\"D\"=dword:1\n\"D\"=dword:00000001 ; same", 0)]
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=\"1\"\n[HKEY_CURRENT_USER\\B]\n\"V\"=\"2\"\n;\"V\"=\"3\"", 0)]                 // other keys, a comment
    [InlineData("[HKEY_CURRENT_USER\\A]\n\"V\"=\"1\"\n\"V\"=-\n\"V\"=\"2\"", 0)]                                              // deleted in between
    [InlineData("[HKEY_CURRENT_USER\\A\\B]\n\"V\"=\"1\"\n[-HKEY_CURRENT_USER\\A]\n[HKEY_CURRENT_USER\\A\\B]\n\"V\"=\"2\"", 0)]
    public void FindsConflictsInUtf8AndUtf16(string body, int expected)
    {
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false), Encoding.Unicode })
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "Windows Registry Editor Version 5.00\r\n\r\n" + body.Replace("\n", "\r\n") + "\r\n", encoding);
                Assert.Equal(expected, Conflicts(path).Count);
            }
            finally { File.Delete(path); }
        }
    }

    [Fact]
    public void AConflictNamesBothLines()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, ["Windows Registry Editor Version 5.00", "", @"[HKEY_CURRENT_USER\A]", "\"V\"=\"2000\"", "", "\"V\"=\"1\""]);
            Assert.Equal("hkey_current_user\\a | v: line 4 = \"2000\", line 6 = \"1\"", Assert.Single(Conflicts(path)));
        }
        finally { File.Delete(path); }
    }
}
