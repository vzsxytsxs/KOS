namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PlanTechnicalName(Guid id) => L($"Power plan {id}", $"Plano de energia {id}");
    public static string SubgroupTechnicalName(Guid id) => L($"Subgroup {id}", $"Subgrupo {id}");
    public static string SettingTechnicalName(Guid id) => L($"Setting {id}", $"Configuração {id}");
    public static string ChoiceTechnicalName(uint value) => L($"Value {value}", $"Valor {value}");
    public static string PowerNoSubgroup => L("Settings without a subgroup", "Configurações sem subgrupo");
    public static string PowerNoMetadata => L("Windows doesn't describe the allowed values for this setting, so it's shown read-only.", "O Windows não descreve os valores permitidos para esta configuração, então ela aparece só para leitura.");
    public static string PowerNotAChoice(uint value) => L($"{value} isn't one of the values Windows allows for this setting.", $"{value} não é um dos valores que o Windows permite para esta configuração.");
    public static string PowerOutOfRange(uint min, uint max, string units) => L($"Enter a value from {min} to {max}{(units.Length == 0 ? "" : " " + units)}.", $"Digite um valor de {min} a {max}{(units.Length == 0 ? "" : " " + units)}.");
    public static string PowerNotAStep(uint step, uint min) => L($"The value must go in steps of {step} starting at {min}.", $"O valor deve ir em passos de {step} a partir de {min}.");
    public static string PowerAccessDenied => L("Windows denied access to the power plan.", "O Windows negou o acesso ao plano de energia.");
    public static string ReleasePinNoVersion => L("This Windows doesn't report its version (DisplayVersion).", "Este Windows não informa a versão dele (DisplayVersion).");
    public static string HibernateFailed(string arg, int code, string output) => L($"powercfg /hibernate {arg} failed (exit code {code}): {output}", $"powercfg /hibernate {arg} falhou (código de saída {code}): {output}");

    // ---------- KOS plans ----------
    public static string KosPlans => L("KOS power plans", "Planos de energia do KOS");
    public static string KosPlanRecommended => L("Recommended for this PC", "Recomendado para este PC");
    public static string KosPlanUse => L("Use", "Usar");
    public static string KosPlanResetButton => L("Put the KOS values back", "Voltar aos valores do KOS");
    public static string KosPlanReset(string name) => L($"\"{name}\" is back to the KOS values (verified).", $"\"{name}\" voltou aos valores do KOS (verificado).");
    public static string KosPlanNotInstalled => L("Not installed. Use makes it and activates it.", "Não instalado. Usar cria o plano e o ativa.");
    public static string KosPlanNoDifferences => L("Every value is as KOS makes it.", "Todos os valores estão como o KOS os cria.");
    public static string KosPlanDifferences(int n) => n == 1 ? L("1 value differs from the KOS one:", "1 valor difere do original do KOS:") : L($"{n} values differ from the KOS ones:", $"{n} valores diferem dos originais do KOS:");
    public static string KosPlanDifference(string name, string source, string now, string original) => L($"{name}, {source}: {now} (KOS: {original})", $"{name}, {source}: {now} (KOS: {original})");
    public static string KosPlanSkipped(string names) => L($"This Windows doesn't have these settings, so they are not written: {names}.", $"Este Windows não tem estas configurações, então elas não são gravadas: {names}.");
    public static string KosPlanOtherPc => L("It wasn't made for this PC's processor. You can use it all the same.", "Ele não foi feito para o processador deste PC. Você pode usar mesmo assim.");
    public static string KosPlanNotTried => L("KOS hasn't been able to try this plan on a PC with this processor yet.", "O KOS ainda não pôde testar este plano em um PC com este processador.");
    public static string KosPlanX3D => L("The plan alone doesn't keep the game on the CCD with 3D V-Cache, because KOS turns off parts AMD uses for that. In KOS Governor, set Cores for games to 3D V-Cache CCD.", "O plano sozinho não mantém o jogo no CCD com 3D V-Cache, porque o KOS desliga partes que a AMD usa para isso. No KOS Governor, escolha CCD com 3D V-Cache em Núcleos para jogos.");
    public static string KosPlanPrevious => L("The KOS plan you already have stays as it is, with your changes.", "O plano do KOS que você já tem fica como está, com as suas mudanças.");
    public static string KosPlanWrongPc(string active, string? recommended) => recommended is null
        ? L($"{active} is active, but it wasn't made for this PC's processor.", $"{active} está ativo, mas não foi feito para o processador deste PC.")
        : L($"{active} is active, but the plan for this PC's processor is {recommended}.", $"{active} está ativo, mas o plano para o processador deste PC é o {recommended}.");

    // ---------- Manage plans ----------
    public static string PowerNameInvalid(int max) => L($"Enter a name of 1 to {max} characters, not starting with @, without line breaks or spaces at the start or end.", $"Digite um nome de 1 a {max} caracteres, sem começar com @, sem quebras de linha nem espaços no início ou no fim.");
    public static string PowerDescriptionInvalid(int max) => L($"The description can have up to {max} characters, not starting with @, without line breaks or spaces at the start or end.", $"A descrição pode ter até {max} caracteres, sem começar com @, sem quebras de linha nem espaços no início ou no fim.");
    public static string PowerNewIdNotUsed(string call) => L($"{call} didn't use the requested plan id.", $"{call} não usou o id de plano pedido.");
    public static string PowerNoOwnValue(Guid setting) => L($"The plan has no own value for {setting}.", $"O plano não tem valor próprio para {setting}.");
    public static string PowerSettingMissing(Guid setting) => L($"Windows doesn't list the power setting {setting}.", $"O Windows não lista a configuração de energia {setting}.");
    public static string PowerPowPathInvalid => L("Choose a .pow file with a full path.", "Escolha um arquivo .pow com o caminho completo.");
    public static string PowerPowPathMissing(string path) => L($"Not found: {path}", $"Não encontrado: {path}");
    public static string PowerExportFailed(string output) => output.Length == 0 ? L("powercfg couldn't export the plan.", "O powercfg não conseguiu exportar o plano.") : L($"powercfg couldn't export the plan: {output}", $"O powercfg não conseguiu exportar o plano: {output}");
    public static string PowerDeleteActive => L("The active plan can't be deleted. Activate another plan first, then delete this one.", "O plano ativo não pode ser excluído. Ative outro plano primeiro, depois exclua este.");
    public static string PlanSaveCopy => L("Save a copy", "Salvar uma cópia");
    public static string PlanRename => L("Rename", "Renomear");
    public static string PlanDelete => L("Delete", "Excluir");
    public static string PlanImport => L("Import…", "Importar…");
    public static string PlanExport => L("Export…", "Exportar…");
    public static string PlanRestoreDefaults => L("Restore default plans", "Restaurar planos padrão");
    public static string PlanManagement => L("Plan management", "Gerenciar planos");
    public static string PlanRestoreDefaultsTooltip => L("Windows deletes every plan it didn't ship with (copies, imported and custom plans, including the KOS plans) and resets its own plans to their default settings. Export the plans you want to keep first.", "O Windows exclui todos os planos que não vieram com ele (cópias, planos importados e personalizados, incluindo os planos do KOS) e volta os planos dele às configurações padrão. Exporte antes os planos que quiser manter.");
    public static string SaveCopyPrompt => L("Name for the new plan. It starts with the saved settings of this plan (pending changes aren't copied).", "Nome do novo plano. Ele começa com as configurações salvas deste plano (mudanças pendentes não são copiadas).");
    public static string CopyName(string name) => L($"{name} (copy)", $"{name} (cópia)");
    public static string RenamePlanTitle => L("Rename plan", "Renomear plano");
    public static string RenamePlanPrompt => L("Name of the plan:", "Nome do plano:");
    public static string PlanDescriptionTitle => L("Plan description", "Descrição do plano");
    public static string PlanDescriptionPrompt => L("Description of the plan (can be empty):", "Descrição do plano (pode ficar vazia):");
    public static string ImportPlanTitle => L("Import power plan", "Importar plano de energia");
    public static string ExportPlanTitle => L("Export power plan", "Exportar plano de energia");
    public static string PowFilter => L("Power plan files (*.pow)|*.pow", "Arquivos de plano de energia (*.pow)|*.pow");
    public static string PowerPendingFirst => L("Apply or discard the pending changes first.", "Aplique ou descarte as mudanças pendentes primeiro.");
    public static string PlanCopied(string name) => L($"\"{name}\" created and verified.", $"\"{name}\" criado e verificado.");
    public static string PlanRenamed(string name) => L($"Plan renamed to \"{name}\" and verified.", $"Plano renomeado para \"{name}\" e verificado.");
    public static string PlanDescriptionChanged(string name) => L($"Description of \"{name}\" changed and verified.", $"Descrição de \"{name}\" mudada e verificada.");
    public static string PlanDeleted(string name) => L($"\"{name}\" deleted and verified.", $"\"{name}\" excluído e verificado.");
    public static string PlanImported(string file) => L($"{file} imported and verified.", $"{file} importado e verificado.");
    public static string PlanExported(string path) => L($"Plan exported to {path}.", $"Plano exportado para {path}.");
    public static string PlansRestored => L("Default plans restored.", "Planos padrão restaurados.");
    public static string PowerOpNotConfirmed => L("Windows didn't confirm the change when it was read again. The page shows what Windows has now.", "O Windows não confirmou a mudança quando foi lido de novo. A página mostra o que o Windows tem agora.");

    // ---------- Setting (⋯ menu) ----------
    public static string PowerCustomTitle => L("Custom value", "Valor personalizado");
    public static string PowerCustomValue => L("Custom value…", "Valor personalizado…");
    public static string PowerDiscardSetting => L("Discard change", "Descartar mudança");
    public static string PowerRemoveValue => L("Remove value (use plan default)", "Remover valor (usar o padrão do plano)");
    public static string PowerShowInWindows => L("Show in Windows power options", "Mostrar nas Opções de Energia do Windows");
    public static string PowerHideInWindows => L("Hide in Windows power options", "Ocultar nas Opções de Energia do Windows");
    public static string PowerHiddenPill => L("Hidden", "Oculto");
    public static string PowerDiffersPill => L("Differs", "Difere");
    public static string PowerHiddenTooltip => L("Hidden in Windows power options (Control Panel).", "Oculto nas Opções de Energia do Windows (Painel de Controle).");
    public static string PowerDefaultPill => L("Default", "Padrão");
    public static string PowerDefaultTooltip => L("The plan stores no value here, so this plan's default value applies.", "O plano não guarda valor aqui, então vale o valor padrão deste plano.");
    public static string PowerSubgroupIsHidden(string name, string group) => L($"\"{name}\" can't be shown on its own: its whole subgroup \"{group}\" is hidden in Windows power options.", $"\"{name}\" não pode ser mostrado sozinho: o subgrupo \"{group}\" inteiro está oculto nas Opções de Energia do Windows.");
    public static string PowerCustomPrompt(string name, string mode) => L($"Value for \"{name}\" ({mode}): decimal, or hexadecimal starting with 0x. Values outside the list may not be supported by Windows or drivers.", $"Valor para \"{name}\" ({mode}): decimal, ou hexadecimal começando com 0x. Valores fora da lista podem não ser aceitos pelo Windows ou pelos drivers.");
    public static string PowerValueRemoved(string name) => L($"\"{name}\" now uses this plan's default value (verified).", $"\"{name}\" agora usa o valor padrão deste plano (verificado).");
    public static string PowerAttributeChanged(string name, bool hidden) => hidden
        ? L($"\"{name}\" is now hidden in Windows power options (verified).", $"\"{name}\" agora está oculto nas Opções de Energia do Windows (verificado).")
        : L($"\"{name}\" now shows in Windows power options (verified).", $"\"{name}\" agora aparece nas Opções de Energia do Windows (verificado).");

    // ---------- Comparison ----------
    public static string PowerCompare => L("Compare with other plans", "Comparar com outros planos");
    public static string PowerOnlyDifferent => L("Only settings that differ", "Só configurações diferentes");
    public static string PowerCompareLine(string plan, string value) => $"{plan}: {value}";
}
