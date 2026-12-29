using KosToolbox.Core.Text;

namespace KosToolbox.Core.Setup;

/// <summary>
/// What's new: the changes since KOS 4.0.0, by area, each with a screenshot shipped inside KOS Toolbox (<c>Assets/WhatsNew/&lt;Key&gt;.png</c>).
/// KOS Toolbox shows it once per user when its content is newer than the one that user last saw, and again from Settings › About.
/// </summary>
public static class WhatsNew
{
    /// <summary>The release this content describes. Raise it together with the content: every user who saw an older one sees it once more.</summary>
    public const string Release = "2026.12.25";

    /// <summary>One area: its screenshot's name, a Segoe Fluent Icons glyph for the list, a title, one sentence and the changes.</summary>
    public sealed record Area(string Key, string Glyph, string Title, string Text, IReadOnlyList<string> Items);

    /// <summary>The areas in the order they are shown; the texts are built in the current language.</summary>
    public static IReadOnlyList<Area> Areas =>
    [
        new("toolbox", "", Txt.WhatsNewToolboxTitle, Txt.WhatsNewToolboxText, Lines(Txt.WhatsNewToolboxItems)),
        new("start", "", Txt.WhatsNewStartTitle, Txt.WhatsNewStartText, Lines(Txt.WhatsNewStartItems)),
        new("bar", "", Txt.WhatsNewBarTitle, Txt.WhatsNewBarText, Lines(Txt.WhatsNewBarItems)),
        new("games", "", Txt.WhatsNewGamesTitle, Txt.WhatsNewGamesText, Lines(Txt.WhatsNewGamesItems)),
        new("peripherals", "", Txt.WhatsNewPeripheralsTitle, Txt.WhatsNewPeripheralsText, Lines(Txt.WhatsNewPeripheralsItems)),
        new("equalizer", "", Txt.WhatsNewEqualizerTitle, Txt.WhatsNewEqualizerText, Lines(Txt.WhatsNewEqualizerItems)),
        new("governor", "", Txt.WhatsNewGovernorTitle, Txt.WhatsNewGovernorText, Lines(Txt.WhatsNewGovernorItems)),
        new("diagnose", "", Txt.WhatsNewDiagnoseTitle, Txt.WhatsNewDiagnoseText, Lines(Txt.WhatsNewDiagnoseItems)),
        new("firewall", "", Txt.WhatsNewFirewallTitle, Txt.WhatsNewFirewallText, Lines(Txt.WhatsNewFirewallItems)),
        new("safety", "", Txt.WhatsNewSafetyTitle, Txt.WhatsNewSafetyText, Lines(Txt.WhatsNewSafetyItems)),
        new("photos", "", Txt.WhatsNewPhotosTitle, Txt.WhatsNewPhotosText, Lines(Txt.WhatsNewPhotosItems)),
        new("video", "", Txt.WhatsNewVideoTitle, Txt.WhatsNewVideoText, Lines(Txt.WhatsNewVideoItems)),
        new("tasks", "", Txt.WhatsNewTasksTitle, Txt.WhatsNewTasksText, Lines(Txt.WhatsNewTasksItems)),
        new("couch", "", Txt.WhatsNewCouchTitle, Txt.WhatsNewCouchText, Lines(Txt.WhatsNewCouchItems)),
    ];

    /// <summary>The changes of an area, one per line in its Txt.</summary>
    static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Whether a user who last saw <paramref name="seen"/> has something new: never saw it (an update from KOS 4.0.0, whose Toolbox had no such mark,
    /// or a value that isn't a version) or saw an older release's content.
    /// </summary>
    public static bool IsNewFor(string? seen) => !Version.TryParse(seen, out var v) || v < Version.Parse(Release);
}
