namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PlanTechnicalName(Guid id) => L($"Power plan {id}", $"Power plan {id}");
    public static string SubgroupTechnicalName(Guid id) => L($"Subgroup {id}", $"Subgroup {id}");
    public static string SettingTechnicalName(Guid id) => L($"Setting {id}", $"Setting {id}");
    public static string ChoiceTechnicalName(uint value) => L($"Value {value}", $"Value {value}");
    public static string PowerNoSubgroup => L("Settings without a subgroup", "Settings without a subgroup");
    public static string PowerNoMetadata => L("Windows doesn't describe the allowed values for this setting, so it's shown read-only.", "Windows doesn't describe the allowed values for this setting, so it's shown read-only.");
    public static string PowerNotAChoice(uint value) => L($"{value} isn't one of the values Windows allows for this setting.", $"{value} isn't one of the values Windows allows for this setting.");
    public static string PowerOutOfRange(uint min, uint max, string units) => L($"Enter a value from {min} to {max}{(units.Length == 0 ? "" : " " + units)}.", $"Enter a value from {min} to {max}{(units.Length == 0 ? "" : " " + units)}.");
    public static string PowerNotAStep(uint step, uint min) => L($"The value must go in steps of {step} starting at {min}.", $"The value must go in steps of {step} starting at {min}.");
    public static string PowerAccessDenied => L("Windows denied access to the power plan.", "Windows denied access to the power plan.");
    public static string ReleasePinNoVersion => L("This Windows doesn't report its version (DisplayVersion).", "This Windows doesn't report its version (DisplayVersion).");
    public static string HibernateFailed(string arg, int code, string output) => L($"powercfg /hibernate {arg} failed (exit code {code}): {output}", $"powercfg /hibernate {arg} failed (exit code {code}): {output}");

    // ---------- Manage plans ----------
    public static string PowerNameInvalid(int max) => L($"Enter a name of 1 to {max} characters, not starting with @, without line breaks or spaces at the start or end.", $"Enter a name of 1 to {max} characters, not starting with @, without line breaks or spaces at the start or end.");
    public static string PowerDescriptionInvalid(int max) => L($"The description can have up to {max} characters, not starting with @, without line breaks or spaces at the start or end.", $"The description can have up to {max} characters, not starting with @, without line breaks or spaces at the start or end.");
    public static string PowerNewIdNotUsed(string call) => L($"{call} didn't use the requested plan id.", $"{call} didn't use the requested plan id.");
    public static string PowerNoOwnValue(Guid setting) => L($"The plan has no own value for {setting}.", $"The plan has no own value for {setting}.");
    public static string PowerSettingMissing(Guid setting) => L($"Windows doesn't list the power setting {setting}.", $"Windows doesn't list the power setting {setting}.");
    public static string PowerPowPathInvalid => L("Choose a .pow file with a full path.", "Choose a .pow file with a full path.");
    public static string PowerPowPathMissing(string path) => L($"Not found: {path}", $"Not found: {path}");
    public static string PowerExportFailed(string output) => output.Length == 0 ? "powercfg couldn't export the plan." : $"powercfg couldn't export the plan: {output}";
    public static string PowerDeleteActive => L("The active plan can't be deleted. Activate another plan first, then delete this one.", "The active plan can't be deleted. Activate another plan first, then delete this one.");
    public static string PlanSaveCopy => L("Save a copy", "Save a copy");
    public static string PlanRename => L("Rename", "Rename");
    public static string PlanDelete => L("Delete", "Delete");
    public static string PlanImport => L("Import…", "Import…");
    public static string PlanExport => L("Export…", "Export…");
    public static string PlanRestoreDefaults => L("Restore default plans", "Restore default plans");
    public static string PlanManagement => L("Plan management", "Plan management");
    public static string PlanRestoreDefaultsTooltip => L("Windows deletes every plan it didn't ship with (copies, imported and custom plans, including the KOS plans) and resets its own plans to their default settings. Export the plans you want to keep first.", "Windows deletes every plan it didn't ship with (copies, imported and custom plans, including the KOS plans) and resets its own plans to their default settings. Export the plans you want to keep first.");
    public static string SaveCopyPrompt => L("Name for the new plan. It starts with the saved settings of this plan (pending changes aren't copied).", "Name for the new plan. It starts with the saved settings of this plan (pending changes aren't copied).");
    public static string CopyName(string name) => L($"{name} (copy)", $"{name} (copy)");
    public static string RenamePlanTitle => L("Rename plan", "Rename plan");
    public static string RenamePlanPrompt => L("Name of the plan:", "Name of the plan:");
    public static string PlanDescriptionTitle => L("Plan description", "Plan description");
    public static string PlanDescriptionPrompt => L("Description of the plan (can be empty):", "Description of the plan (can be empty):");
    public static string ImportPlanTitle => L("Import power plan", "Import power plan");
    public static string ExportPlanTitle => L("Export power plan", "Export power plan");
    public static string PowFilter => L("Power plan files (*.pow)|*.pow", "Power plan files (*.pow)|*.pow");
    public static string PowerPendingFirst => L("Apply or discard the pending changes first.", "Apply or discard the pending changes first.");
    public static string PlanCopied(string name) => L($"\"{name}\" created and verified.", $"\"{name}\" created and verified.");
    public static string PlanRenamed(string name) => L($"Plan renamed to \"{name}\" and verified.", $"Plan renamed to \"{name}\" and verified.");
    public static string PlanDescriptionChanged(string name) => L($"Description of \"{name}\" changed and verified.", $"Description of \"{name}\" changed and verified.");
    public static string PlanDeleted(string name) => L($"\"{name}\" deleted and verified.", $"\"{name}\" deleted and verified.");
    public static string PlanImported(string file) => L($"{file} imported and verified.", $"{file} imported and verified.");
    public static string PlanExported(string path) => L($"Plan exported to {path}.", $"Plan exported to {path}.");
    public static string PlansRestored => L("Default plans restored.", "Default plans restored.");
    public static string PowerOpNotConfirmed => L("Windows didn't confirm the change when it was read again. The page shows what Windows has now.", "Windows didn't confirm the change when it was read again. The page shows what Windows has now.");

    // ---------- Setting (⋯ menu) ----------
    public static string PowerCustomTitle => L("Custom value", "Custom value");
    public static string PowerCustomValue => L("Custom value…", "Custom value…");
    public static string PowerDiscardSetting => L("Discard change", "Discard change");
    public static string PowerRemoveValue => L("Remove value (use plan default)", "Remove value (use plan default)");
    public static string PowerShowInWindows => L("Show in Windows power options", "Show in Windows power options");
    public static string PowerHideInWindows => L("Hide in Windows power options", "Hide in Windows power options");
    public static string PowerSettingMenu => L("Setting options", "Setting options");
    public static string PowerHiddenPill => L("Hidden", "Hidden");
    public static string PowerDiffersPill => L("Differs", "Differs");
    public static string PowerHiddenTooltip => L("Hidden in Windows power options (Control Panel).", "Hidden in Windows power options (Control Panel).");
    public static string PowerDefaultPill => L("Default", "Default");
    public static string PowerDefaultTooltip => L("The plan stores no value here, so this plan's default value applies.", "The plan stores no value here, so this plan's default value applies.");
    public static string PowerSubgroupIsHidden(string name, string group) => L($"\"{name}\" can't be shown on its own: its whole subgroup \"{group}\" is hidden in Windows power options.", $"\"{name}\" can't be shown on its own: its whole subgroup \"{group}\" is hidden in Windows power options.");
    public static string PowerCustomPrompt(string name, string mode) => L($"Value for \"{name}\" ({mode}): decimal, or hexadecimal starting with 0x. Values outside the list may not be supported by Windows or drivers.", $"Value for \"{name}\" ({mode}): decimal, or hexadecimal starting with 0x. Values outside the list may not be supported by Windows or drivers.");
    public static string PowerValueRemoved(string name) => L($"\"{name}\" now uses this plan's default value (verified).", $"\"{name}\" now uses this plan's default value (verified).");
    public static string PowerAttributeChanged(string name, bool hidden) => hidden
        ? $"\"{name}\" is now hidden in Windows power options (verified)."
        : $"\"{name}\" now shows in Windows power options (verified).";

    // ---------- Comparison ----------
    public static string PowerCompare => L("Compare with other plans", "Compare with other plans");
    public static string PowerOnlyDifferent => L("Only settings that differ", "Only settings that differ");
    public static string PowerCompareLine(string plan, string value) => L($"{plan}: {value}", $"{plan}: {value}");
}
