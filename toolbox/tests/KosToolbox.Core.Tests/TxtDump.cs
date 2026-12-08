using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Every text of <see cref="Txt"/> as lines "member = value": constants and properties as they are, every method that returns a string called with fixed sentinel
/// arguments (a string parameter is "[pN]", a number 7001+N, a bool true, an enum its first value), then once more for each other value of a bool, enum or number
/// parameter (false, each other enum value, 1 and 0) so the branches are taken too. The same lines in every language and on every PC (invariant culture).
/// </summary>
internal static class TxtDump
{
    internal record Line(string Member, string Value);

    public static List<Line> Lines()
    {
        var culture = CultureInfo.CurrentCulture; var ui = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            var lines = new List<Line>();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var f in typeof(Txt).GetFields(Flags).Where(f => f.FieldType == typeof(string)))
                lines.Add(new(f.Name, Quote((string?)f.GetValue(null))));
            foreach (var p in typeof(Txt).GetProperties(Flags).Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0))
                lines.Add(new(p.Name, Call(() => (string?)p.GetValue(null))));
            foreach (var m in typeof(Txt).GetMethods(Flags).Where(m => m.ReturnType == typeof(string) && !m.IsSpecialName && !m.IsGenericMethodDefinition))
            {
                var ps = m.GetParameters();
                var name = $"{m.Name}({string.Join(",", ps.Select(p => TypeName(p.ParameterType)))})";
                var args = ps.Select((p, i) => Sentinel(p.ParameterType, i)).ToArray();
                lines.Add(new(name, Call(() => (string?)m.Invoke(null, args))));
                for (var i = 0; i < ps.Length; i++)
                    foreach (var (label, value) in Variants(ps[i].ParameterType))
                    {
                        var changed = (object?[])args.Clone(); changed[i] = value;
                        lines.Add(new($"{name}[{ps[i].Name}={label}]", Call(() => (string?)m.Invoke(null, changed))));
                    }
            }
            return lines.OrderBy(l => l.Member, StringComparer.Ordinal).ToList();
        }
        finally { CultureInfo.CurrentCulture = culture; CultureInfo.CurrentUICulture = ui; }
    }

    public static string Text(IEnumerable<Line> lines)
    {
        var sb = new StringBuilder();
        foreach (var l in lines) sb.Append(l.Member).Append(" = ").Append(l.Value).Append('\n');
        return sb.ToString();
    }

    static string Call(Func<string?> f)
    {
        try { return Quote(f()); }
        catch (TargetInvocationException ex) { return "!" + ex.InnerException!.GetType().Name; }
        catch (Exception ex) { return "!" + ex.GetType().Name; }
    }

    static string Quote(string? s) => s is null ? "null" : JsonSerializer.Serialize(s, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    static string TypeName(Type t) => Nullable.GetUnderlyingType(t) is { } u ? TypeName(u) + "?" : t.IsGenericType ? $"{t.Name.Split('`')[0]}<{string.Join(",", t.GetGenericArguments().Select(TypeName))}>" : t.Name;

    static bool IsNumber(Type t) => Type.GetTypeCode(t) is >= TypeCode.SByte and <= TypeCode.Decimal && !t.IsEnum;

    /// <summary>The sentinel of parameter <paramref name="i"/>; a type it doesn't know gets null (or its default for a struct).</summary>
    public static object? Sentinel(Type t, int i) => Sentinel(t, i, 0);

    static object? Sentinel(Type t, int i, int depth)
    {
        var u = Nullable.GetUnderlyingType(t) ?? t;
        if (u == typeof(string)) return $"[p{i}]";
        if (u == typeof(bool)) return true;
        if (u == typeof(char)) return 'X';
        if (u.IsEnum) return Enum.GetValues(u).GetValue(0);
        if (IsNumber(u)) return Convert.ChangeType(u == typeof(byte) || u == typeof(sbyte) ? 71 + i : 7001 + i, u, CultureInfo.InvariantCulture);
        if (u == typeof(DateTime)) return new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local); // Local: a text that calls ToLocalTime reads the same in every time zone (CI runs in UTC)
        if (u == typeof(TimeSpan)) return TimeSpan.FromSeconds(7001 + i);
        if (u.IsAssignableFrom(typeof(string[]))) return new[] { $"[p{i}a]", $"[p{i}b]" };
        // a record or class of the app: its widest public constructor, each argument a sentinel numbered from 10*(i+1)
        if (depth < 2 && u.Assembly == typeof(Txt).Assembly && u.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault() is { } ctor)
            try { return ctor.Invoke(ctor.GetParameters().Select((p, j) => Sentinel(p.ParameterType, 10 * (i + 1) + j, depth + 1)).ToArray()); }
            catch (TargetInvocationException) { } // a constructor that refuses sentinels: the parameter gets null below
        return u.IsValueType ? Activator.CreateInstance(u) : null;
    }

    static IEnumerable<(string, object?)> Variants(Type t)
    {
        var u = Nullable.GetUnderlyingType(t) ?? t;
        if (u == typeof(bool)) yield return ("false", false);
        else if (u.IsEnum) foreach (var v in Enum.GetValues(u).Cast<object>().Skip(1)) yield return (v.ToString()!, v);
        else if (IsNumber(u)) { yield return ("1", Convert.ChangeType(1, u, CultureInfo.InvariantCulture)); yield return ("0", Convert.ChangeType(0, u, CultureInfo.InvariantCulture)); }
        if (t != u || !t.IsValueType) yield return ("null", null);
    }
}
