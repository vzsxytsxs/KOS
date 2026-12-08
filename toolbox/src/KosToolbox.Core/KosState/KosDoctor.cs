using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.KosState;

/// <summary>One item KOS Doctor puts back; <see cref="AsksFirst"/> when applying it shows a risk confirmation first.</summary>
public sealed record DoctorRow(KosItem Item, bool AsksFirst);

/// <summary>What "Repair what Windows Update undid" would do with a check's result. Nothing is applied here.</summary>
public sealed record DoctorPlan(IReadOnlyList<DoctorRow> Repair, IReadOnlyList<KosItem> NotFixable, int Other, int LeftAsChosen)
{
    public bool Empty => Repair.Count == 0;
}

/// <summary>
/// KOS Doctor: from a fresh <see cref="KosCheck"/>, only what changed outside the toolbox (<see cref="KosSection.Outside"/>: Windows Update,
/// sfc, DISM or by hand). The user's own toolbox choices are never included, and <see cref="KosSection.Other"/> (KOS keys changed since the
/// last good state) can't be told apart from a change the user wanted, so it is only counted.
/// </summary>
public static class KosDoctor
{
    /// <param name="find">The catalog entry of an item's tweak id (null when this PC's catalog has none).</param>
    /// <param name="kosDefault">The option the KOS sets for an entry on this PC's profile.</param>
    public static DoctorPlan Plan(KosReport report, Func<string, Tweak?> find, Func<Tweak, string?> kosDefault)
    {
        var repair = new List<DoctorRow>();
        var notFixable = new List<KosItem>();
        foreach (var item in report.Items.Where(i => i.Section == KosSection.Outside))
        {
            if (item.NotFixable is not null) { notFixable.Add(item); continue; }
            var asks = item.Area == KosArea.Defender
                || item.TweakId is { } id && find(id) is { } t && (item.Option ?? kosDefault(t)) is { } option && t.ConfirmationFor(option) is not null;
            repair.Add(new(item, asks));
        }
        return new(repair, notFixable, report.Items.Count(i => i.Section == KosSection.Other), report.Items.Count(i => i.Section == KosSection.Toolbox));
    }
}
