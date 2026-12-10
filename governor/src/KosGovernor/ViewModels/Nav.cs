namespace KosGovernor.ViewModels;

/// <summary>A tab at the top of a section: the key of the page it shows and its name.</summary>
public sealed record NavTab(string Key, string Title);

/// <summary>
/// Where the window is: one of the sidebar's sections and, in the sections that have tabs, one of them. <see cref="Page"/> is
/// what the window draws. It holds no system state: choosing a place changes nothing but the view.
/// </summary>
public sealed class Nav : ObservableObject
{
    readonly Dictionary<string, NavTab[]> _tabs;
    /// <summary>The tab each section was left on: coming back to a section shows it again.</summary>
    readonly Dictionary<string, NavTab> _last = new();
    SectionItem _section;
    bool _leaving;

    public Nav()
    {
        Sections =
        [
            new SectionItem("Processes", Txt.GcSecProcesses, "\uE8FD"), new SectionItem("Rules", Txt.GcSecRules, "\uE9D5"), new SectionItem("Gamemode", "Gamemode", "\uE7FC"),
            new SectionItem("Director", Txt.EngDirSection, "\uE9D9"), new SectionItem("Replay", Txt.GameReplayLabel, "\uE714"), new SectionItem("Panel", Txt.PanelNoticeTitle, "\uE8A1"),
            new SectionItem("Settings", Txt.PageSettings, "\uE713"),
        ];
        // A section's first tab has the section's own key: Show("Rules") and Show("Director") open what they always did.
        _tabs = new()
        {
            ["Rules"] = [new("Rules", Txt.TabPrograms), new("Masks", Txt.GcSecMasks)],
            ["Gamemode"] = [new("Gamemode", Txt.GvTabChanges), new("GmPrograms", Txt.TabPrograms), new("GmGames", Txt.PageGames), new("Rtss", Txt.GvTabOverlay), new("GmOptions", Txt.TabServiceOptions)],
            ["Director"] = [new("Director", Txt.SlowNow), new("DirectorSettings", Txt.PageSettings)],
        };
        _section = Sections[0];
    }

    public IReadOnlyList<SectionItem> Sections { get; }

    public SectionItem Section
    {
        get => _section;
        set
        {
            if (value is null || ReferenceEquals(value, _section) || !Sections.Contains(value)) return; // the list unselecting is not a place
            // The tab list is one control for every section. It lets go of its tab before its tabs change: a list that loses the
            // selected item together with its items shows no tab marked in the section it came to.
            _leaving = true;
            Raise(nameof(Tab));
            _section = value;
            foreach (var n in new[] { nameof(Section), nameof(Tabs), nameof(HasTabs) }) Raise(n);
            _leaving = false;
            Raise(nameof(Tab));
            Raise(nameof(Page));
        }
    }

    /// <summary>The section's tabs; none in a section that is one page.</summary>
    public IReadOnlyList<NavTab> Tabs => _tabs.GetValueOrDefault(_section.Key) ?? [];
    public bool HasTabs => Tabs.Count > 0;

    public NavTab? Tab
    {
        get => _leaving ? null : Current;
        set
        {
            if (value is null || value == Current || !Tabs.Contains(value)) return; // the list unselecting, or a tab of another section
            _last[_section.Key] = value;
            Raise(nameof(Tab));
            Raise(nameof(Page));
        }
    }

    /// <summary>The key of the page shown: the tab's, or the section's own where it has no tabs.</summary>
    public string Page => Current?.Key ?? _section.Key;

    NavTab? Current => !HasTabs ? null : _last.GetValueOrDefault(_section.Key) ?? Tabs[0];

    /// <summary>Goes to a page by its key: a tab's (its section is chosen with it) or a section's.</summary>
    public void Show(string page)
    {
        foreach (var (section, tabs) in _tabs)
            if (tabs.FirstOrDefault(t => t.Key == page) is { } tab)
            {
                Section = Sections.First(s => s.Key == section);
                Tab = tab;
                return;
            }
        Section = Sections.First(s => s.Key == page);
    }
}
