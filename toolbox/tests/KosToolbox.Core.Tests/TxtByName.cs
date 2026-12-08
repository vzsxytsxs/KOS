namespace KosToolbox.Core.Tests;

/// <summary>A Txt text named in an attribute (nameof): the texts are properties of the current language, not constants.</summary>
internal static class TxtByName
{
    public static string? Get(string? name) => name is null ? null : (string)typeof(Text.Txt).GetProperty(name)!.GetValue(null)!;
}
