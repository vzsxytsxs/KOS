using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.Views;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>The process rules tab of the config view.</summary>
public sealed partial class ConfigViewModel
{
    // ---------- rules ----------

    IEnumerable<RuleRow> Rows(Func<Profile, List<ProcessRule>> list, string filter)
    {
        foreach (var r in list(_config.Active).Where(r => filter.Length == 0 || r.Exe.Contains(filter, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(r => r.Exe, StringComparer.OrdinalIgnoreCase))
        {
            var exe = r.Exe;
            yield return new RuleRow
            {
                Title = exe, Summary = Labels.Summary(r), IsProcess = true, Weight = FontWeights.SemiBold, Indent = new Thickness(12, 0, 0, 0),
                EditCommand = new RelayCommand(() => EditRule(list, exe)),
                DeleteCommand = new RelayCommand(() => Delete(Txt.GcTheRuleFor(exe),c => list(c.Active).RemoveAll(x => x.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)))),
                AddServiceCommand = new RelayCommand(() => EditService(list, exe, null)),
                AddThreadCommand = new RelayCommand(() => EditThread(list, exe, null)),
            };
            foreach (var s in r.Services)
            {
                var name = s.Service;
                yield return new RuleRow
                {
                    Title = Txt.GcServiceRow(name),Summary = Labels.Summary(s), Indent = new Thickness(36, 0, 0, 0),
                    EditCommand = new RelayCommand(() => EditService(list, exe, name)),
                    DeleteCommand = new RelayCommand(() => Delete(Txt.GcTheServiceRule(name),c => Find(list(c.Active), exe)?.Services.RemoveAll(x => x.Service == name))),
                };
            }
            for (var i = 0; i < r.Threads.Count; i++)
            {
                var index = i;
                var t = r.Threads[i];
                var title = $"Thread: {(string.IsNullOrWhiteSpace(t.Description) ? "" : t.Description)}{(string.IsNullOrWhiteSpace(t.Module) ? "" : $" @ {t.Module}")}";
                yield return new RuleRow
                {
                    Title = title, Summary = Labels.Summary(t), Indent = new Thickness(36, 0, 0, 0),
                    EditCommand = new RelayCommand(() => EditThread(list, exe, index)),
                    DeleteCommand = new RelayCommand(() => Delete(Txt.GcThisThreadRule,c => Find(list(c.Active), exe)?.Threads.RemoveAt(index))),
                };
            }
        }
    }

    static ProcessRule? Find(List<ProcessRule> list, string exe) => list.FirstOrDefault(r => r.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));

    void Delete(string what, Action<GovernorConfig> remove)
    {
        if (Dialog.Confirm(Txt.GcDelete, Txt.GcDeleteAsk(what), Txt.GcDelete)) Mutate(remove, Txt.GcDeleted);
    }

    /// <summary>What the dialog doesn't show stays: without the mark, a program suspended only during the game would stay suspended for good.</summary>
    internal static ProcessRule Edited(ProcessRule edited, ProcessRule? old)
    {
        edited.UndoAtEnd = old?.UndoAtEnd == true;
        return edited;
    }

    /// <summary>The edited rule in the old one's place, with what the dialog doesn't show.</summary>
    internal static void Put(List<ProcessRule> l, string? exe, ProcessRule edited)
    {
        var old = exe is null ? null : Find(l, exe);
        Edited(edited, old);
        edited.Services = old?.Services ?? new();
        edited.Threads = old?.Threads ?? new();
        if (old is null) l.Add(edited);
        else l[l.IndexOf(old)] = edited;
    }

    void EditRule(Func<Profile, List<ProcessRule>> list, string? exe)
    {
        var existing = exe is null ? null : Find(list(_config.Active), exe);
        var edited = RuleDialog.EditProcess(existing is null ? null : Clone(existing), _main.RunningNames, _config,
            r => Validation.RuleProblem(Edited(r, existing), list(_config.Active).Where(x => x != existing).Append(r), _config.Masks, _main.Topology));
        if (edited is null) return;
        Mutate(c => Put(list(c.Active), exe, edited), Txt.GcRuleForSaved(edited.Exe));
    }

    /// <summary>
    /// Rules for several open programs at once. Games get the cores as CPU sets (Windows can still use other cores when it has
    /// to, and anti-cheats accept it better); other programs get them as affinity. Existing rules keep everything else.
    /// </summary>
    void AddFromOpen()
    {
        if (AddRulesDialog.Pick(_main.OpenPrograms(new GameList(_config.AutoGamemode.Games)), _config) is not { } pick) return;
        Mutate(c =>
        {
            foreach (var p in pick.Programs)
            {
                if (Find(c.Active.Rules, p.Name) is not { } rule) c.Active.Rules.Add(rule = new ProcessRule { Exe = p.Name });
                if (p.IsGame) rule.CpuSets = pick.Cores;
                else rule.Affinity = pick.Cores;
                if (pick.Children) rule.IncludeChildren = true;
                if (Validation.RuleProblem(rule, c.Active.Rules, c.Masks, _main.Topology) is { } problem) throw new InvalidOperationException($"{p.Name}: {problem}");
            }
        }, Txt.GcRulesSavedForPrograms(pick.Programs.Count));
    }

    void EditService(Func<Profile, List<ProcessRule>> list, string exe, string? service)
    {
        var parent = Find(list(_config.Active), exe);
        var existing = service is null ? null : parent?.Services.FirstOrDefault(s => s.Service == service);
        var edited = RuleDialog.EditService(existing is null ? null : Clone(existing), exe, _main.ServicesOf(exe), _config,
            s => s.Service.Length == 0 ? Txt.GcEnterServiceName
                : parent?.Services.Any(o => o != existing && o.Service.Equals(s.Service, StringComparison.OrdinalIgnoreCase)) == true ? Txt.GcRuleExistsFor(s.Service) : null);
        if (edited is null) return;
        Mutate(c =>
        {
            var p = Find(list(c.Active), exe) ?? throw new InvalidOperationException(Txt.GcRuleGone(exe));
            var i = service is null ? -1 : p.Services.FindIndex(s => s.Service == service);
            if (i < 0) p.Services.Add(edited); else p.Services[i] = edited;
        }, Txt.GcServiceRuleSaved(edited.Service));
    }

    void EditThread(Func<Profile, List<ProcessRule>> list, string exe, int? index)
    {
        var parent = Find(list(_config.Active), exe);
        var existing = index is { } i && parent is not null && i < parent.Threads.Count ? parent.Threads[i] : null;
        var (descriptions, modules) = ThreadsView.KnownThreads(exe);
        var edited = RuleDialog.EditThread(existing is null ? null : Clone(existing), exe, descriptions, modules, _config);
        if (edited is null) return;
        Mutate(c =>
        {
            var p = Find(list(c.Active), exe) ?? throw new InvalidOperationException(Txt.GcRuleGone(exe));
            if (index is { } at && at < p.Threads.Count) p.Threads[at] = edited; else p.Threads.Add(edited);
        }, Txt.GcThreadRuleSaved);
    }
}
