using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Runs the PowerShell that installer\KOS-Setup.iss builds, without Inno: the string literals of a Powershell(...) call are joined and the names the procedure fills in
/// (Dir, Found, Quoted, Signer: each set from PsQuote(...) in the .iss) are replaced by the .iss's own PsQuote, read from the script and applied here (its StringChangeEx
/// lines, Pascal literals included), so a change to the quoting in the .iss is a change to what these tests run.
/// </summary>
internal static class IssPowershell
{
    public static string Iss() => File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", "KOS-Setup.iss")).Replace("\r\n", "\n");

    public static string Procedure(string name)
    {
        var m = Regex.Match(Iss(), @"^(procedure|function) " + Regex.Escape(name) + @"\b.*?^end;", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(m.Success, name + " is not in the script");
        return m.Value;
    }

    /// <summary>One Pascal string expression: 'text' ('' is a quote), #$2019 or #8217 characters, written one after another; null when it is anything else.</summary>
    static string? PascalString(string expr)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < expr.Length;)
        {
            var c = expr[i];
            if (char.IsWhiteSpace(c) || c == '+') { i++; continue; }
            if (c == '\'')
            {
                for (i++; ; i++)
                {
                    if (i >= expr.Length) return null;
                    if (expr[i] == '\'') { if (i + 1 < expr.Length && expr[i + 1] == '\'') { sb.Append('\''); i++; continue; } i++; break; }
                    sb.Append(expr[i]);
                }
            }
            else if (c == '#')
            {
                i++;
                var hex = i < expr.Length && expr[i] == '$';
                if (hex) i++;
                var j = i;
                while (j < expr.Length && Uri.IsHexDigit(expr[j]) && (hex || char.IsDigit(expr[j]))) j++;
                if (j == i) return null;
                sb.Append((char)Convert.ToInt32(expr[i..j], hex ? 16 : 10));
                i = j;
            }
            else return null;
        }
        return sb.ToString();
    }

    /// <summary>A function of the .iss that only returns a string of literals (<c>function Name: String; begin Result := '...' + '...'; end;</c>); null for anything else.</summary>
    public static string? StringFunction(string name)
    {
        var m = Regex.Match(Iss(), @"^function " + Regex.Escape(name) + @": String;\s*begin\s*Result := (.*?);\s*end;", RegexOptions.Multiline | RegexOptions.Singleline);
        return m.Success ? PascalString(m.Groups[1].Value) : null;
    }

    /// <summary>The PsQuote function of the .iss, applied: the replacements its StringChangeEx lines make, in order.</summary>
    public static string PsQuote(string raw)
    {
        var body = Procedure("PsQuote");
        var result = raw;
        var count = 0;
        foreach (Match m in Regex.Matches(body, @"StringChangeEx\(Result,\s*(.+?),\s*(.+?),\s*True\);"))
        {
            var from = PascalString(m.Groups[1].Value);
            var to = PascalString(m.Groups[2].Value);
            Assert.True(from is not null && to is not null, "can't read " + m.Value);
            result = result.Replace(from!, to);
            count++;
        }
        Assert.True(count > 0, "PsQuote has no replacement");
        return result;
    }

    /// <summary>
    /// The PowerShell the procedure passes to the Powershell(...) call that contains <paramref name="marker"/> (the first call when null). <paramref name="values"/> gives the raw
    /// text of Dir, Found, Quoted and Signer (put through PsQuote, as the .iss does) and Own (as is).
    /// </summary>
    public static string Script(string procedure, string? marker, IDictionary<string, string> values)
    {
        var body = Procedure(procedure);
        for (var at = body.IndexOf("Powershell(", StringComparison.Ordinal); at >= 0; at = body.IndexOf("Powershell(", at + 1, StringComparison.Ordinal))
        {
            var start = at + "Powershell(".Length;
            var depth = 0;
            var end = -1;
            for (var i = start; i < body.Length && end < 0; i++)
            {
                if (body[i] == '\'') { for (i++; i < body.Length; i++) if (body[i] == '\'') { if (i + 1 < body.Length && body[i + 1] == '\'') { i++; continue; } break; } }
                else if (body[i] == '(') depth++;
                else if (body[i] == ')') { if (depth == 0) end = i; else depth--; }
            }
            Assert.True(end > 0, "unbalanced Powershell( call in " + procedure);
            var script = Fill(body[start..end], values);
            if (marker is null || script.Contains(marker, StringComparison.Ordinal)) return script;
        }
        throw new InvalidOperationException($"no Powershell( call with '{marker}' in {procedure}");
    }

    static string Fill(string expr, IDictionary<string, string> values)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < expr.Length;)
        {
            var c = expr[i];
            if (c == '\'')
            {
                var j = i + 1;
                for (; j < expr.Length; j++) if (expr[j] == '\'') { if (j + 1 < expr.Length && expr[j + 1] == '\'') { j++; continue; } break; }
                sb.Append(PascalString(expr[i..(j + 1)]));
                i = j + 1;
            }
            else if (char.IsLetter(c))
            {
                var j = i;
                while (j < expr.Length && char.IsLetterOrDigit(expr[j])) j++;
                var name = expr[i..j];
                if (!values.ContainsKey(name) && StringFunction(name) is { } text) { sb.Append(text); i = j; continue; } // a constant piece, such as LinkCounter
                Assert.True(values.TryGetValue(name, out var raw), "the script uses " + name + " and the test gave no value");
                sb.Append(name == "Own" ? raw : PsQuote(raw!));
                i = j;
            }
            else i++; // spaces, '+' and line breaks between the pieces
        }
        return sb.ToString();
    }

    /// <summary>Runs the script in Windows PowerShell like Powershell(...) does (with the system's own PSModulePath), in <paramref name="cwd"/>.</summary>
    public static (int Exit, string Stdout, string Stderr) Run(string script, string cwd)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = cwd };
        // A runner started from PowerShell 7 hands its PSModulePath down: Windows PowerShell 5.1 would then load PowerShell 7's security module and fail on Get-Acl. KOS Setup runs it with the system's own path.
        psi.Environment.Remove("PSModulePath");
        using var p = Process.Start(psi)!;
        var stderr = p.StandardError.ReadToEndAsync(); // both at once: one after the other deadlocks when the second fills its pipe
        var stdout = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, stdout, stderr.Result);
    }
}
