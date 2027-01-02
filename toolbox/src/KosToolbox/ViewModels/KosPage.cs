using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.Views;
using Kos = KosToolbox.Core.Catalog.Pages;

namespace KosToolbox.ViewModels;

/// <summary>A drawing that follows the options it shows: the scene is made when it is asked for, which only the open tab does.</summary>
public class KosPicture : ObservableObject
{
    readonly Func<KosScene> _scene;

    public KosPicture(Func<KosScene> scene, params KosOption?[] follows)
    {
        _scene = scene;
        foreach (var o in follows)
            if (o is not null) o.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(KosOption.Value)) Raise(nameof(Scene)); };
    }

    public KosScene Scene => _scene();
}

/// <summary>A picture and the row it is about, in one card.</summary>
public sealed class KosFigure(Func<KosScene> scene, KosOption option, params KosOption?[] follows) : KosPicture(scene, [option, .. follows])
{
    public KosOption Option { get; } = option;
}

/// <summary>Figures side by side where they fit.</summary>
public sealed record KosFigures(IReadOnlyList<KosFigure> Items);

/// <summary>One choice as a picture: what it looks like, its name and what sets it apart.</summary>
public sealed class KosCard(OptionItem option, string title, string? text, Func<KosScene> scene, params KosOption?[] follows) : KosPicture(scene, follows)
{
    public OptionItem Option { get; } = option;
    public string Title { get; } = title;
    public string? Text { get; } = text;
    public override string ToString() => Title;
}

/// <summary>A catalog choice shown as pictures, under its row (the explanation, the defaults, the way back).</summary>
public sealed record KosCards(KosOption Option, IReadOnlyList<KosCard> Cards, double MinWidth, int Columns);

/// <summary>Rows in one card, with a title when the tab has more than one group of them.</summary>
public sealed record KosRows(string? Title, IReadOnlyList<object> Rows);

/// <summary>A KOS app, or where in the Toolbox it is, with a button that opens it.</summary>
public sealed record KosApp(string Title, string Text, string Glyph, ICommand OpenCommand);
public sealed record KosAppList(IReadOnlyList<KosApp> Items);

/// <summary>A tab of the KOS page: the catalog's groups (what "--item" and Apply KOS defaults use) and what it shows, top to bottom.</summary>
public sealed record KosTabViewModel(string Key, string Title, IReadOnlyList<GroupViewModel> Groups, IReadOnlyList<object> Blocks) : TabViewModel(Title, Groups);

/// <summary>
/// The KOS page: what only KOS has, in one place. Its settings are the catalog's entries of page "kos" under the ids they always had. An entry a
/// tab draws nothing for is a plain row, so a new one needs only its data; a tab with nothing in it is not shown.
/// </summary>
public sealed class KosPageViewModel : CatalogPageViewModel
{
    readonly IReadOnlyList<KosRow> _extra;

    public KosPageViewModel(IEnumerable<ICatalogItem> items, IReadOnlyList<KosApp> apps) : this(items.ToList(), apps, Extra(), t => new KosOption(t)) { }

    /// <summary>
    /// Rows that are not catalog entries (colors, sliders, lists, shortcuts), each with the key of its tab (Pages.KosTabs). See toolbox/README.md, "The KOS page".
    /// </summary>
    static IReadOnlyList<(string Tab, KosRow Row)> Extra() => [];

    internal KosPageViewModel(IReadOnlyList<ICatalogItem> items, IReadOnlyList<KosApp> apps, IReadOnlyList<(string Tab, KosRow Row)> extra, Func<TweakViewModel, KosOption> option)
        : base(Kos.Kos, Txt.PageKos, "\uE734", Txt.PageKosSubtitle, items, tabOrder: Kos.KosTabs, moreTabs: extra.Select(e => e.Tab), makeTab: new Builder(items, apps, extra, option).Tab) =>
        _extra = extra.Select(e => e.Row).ToList();

    public override async Task RefreshAsync()
    {
        foreach (var row in _extra) row.Refresh();
        await base.RefreshAsync();
    }

    /// <summary>What each tab shows. Every option is made once: the pictures and the "needs" of one tab follow the options of another.</summary>
    sealed class Builder
    {
        readonly Dictionary<string, KosOption> _options;
        readonly IReadOnlyList<ICatalogItem> _items;
        readonly IReadOnlyList<KosApp> _apps;
        readonly IReadOnlyList<(string Tab, KosRow Row)> _extra;

        public Builder(IReadOnlyList<ICatalogItem> items, IReadOnlyList<KosApp> apps, IReadOnlyList<(string Tab, KosRow Row)> extra, Func<TweakViewModel, KosOption> option)
        {
            (_items, _apps, _extra) = (items, apps, extra);
            _options = items.OfType<TweakViewModel>().Select(t => t.Tweak.Id == "taskbar-tint" ? TintDots(option(t)) : option(t)).ToDictionary(o => o.Id);
            foreach (var o in _options.Values)
            {
                if (o.Id.StartsWith("kos-start-", StringComparison.Ordinal) || o.Id is "kos-quiet-gamemode" or "kos-app-notices") Needs(o, "start-menu", v => v == "kosstart", Txt.KosNeedsStart);
                if (o.Id is "taskbar-tint" or "taskbar-buttons") Needs(o, "transparent-taskbar", v => v != Tweak.Off, Txt.KosNeedsTaskbarStyle);
                if (o.Id.StartsWith("kos-bar-", StringComparison.Ordinal)) Needs(o, "kos-bar", v => v != Tweak.Off, Txt.KosNeedsBar);
                if (o.Id == "dark-file-dialogs") Needs(o, "dark-windows", v => v != Tweak.Off, Txt.KosNeedsDark);
                if (o.Id.StartsWith("kos-couch-", StringComparison.Ordinal)) Needs(o, "kos-couch", v => v != Tweak.Off, Txt.KosNeedsCouch);
            }
        }

        void Needs(KosOption o, string parent, Func<string, bool> serves, string why) { if (Find(parent) is { } p) o.Needs(p, serves, why); }
        KosOption? Find(string id) => _options.GetValueOrDefault(id);
        /// <summary>Read, and not off (a choice can have more than one way of being on).</summary>
        bool On(string id) => Find(id)?.Value is { } v && v != Tweak.Off;

        public KosTabViewModel Tab(string key, IReadOnlyList<GroupViewModel> groups)
        {
            var drawn = new HashSet<string>();
            KosOption? Take(string id) { var o = Find(id); if (o is not null) drawn.Add(id); return o; }
            var blocks = new List<object>();
            switch (key)
            {
                case "Start menu":
                    blocks.Add(new KosPicture(() => new StartScene(Find("start-menu")?.Value, Layout, Stage: true), Find("start-menu"), Find("kos-start-layout")));
                    if (Take("start-menu") is { } menu) blocks.Add(new KosRows(null, [menu]));
                    if (Take("kos-start-layout") is { } layout)
                        blocks.Add(Cards(layout, 220, 3, v => v switch { "B5c" => (Txt.KosLayoutCompact, Txt.KosLayoutCompactText), "B1" => (Txt.KosLayoutWide, Txt.KosLayoutWideText), _ => (Txt.KosLayoutRecent, Txt.KosLayoutRecentText) },
                            v => new StartScene("kosstart", v, Stage: false)));
                    break;
                case "Taskbar":
                    blocks.Add(new KosPicture(() => Bar(Find("transparent-taskbar")?.Value), _options.Values.Where(o => o.Tweak.Tab == "Taskbar").ToArray()));
                    if (Take("transparent-taskbar") is { } style)
                        blocks.Add(Cards(style, 160, 4, v => (style.Tweak.Label(v)!, null), v => new TaskbarStyleScene(v, Tint), Find("taskbar-tint")));
                    break;
                case "Panels":
                    if (Take("kos-start-panel") is { } panel)
                        blocks.Add(Cards(panel, 220, 3, v => (panel.Tweak.Label(v)!, v switch { "columns" => Txt.KosPanelColumnsText, "plain" => Txt.KosPanelPlainText, _ => Txt.KosPanelListText }), v => new PanelScene(v)));
                    if (Take("kos-start-clock") is { } clock)
                        blocks.Add(Cards(clock, 220, 3, v => (clock.Tweak.Label(v)!, v == "together" ? Txt.KosClockTogetherText : Txt.KosClockSeparateText), v => new ClockScene(v == "together")));
                    break;
                case "Dark mode":
                    if (Take("dark-windows") is { } dark)
                        blocks.Add(Cards(dark, 220, 3, v => (dark.Tweak.Label(v)!, v switch { Tweak.Off => Txt.KosDarkOffText, "modern" => Txt.KosDarkModernText, _ => Txt.KosDarkClassicText }),
                            v => new DarkScene(v != Tweak.Off, Dialog: false, Modern: v == "modern")));
                    Figures(("dark-file-dialogs", on => new DarkScene(on && On("dark-windows"), Dialog: true, Modern: Find("dark-windows")?.Value == "modern")));
                    break;
                case "Explorer":
                    Figures(("no-blank-folders", on => new FolderScene(on)), ("menu-icons", on => new ContextMenuScene(on)));
                    break;
                case "Couch mode":
                    blocks.Add(new KosPicture(() => new CouchScene(Find("kos-couch")?.Value != Tweak.Off), Find("kos-couch")));
                    break;
            }

            void Figures(params (string Id, Func<bool, KosScene> Scene)[] of)
            {
                var figures = of.Select(f => (Option: Take(f.Id), f.Scene)).Where(f => f.Option is not null).Select(f => new KosFigure(() => f.Scene(On(f.Option!.Id)), f.Option!, Find("dark-windows"))).ToList();
                if (figures.Count > 0) blocks.Add(new KosFigures(figures));
            }

            // Everything else, in the catalog's order, a card for each of its groups.
            var rest = _items.Where(i => i.Tab == key && !(i is TweakViewModel t && drawn.Contains(t.Tweak.Id))).GroupBy(i => i.Group ?? "").ToList();
            foreach (var (g, i) in rest.Select((g, i) => (g, i)))
                blocks.Add(new KosRows(i == 0 ? null : g.Key == "Taskbar widget" ? Txt.WhatsNewBarTitle : Txt.CatalogHeading(g.Key), g.Select(r => r is TweakViewModel t ? _options[t.Tweak.Id] : (object)r).ToList()));
            if (_extra.Where(e => e.Tab == key).Select(e => (object)e.Row).ToList() is { Count: > 0 } extra) blocks.Add(new KosRows(null, extra));
            if (key == "KOS apps") blocks.Add(new KosAppList(_apps));
            return new(key, Txt.CatalogHeading(key), groups, blocks);
        }

        string Layout => Find("kos-start-layout")?.Value ?? "B5c";
        string Tint => Find("taskbar-tint")?.Value ?? "none";

        TaskbarScene Bar(string? style) => new(style ?? "off", Tint, Find("taskbar-buttons")?.Value ?? "windows", On("kos-bar"), On("kos-bar-now-playing"), On("kos-bar-cpu"), On("kos-bar-memory"),
            On("kos-bar-gpu"), On("kos-bar-temperatures"), On("kos-bar-batteries"), On("kos-bar-backdrop"));

        static KosCards Cards(KosOption option, double minWidth, int columns, Func<string, (string Title, string? Text)> words, Func<string, KosScene> scene, params KosOption?[] follows)
        {
            option.OnPictures = true;
            return new(option, option.Tweak.Options.Select(o => { var (title, text) = words(o.Key); return new KosCard(o, title, text, () => scene(o.Key), follows); }).ToList(), minWidth, columns);
        }

        /// <summary>The tint's options as what they put over the taskbar: nothing, three blacks, Windows' accent color.</summary>
        static KosOption TintDots(KosOption o)
        {
            var none = new LinearGradientBrush([new(Color.FromRgb(0x18, 0x18, 0x1C), 0.46), new(Color.FromRgb(0x77, 0x77, 0x77), 0.46), new(Color.FromRgb(0x77, 0x77, 0x77), 0.54), new(Color.FromRgb(0x18, 0x18, 0x1C), 0.54)], new(0, 0), new(1, 1));
            none.Freeze();
            KosDot Dot(OptionItem i) => i.Key switch
            {
                "none" => new(i.Key, i.Label, none), "light" => KosDot.Of("#5A5A60", i.Label, i.Key), "medium" => KosDot.Of("#2E2E33", i.Label, i.Key), "dark" => KosDot.Of("#000000", i.Label, i.Key),
                _ => new(i.Key, i.Label, KosDrawing.Accent),
            };
            var dots = o.Tweak.Options.Select(Dot).ToList();
            void Mark() { foreach (var d in dots) d.IsSelected = d.Key == o.Value; }
            o.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(KosOption.Value)) Mark(); };
            o.Dots = dots;
            return o;
        }
    }
}
