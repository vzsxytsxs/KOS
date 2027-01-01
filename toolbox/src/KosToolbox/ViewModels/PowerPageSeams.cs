using KosToolbox.Core.Power;
using KosToolbox.Core.SystemInfo;

namespace KosToolbox.ViewModels;

/// <summary>
/// What the Power page reads and changes in Windows' power plans. <see cref="RealPowerService"/> is the one in the app (each member is one
/// call to <see cref="PowerPlans"/>); tests give the page a fake. The pure helpers (parsing, validation, name rules) are still called directly.
/// </summary>
internal interface IPowerService
{
    List<PowerPlan> List();
    List<PowerSubgroupInfo> Read(Guid scheme);
    string Description(Guid id);
    void Activate(Guid scheme);
    Guid ActiveScheme();
    Task WriteAsync(IReadOnlyList<PowerWrite> writes);
    uint ReadValue(Guid scheme, Guid sub, Guid setting, bool ac);
    uint? TryReadValue(Guid scheme, Guid sub, Guid setting, bool ac);
    Task RunAsync(PowerPlanOp op);
    bool Verify(PowerPlanOp op, DateTime startedUtc);
    PowerSettingInfo ReadSetting(Guid scheme, Guid sub, Guid setting);
    /// <summary>The KOS plan made for this PC; null = none.</summary>
    KosPowerPlan? KosRecommended();
    IReadOnlyList<KosPlanDifference> KosDifferences(KosPowerPlan plan);
    IReadOnlyList<KosPlanSetting> KosSkipped(KosPowerPlan plan);
}

/// <summary>Straight to <see cref="PowerPlans"/> (PowrProf and, for the operations, the elevated process).</summary>
internal sealed class RealPowerService : IPowerService
{
    public List<PowerPlan> List() => PowerPlans.List();
    public List<PowerSubgroupInfo> Read(Guid scheme) => PowerPlans.Read(scheme);
    public string Description(Guid id) => PowerPlans.Description(id);
    public void Activate(Guid scheme) => PowerPlans.Activate(scheme);
    public Guid ActiveScheme() => PowerPlans.ActiveScheme();
    public Task WriteAsync(IReadOnlyList<PowerWrite> writes) => PowerPlans.WriteAsync(writes);
    public uint ReadValue(Guid scheme, Guid sub, Guid setting, bool ac) => PowerPlans.ReadValue(scheme, sub, setting, ac);
    public uint? TryReadValue(Guid scheme, Guid sub, Guid setting, bool ac) => PowerPlans.TryReadValue(scheme, sub, setting, ac);
    public Task RunAsync(PowerPlanOp op) => PowerPlans.RunAsync(op);
    public bool Verify(PowerPlanOp op, DateTime startedUtc) => PowerPlans.Verify(op, startedUtc);
    public PowerSettingInfo ReadSetting(Guid scheme, Guid sub, Guid setting) => PowerPlans.ReadSetting(scheme, sub, setting);
    public KosPowerPlan? KosRecommended() => KosPowerPlans.ForThisPc();
    public IReadOnlyList<KosPlanDifference> KosDifferences(KosPowerPlan plan) => KosPowerPlans.Differences(plan, new WindowsPlanStore(), CpuType.Current(), CStates.Saved());
    public IReadOnlyList<KosPlanSetting> KosSkipped(KosPowerPlan plan) => KosPowerPlans.Skipped(plan, new WindowsPlanStore());
}
