namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Settings › Profiles (.kosprofile) ----------
    public static string ProfileHeader => L("Profiles (.kosprofile)", "Perfis (.kosprofile)");
    public static string ProfileNote => L("Carry this setup to another PC or keep it: the tweak choices, these preferences, the KOS Governor profiles and the GPU overclock profiles in one file. Importing shows what would change first; nothing is applied until you press Apply, and High-risk entries still ask.", "Leve esta configuração para outro PC ou guarde-a: as escolhas de ajustes, estas preferências, os perfis do KOS Governor e os perfis de overclock da GPU num só arquivo. Importar mostra antes o que mudaria; nada é aplicado até você clicar em Aplicar, e os itens de Alto risco ainda pedem confirmação.");
    public static string ProfileExport => L("Export…", "Exportar…");
    public static string ProfileImport => L("Import…", "Importar…");
    public static string ProfileApply => L("Apply the profile", "Aplicar o perfil");
    public static string ProfileCancel => L("Cancel", "Cancelar");
    public static string ProfileExporting => L("Reading every tweak for the export…", "Lendo todos os ajustes para exportar…");
    public static string ProfileReading => L("Reading what the profile would change…", "Lendo o que o perfil mudaria…");
    public static string ProfileApplying => L("Applying the profile…", "Aplicando o perfil…");
    public static string ProfileTooBig => L("That file is too big for a .kosprofile (over 1 MB).", "Esse arquivo é grande demais para um .kosprofile (mais de 1 MB).");
    public static string ProfileNotAProfile => L("That file isn't a .kosprofile.", "Esse arquivo não é um .kosprofile.");
    public static string ProfileNotJson(string error) => L($"That file isn't valid JSON: {error}", $"Esse arquivo não é um JSON válido: {error}");
    public static string ProfileNewer(int version) => L($"That profile was made by a newer KOS (format {version}): update KOS first.", $"Esse perfil foi feito por um KOS mais novo (formato {version}): atualize o KOS primeiro.");
    public static string ProfileBadSection(string section) => L($"The profile's \"{section}\" section isn't in the expected form: nothing was read from the file.", $"A seção \"{section}\" do perfil não está no formato esperado: nada foi lido do arquivo.");
    public static string ProfileSkipNotHere => L("not in this PC's catalog (another GPU, or another KOS version)", "não está no catálogo deste PC (outra GPU, ou outra versão do KOS)");
    public static string ProfileSkipOption(string option) => L($"unknown option \"{option}\"", $"opção desconhecida \"{option}\"");
    public static string ProfileExported(string path, int tweaks, int governor, int gpu) => L($"Exported {tweaks} tweak choices, {governor} Governor profiles and {gpu} GPU profiles to {path}.", $"Exportadas {tweaks} escolhas de ajustes, {governor} perfis do Governor e {gpu} perfis de GPU para {path}.");
    public static string ProfileExportFailed(string error) => L($"The export failed: {error}", $"A exportação falhou: {error}");
    public static string ProfileImportFailed(string error) => L($"The profile can't be imported: {error}", $"O perfil não pode ser importado: {error}");

    public static string ProfileTweaksHeader => L("Tweaks", "Ajustes");
    public static string ProfileSettingsHeader => L("Preferences", "Preferências");
    public static string ProfileGovernorHeader => L("KOS Governor profiles", "Perfis do KOS Governor");
    public static string ProfileGpuHeader => L("GPU overclock profiles", "Perfis de overclock da GPU");
    public static string ProfileSkippedHeader => L("Not imported", "Não importado");
    public static string ProfileTweakRow(string name, string from, string to, bool highRisk) => L($"{name}: {from} → {to}{(highRisk ? " (High risk: asks before applying)" : "")}", $"{name}: {from} → {to}{(highRisk ? " (Alto risco: pede confirmação antes de aplicar)" : "")}");
    public static string ProfileAlreadySet(int n) => n == 1 ? L("1 tweak is already as in the profile.", "1 ajuste já está como no perfil.") : L($"{n} tweaks are already as in the profile.", $"{n} ajustes já estão como no perfil.");
    public static string ProfileSettingName(string key) => key switch
    {
        "EnableAnimations" => PrefAnimations,
        "ReadMemoryOnStart" => PrefMemoryRead,
        "NavCollapsed" => L("Sidebar with icons only", "Barra lateral só com ícones"),
        "SaveFramesAutomatically" => L("Save frame captures automatically", "Salvar capturas de quadros automaticamente"),
        _ => key,
    };
    public static string ProfileSettingRow(string name, bool from, bool to) => L($"{name}: {(from ? "on" : "off")} → {(to ? "on" : "off")}", $"{name}: {(from ? "ligado" : "desligado")} → {(to ? "ligado" : "desligado")}");
    public static string ProfileGovernorRow(string name, int rules, int masks) => L($"{name}: added as a new profile ({rules} rules{(masks > 0 ? $", {masks} masks" : "")})", $"{name}: adicionado como um perfil novo ({rules} regras{(masks > 0 ? $", {masks} máscaras" : "")})");
    public static string ProfileGovernorTerminates(string name, string exes) => L($"{name} ends or pauses these programs while it applies: {exes}", $"{name} encerra ou pausa estes programas enquanto vale: {exes}");
    public static string ProfileGovernorStartsDropped(string name, string programs) => L($"{name}: the programs it would open ({programs}) are left out: a profile from a file never starts programs", $"{name}: os programas que ele abriria ({programs}) ficam de fora: um perfil vindo de um arquivo nunca inicia programas");
    public static string ProfileGovernorSystem(string name, string changes) => L($"{name}, when you choose it in KOS Governor, changes Windows while gamemode is on: {changes}", $"{name}, quando escolhido no KOS Governor, muda o Windows enquanto o Gamemode está ligado: {changes}");
    public static string ProfileRepeated(string section) => L($"That file isn't a valid .kosprofile: \"{section}\" appears more than once.", $"Esse arquivo não é um .kosprofile válido: \"{section}\" aparece mais de uma vez.");
    public static string ProfileGovernorEmpty => L("The profile is empty.", "O perfil está vazio.");
    public static string ProfileGovernorNull(string part) => L($"{part} is empty (null) in the file.", $"{part} está vazio (null) no arquivo.");
    public static string GovSysPowerPlan => L("power plan", "plano de energia");
    public static string GovSysStopWindowsUpdate => L("stops Windows Update", "para o Windows Update");
    public static string GovSysStopSearch => L("stops Windows Search", "para o Windows Search");
    public static string GovSysTransparencyOff => L("transparency off", "transparência desligada");
    public static string GovSysCStatesOff => L("processor idle states disabled (more power and heat)", "estados ociosos do processador desativados (mais consumo e calor)");
    public static string GovSysCleanMemory => L("cleans memory", "limpa a memória");
    public static string GovSysPurgeStandby => L("purges the standby list", "esvazia a lista de standby");
    public static string GovSysKeepAwake => L("keeps the PC awake", "mantém o PC acordado");
    public static string GovSysWifi => L("Wi-Fi without background scans", "Wi-Fi sem buscas em segundo plano");
    public static string GovSysAudio => L("low-latency audio", "áudio de baixa latência");
    public static string GovSysDwm => L("desktop compositor in MMCSS", "compositor da área de trabalho no MMCSS");
    public static string GovSysBackgroundEfficiency => L("background programs in efficiency mode", "programas em segundo plano no modo de eficiência");
    public static string GovSysMoveAlone => L("background programs off the game's cores", "programas em segundo plano fora dos núcleos do jogo");
    public static string GovSysLowDiskMemory => L("background programs at low disk and memory priority", "programas em segundo plano com prioridade baixa de disco e memória");
    public static string GovSysRestrainBackground => L("busy background programs lowered", "programas ocupados em segundo plano rebaixados");
    public static string GovSysThreadDirector => L("thread director (moves other programs' threads)", "diretor de threads (move as threads de outros programas)");
    public static string GovSysGameCores => L("cores reserved for the game", "núcleos reservados para o jogo");
    public static string GovSysRtssOsd => L("RTSS overlay", "overlay do RTSS");
    public static string GovSysRtssLimits => L("RTSS frame limits", "limites de quadros do RTSS");
    public static string GovSysRulePowerPlan => L("a program's own power plan", "o plano de energia próprio de um programa");
    public static string GovSysRuleCpuLimit => L("CPU limits on programs", "limites de CPU em programas");
    public static string GovSysRuleDisplayMode => L("a display mode", "um modo de tela");
    public static string GpuProfileItem => L("GPU profile", "Perfil de GPU");
    public static string GpuProfileEmpty => L("empty", "vazio");
    public static string GpuProfileTooManyPoints => L("too many points", "pontos demais");
    public static string GpuProfileBadName => L("no name, or a name over 60 characters", "sem nome, ou um nome com mais de 60 caracteres");
    public static string GpuProfileNotNumber(string value) => L($"\"{value}\" isn't a number", $"\"{value}\" não é um número");
    public static string GpuProfileBadFanMode(string? mode) => L($"unknown fan mode \"{mode}\"", $"modo de ventoinha desconhecido \"{mode}\"");
    public static string ProfileGovernorNeedsAdmin => L("Governor profiles need the toolbox as administrator: they are left out now.", "Perfis do Governor precisam do Toolbox como administrador: ficam de fora agora.");
    public static string ProfileGpuRow(string name) => L($"{name}: added to the list (not applied: choose it on the GPU page)", $"{name}: adicionado à lista (não aplicado: escolha-o na página GPU)");
    public static string ProfileNothing => L("Nothing in this profile would change anything here.", "Nada neste perfil mudaria algo aqui.");
    public static string ProfileUnknownSections(string names) => L($"Sections this KOS doesn't know were ignored: {names}.", $"Seções que este KOS não conhece foram ignoradas: {names}.");
    public static string ProfileApplied(int applied, int failed, int declined) => L($"Profile applied: {applied} changes read back as the profile{(failed > 0 ? $", {failed} didn't (see the list)" : "")}{(declined > 0 ? $", {declined} High-risk ones declined" : "")}.", $"Perfil aplicado: {applied} mudanças lidas de volta como no perfil{(failed > 0 ? $", {failed} não (veja a lista)" : "")}{(declined > 0 ? $", {declined} de Alto risco recusadas" : "")}.");
}
