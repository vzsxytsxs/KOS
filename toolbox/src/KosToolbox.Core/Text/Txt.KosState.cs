using KosToolbox.Core.KosState;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the KOS state page: what Windows Update, sfc or DISM put back after the KOS changed it.</summary>
public static partial class Txt
{
    public static string PageKosState => L("KOS state", "Estado do KOS");
    public static string PageKosStateSubtitle => L("What Windows Update, sfc or DISM put back after the KOS changed it.", "O que o Windows Update, o sfc ou o DISM trouxeram de volta depois que o KOS mudou.");
    public static string KosStateIntro => L("Compares this PC with what every install of this KOS sets, with your KOS profile's defaults, and the other values of the KOS keys with their last good state. Nothing changes until you apply.",
        "Compara este PC com o que toda instalação deste KOS define, com os padrões do seu perfil do KOS, e os outros valores das chaves do KOS com o último estado bom. Nada muda até você aplicar.");
    public static string KosCheckNow => L("Check", "Verificar");
    public static string KosApplyChecked => L("Apply checked", "Aplicar marcados");
    public static string KosNothing => L("Everything matches the KOS.", "Tudo corresponde ao KOS.");
    public static string KosChecking => L("Checking…", "Verificando…");
    public static string KosNotChecked => L("Not checked yet.", "Ainda não verificado.");
    public static string KosApplyNote => L("Checked items go back to the KOS value (or to the last good state's). Some need a restart. What you leave unchecked in the other changes is kept as the new last good state.",
        "Os itens marcados voltam ao valor do KOS (ou ao do último estado bom). Alguns precisam reiniciar. O que ficar desmarcado nas outras mudanças é guardado como o novo último estado bom.");

    // layout system: tiles, groups, one-line notes (the full text in the (i))
    public static string KosApplyNoteShort => L("Checked items go back to the KOS value. Some need a restart.", "Os itens marcados voltam ao valor do KOS. Alguns precisam reiniciar.");
    public static string KosTileUnreadable => L("Couldn't be read", "Não puderam ser lidos");
    public static string KosTileChecked => L("Checked", "Verificados");
    public static string KosUnreadableWhich => L("Point here to see which", "Passe o mouse para ver"); // fits the summary card at 1280
    public static string KosExpandAll => L("Expand all", "Expandir tudo");
    public static string KosCollapseAll => L("Collapse all", "Recolher tudo");
    public static string KosSectionShort(KosSection s) => s switch
    {
        KosSection.Outside => L("Windows Update, sfc, DISM or by hand", "Windows Update, sfc, DISM ou à mão"),
        KosSection.Other => L("KOS keys vs. the last good state", "Chaves do KOS vs. o último estado bom"),
        _ => L("Your own choices", "Suas próprias escolhas"),
    };
    public static string KosLastCheck(DateTime? at) => at is { } t ? L($"Last check {t:t} · check again", $"Última verificação {t:t} · verificar de novo") : L("Not checked yet · check now", "Ainda não verificado · verificar agora");

    public static string KosAbsent => L("absent", "ausente");
    public static string KosDeleted => L("deleted", "excluído");
    public static string KosExists => L("exists", "existe");
    public static string KosDefaultValue => L("(Default)", "(Padrão)");

    public static string KosSectionTitle(KosSection s) => s switch
    {
        KosSection.Outside => L("Changed outside the toolbox", "Mudado fora do Toolbox"),
        KosSection.Other => L("Other changes in the KOS keys", "Outras mudanças do KOS"), // a summary card's title: one line at 1280
        _ => L("Changed in the toolbox", "Mudado no Toolbox"),
    };

    public static string KosSectionNote(KosSection s) => s switch
    {
        KosSection.Outside => L("Windows Update, sfc, DISM or a manual change. Checked: they go back to the KOS value.", "Windows Update, sfc, DISM ou uma mudança manual. Marcados: voltam ao valor do KOS."),
        KosSection.Other => L("Values in the keys the KOS sets that changed since the last good state. Checked: they go back to it.", "Valores nas chaves que o KOS define que mudaram desde o último estado bom. Marcados: voltam a ele."),
        _ => L("You changed these on purpose in the toolbox (its history). Check one to put the KOS value back.", "Você mudou estes de propósito no Toolbox (o histórico dele). Marque um para voltar o valor do KOS."),
    };

    public static string KosAreaName(KosArea a) => a switch
    {
        KosArea.Settings => L("Setting", "Ajuste"),
        KosArea.Services => L("Service", "Serviço"),
        KosArea.Tasks => L("Scheduled task", "Tarefa agendada"),
        KosArea.Apps => L("App", "Aplicativo"),
        KosArea.Features => L("Windows feature", "Recurso do Windows"),
        KosArea.Files => L("File", "Arquivo"),
        KosArea.Ai => L("AI", "IA"),
        KosArea.Defender => "Defender / SmartScreen",
        _ => L("Registry", "Registro"),
    };

    public static string KosRemoved => L("removed", "removido");
    public static string KosInstalled(string version, bool provisionedOnly) =>
        provisionedOnly ? L($"provisioned for new accounts ({version})", $"provisionado para novas contas ({version})") : L($"installed ({version})", $"instalado ({version})");
    public static string KosFeatureState(bool capability, bool on) => capability ? (on ? L("installed", "instalado") : L("not installed", "não instalado")) : on ? L("on", "ligado") : L("off", "desligado");
    public static string KosCapabilityNotInstalled => L("The toolbox doesn't install capabilities: add it in Settings › System › Optional features.", "O Toolbox não instala capacidades: adicione em Configurações › Sistema › Recursos opcionais.");
    public static string KosDefenderSafeMode => L("Defender's own files are in use and protected while it runs: they can only be removed with Defender, in Safe Mode (not available yet).",
        "Os arquivos do próprio Defender estão em uso e protegidos enquanto ele roda: só podem ser removidos com o Defender no Modo de Segurança (ainda não disponível).");
    public static string KosRestartToFinish => L("Windows features and capabilities finish changing after a restart.", "Recursos e capacidades do Windows terminam de mudar depois de reiniciar.");

    public static string KosValues(KosSection s, string expected, string current) =>
        s == KosSection.Other ? L($"Last good: {expected} · now: {current}", $"Último bom: {expected} · agora: {current}") : L($"KOS: {expected} · now: {current}", $"KOS: {expected} · agora: {current}");

    public static string KosService(string service, string value) =>
        value.Equals("Start", StringComparison.OrdinalIgnoreCase) ? L($"{service} (service)", $"{service} (serviço)") : L($"{service} (service) → {value}", $"{service} (serviço) → {value}");
    public static string KosServiceKey(string service) => L($"{service} (service key)", $"{service} (chave de serviço)");
    public static string KosKey(string name) => L($"{name} (key)", $"{name} (chave)");
    public static string KosTaskState(string state) => state switch { "absent" => L("deleted", "excluída"), "enabled" => L("enabled", "ativada"), _ => L("disabled", "desativada") };
    public static string KosShortValue(string v)
    {
        var one = v.Replace('\n', ' ');
        return one.Length == 0 ? L("(empty)", "(vazio)") : one.Length > 48 ? one[..47] + "…" : one;
    }
    public static string KosSourceDetail(string? source) => string.IsNullOrEmpty(source) ? "" : L($"Set by {source}", $"Definido por {source}");
    public static string KosCantWriteType(string type) => L($"A {type} value can't be written back.", $"Um valor {type} não pode ser regravado.");
    public static string KosDefenderProtected => L("Defender is installed on this PC: its settings change only on the Microsoft Defender and SmartScreen entry, which checks Tamper Protection and asks first.",
        "O Defender está instalado neste PC: as configurações dele só mudam na entrada Microsoft Defender e SmartScreen, que verifica a Proteção contra Violações e pergunta antes.");
    public static string DefenderServiceRefused => L("Defender is installed: its services are turned off only by the Microsoft Defender and SmartScreen entry (Tweaks › Security), which checks Tamper Protection and asks first.",
        "O Defender está instalado: os serviços dele só são desligados pela entrada Microsoft Defender e SmartScreen (Ajustes › Segurança), que verifica a Proteção contra Violações e pergunta antes.");
    public static string KosDefenderMarkerProtected => L("This marker records how the image treats Defender: it is only written by the image and the Defender script.", "Este marcador registra como a imagem trata o Defender: só é gravado pela imagem e pelo script do Defender.");
    public static string KosHighRiskOwnPage => L("This setting belongs to a high-risk entry: change it on that entry's own page, which asks first.", "Este ajuste pertence a uma entrada de alto risco: mude-o na página dessa entrada, que pergunta antes.");

    public static string KosReferenceText(KosReference? machine, KosReference? user)
    {
        var r = machine ?? user;
        if (r is null) return L("No saved state yet: the first check with nothing to fix (or the first fix) saves the last good state for the other changes.",
            "Nenhum estado salvo ainda: a primeira verificação sem nada a corrigir (ou a primeira correção) salva o último estado bom para as outras mudanças.");
        var when = DateTime.TryParse(r.Snapshot.CapturedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? t.ToLocalTime().ToString("g") : r.Snapshot.CapturedAt ?? "?";
        return r.Kind == KosReferenceKind.LastGood ? L($"Other changes are compared with the last good state ({when}).", $"As outras mudanças são comparadas com o último estado bom ({when}).")
            : L($"Other changes are compared with the state the KOS setup left ({when}).", $"As outras mudanças são comparadas com o estado que a instalação do KOS deixou ({when}).");
    }

    public static string KosSummary(int compared, int outside, int other, int toolbox) =>
        outside + other + toolbox == 0 ? L($"{compared:N0} items checked. {KosNothing}", $"{compared:N0} itens verificados. {KosNothing}")
        : L($"{compared:N0} items checked: {outside} changed outside the toolbox, {other} other changes, {toolbox} changed in the toolbox.",
            $"{compared:N0} itens verificados: {outside} mudados fora do Toolbox, {other} outras mudanças, {toolbox} mudados no Toolbox.");
    public static string KosUnreadable(int count, bool admin) => L($"{count} items couldn't be read{(admin ? "" : ": restart as administrator to check them")}.",
        $"{count} itens não puderam ser lidos{(admin ? "" : ": reinicie como administrador para verificá-los")}.");
    public static string KosSavedLastGood => L("Nothing to fix: saved as the last good state.", "Nada a corrigir: salvo como o último estado bom.");
    public static string KosCheckedCount(int count) => count == 1 ? L("1 item checked", "1 item marcado") : L($"{count} items checked", $"{count} itens marcados");
    public static string KosApplied(int ok, int total) => ok == total
        ? L($"{total} {(total == 1 ? "item is" : "items are")} back to the KOS state (read back).", $"{total} {(total == 1 ? "item voltou" : "itens voltaram")} ao estado do KOS (relido).")
        : L($"{ok} of {total} items are back to the KOS state; the others are still different (details in the log).", $"{ok} de {total} itens voltaram ao estado do KOS; os outros continuam diferentes (detalhes no log).");
    public static string KosDeclined(int count) => count == 1 ? L("1 item was left as it is: its risk question was answered no.", "1 item ficou como está: a pergunta de risco dele foi respondida com não.")
        : L($"{count} items were left as they are: their risk questions were answered no.", $"{count} itens ficaram como estão: as perguntas de risco deles foram respondidas com não.");

    // ---------- KOS Doctor ----------
    public static string DoctorButton => L("Repair what Windows Update undid", "Reparar o que o Windows Update desfez");
    public static string DoctorRepair => L("Repair", "Reparar");
    public static string DoctorCancel => L("Cancel", "Cancelar");
    public static string DoctorTitle => L("Repair what Windows Update undid: preview (nothing is changed yet)", "Reparar o que o Windows Update desfez: prévia (nada foi mudado ainda)");
    public static string DoctorTooltip => L("Checks again, then lists only what changed outside the toolbox (Windows Update, sfc, DISM or by hand). Repair puts exactly those back; High-risk entries and Defender items still ask first. Your own toolbox choices are never included.",
        "Verifica de novo e lista só o que mudou fora do Toolbox (Windows Update, sfc, DISM ou à mão). Reparar volta exatamente esses; entradas de alto risco e itens do Defender ainda perguntam antes. Suas próprias escolhas no Toolbox nunca entram.");
    public static string DoctorNothing => L("Nothing to repair: everything outside the toolbox matches the KOS.", "Nada a reparar: tudo fora do Toolbox corresponde ao KOS.");
    public static string DoctorNotFixableHeader => L("Not repaired here", "Não reparados aqui");
    public static string DoctorRepairHeader(int count) => count == 1 ? L("Puts back 1 item", "Volta 1 item") : L($"Puts back {count} items", $"Volta {count} itens");
    public static string DoctorRow(string title, string now, string kos, bool asksFirst) => L($"{title}: {now} → {kos}{(asksFirst ? " (asks first)" : "")}", $"{title}: {now} → {kos}{(asksFirst ? " (pergunta antes)" : "")}");
    public static string DoctorLeft(int toolbox, int other) => L($"Left as they are: {toolbox} changed in the toolbox (your choices) and {other} other {(other == 1 ? "change" : "changes")} in the KOS keys (check them in the list to put them back).",
        $"Ficaram como estão: {toolbox} mudados no Toolbox (suas escolhas) e {other} {(other == 1 ? "outra mudança" : "outras mudanças")} nas chaves do KOS (marque na lista para voltá-las).");

    public static string KosHomeTitle => L("KOS state", "Estado do KOS");
    public static string KosHomeReview => L("Review", "Revisar");
    public static string KosHomeNote => L("Read-only check, run when Windows isn't at the build of the last KOS state check. Review and put them back on that page.",
        "Verificação só de leitura, feita quando o Windows não está na build da última verificação do estado do KOS. Revise e volte os itens naquela página.");
    public static string KosHomeNotice(string? before, string now, int count)
    {
        var items = count == 1 ? L("1 KOS item", "1 item do KOS") : L($"{count} KOS items", $"{count} itens do KOS");
        return before is null ? L($"{items} differ from what the KOS sets (Windows {now}).", $"{items} {(count == 1 ? "está diferente" : "estão diferentes")} do que o KOS define (Windows {now}).")
            : L($"Windows was updated ({before} → {now}): {items} {(count == 1 ? "was" : "were")} put back or changed.",
                $"O Windows foi atualizado ({before} → {now}): {items} {(count == 1 ? "voltou ou mudou" : "voltaram ou mudaram")}.");
    }

    public static string KosDefenderNote => L("Defender and SmartScreen items put back to the KOS state lower this PC's protection: files, downloads and apps are no longer scanned or checked by Windows Security.",
        "Itens do Defender e do SmartScreen voltados ao estado do KOS reduzem a proteção deste PC: arquivos, downloads e aplicativos deixam de ser verificados pela Segurança do Windows.");
    // ---------- Repair Windows (sfc, DISM) ----------
    public static string TabKosCheck => L("Check", "Verificar");
    public static string TabWindowsRepair => L("Repair Windows", "Reparar o Windows");
    public static string KosCheckAgain => L("Check again", "Verificar de novo");
    public static string KosStateBack => L("‹ KOS state", "‹ Estado do KOS");
    public static string RepairIntro => L("Windows' own repair and cleanup tools, one at a time, each with its progress. They need administrator and can take from a few minutes to half an hour. sfc and the component store repair can put back files and settings the KOS removed: check the KOS state afterwards.",
        "As ferramentas de reparo e limpeza do próprio Windows, uma de cada vez, cada uma com o seu progresso. Precisam de administrador e podem levar de alguns minutos a meia hora. O sfc e o reparo do repositório de componentes podem trazer de volta arquivos e configurações que o KOS removeu: verifique o estado do KOS depois.");
    public static string SfcTitle => L("System File Checker", "Verificador de Arquivos do Sistema");
    public static string SfcCommand => "sfc /scannow";
    public static string SfcDescription => L("Checks the protected Windows files and replaces damaged or missing ones from the component store.", "Verifica os arquivos protegidos do Windows e substitui os danificados ou ausentes a partir do repositório de componentes.");
    public static string DismTitle => L("Component store repair", "Reparo do repositório de componentes");
    public static string DismCommand => "DISM /Online /Cleanup-Image /RestoreHealth";
    public static string DismDescription => L("Checks the component store that sfc repairs from and fixes it with clean files from Windows Update. Run it first when sfc can't fix everything.",
        "Verifica o repositório de componentes de onde o sfc repara e o corrige com arquivos limpos do Windows Update. Execute-o primeiro quando o sfc não consegue corrigir tudo.");
    public static string StoreAnalyzeTitle => L("Component store size", "Tamanho do repositório de componentes");
    public static string StoreAnalyzeCommand => "DISM /Online /Cleanup-Image /AnalyzeComponentStore";
    public static string StoreAnalyzeDescription => L("Measures the component store (WinSxS): its real size, what backups and replaced updates take, the last cleanup and whether one is recommended. Changes nothing.",
        "Mede o repositório de componentes (WinSxS): o tamanho real, o espaço de backups e atualizações substituídas, a última limpeza e se uma é recomendada. Não muda nada.");
    public static string StoreCleanupTitle => L("Component store cleanup", "Limpeza do repositório de componentes");
    public static string StoreCleanupCommand => "DISM /Online /Cleanup-Image /StartComponentCleanup";
    public static string StoreCleanupDescription => L("Removes component versions that newer updates replaced. The KOS image was cleaned when it was built; every update installed since leaves the old versions behind.",
        "Remove versões de componentes que atualizações mais novas substituíram. A imagem do KOS foi limpa quando foi criada; cada atualização instalada depois deixa as versões antigas para trás.");
    public static string StoreResetBaseTitle => L("Component store cleanup with ResetBase", "Limpeza do repositório de componentes com ResetBase");
    public static string StoreResetBaseCommand => "DISM /Online /Cleanup-Image /StartComponentCleanup /ResetBase";
    public static string StoreResetBaseDescription => L("Also removes the old versions each installed update keeps, which frees the most space. Afterwards the installed updates can't be uninstalled.",
        "Também remove as versões antigas que cada atualização instalada guarda, o que libera mais espaço. Depois, as atualizações instaladas não podem ser desinstaladas.");
    public static string StoreResetBaseNote => L("ResetBase finished: the updates installed so far can no longer be uninstalled.", "ResetBase terminou: as atualizações instaladas até agora não podem mais ser desinstaladas.");
    public static string RepairRun => L("Run", "Executar");
    public static string RepairStarting => L("Starting…", "Iniciando…");
    public static string RepairCheckNow => L("Check KOS state", "Verificar o estado do KOS");
    public static string RepairRunning(RepairProgress p) => $"{(p.Percent is { } v ? v.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " %" : "…")}{(p.Status is { } s ? " · " + s : "")}";
    public static string RepairFinished(RepairResult r) =>
        r.Error is { } e ? L($"Didn't run: {e}", $"Não foi executado: {e}")
        : r.ExitCode == -1 ? L("Stopped after 4 hours without finishing.", "Parado depois de 4 horas sem terminar.")
        : r.Summary.Count > 0 ? string.Join("\n", r.Summary)
        : L($"Finished (exit code {r.ExitCode}).", $"Terminado (código de saída {r.ExitCode}).");
    public static string RepairNoResult => L("The repair ended without a result: details are in the toolbox log.", "O reparo terminou sem resultado: os detalhes estão no log do Toolbox.");
    public static string DismSourceHint => L("DISM couldn't get clean files: it downloads them through Windows Update, which the KOS turns off. Set Tweaks › System › Windows Update to On or Paused, run DISM again, then set it back.",
        "O DISM não conseguiu arquivos limpos: ele os baixa pelo Windows Update, que o KOS desliga. Coloque Ajustes › Sistema › Windows Update em Ligado ou Pausado, execute o DISM de novo e depois volte a configuração.");
    public static string RepairCheckSuggestion => L("sfc and DISM can put back what the KOS removed: check the KOS state now.", "O sfc e o DISM podem trazer de volta o que o KOS removeu: verifique o estado do KOS agora.");

    public static string KosApplyFailed => L("Applying didn't finish", "A aplicação não terminou");
    public static string KosApplyError(string message) => L($"{KosApplyFailed}: {message}", $"{KosApplyFailed}: {message}");

    // ---------- After a Windows update ----------
    public static string KosStartMenuBoth => L("Windows Start is back next to the renamed one (.exe and .old)", "O Iniciar do Windows voltou ao lado do renomeado (.exe e .old)");
    public static string KosYourChoiceDetail(DateTime at) => L($"Your choice in the toolbox ({at.ToLocalTime():g}); it no longer reads as you left it.", $"Sua escolha no Toolbox ({at.ToLocalTime():g}); a leitura não está mais como você deixou.");
    public static string KosUpdateTitle(KosUpdateSince s)
    {
        var builds = s.From == s.To ? $"Windows {s.To}" : $"Windows {s.From} → {s.To}";
        var added = s.NewUpdates.Count == 0 ? "" : L($", new: {string.Join(", ", s.NewUpdates)}", $", novas: {string.Join(", ", s.NewUpdates)}");
        return L($"Windows was updated since the last good KOS state ({builds}{added}). What differs now:", $"O Windows foi atualizado desde o último estado bom do KOS ({builds}{added}). O que está diferente agora:");
    }
    public static string KosUpdateOther(int count) => count == 0 ? "" : L($"{count} other KOS {(count == 1 ? "item differs" : "items differ")} too: they are in the list below.",
        $"{count} {(count == 1 ? "outro item do KOS também está diferente" : "outros itens do KOS também estão diferentes")}: estão na lista abaixo.");
    public static string KosUpdateNothing => L("Nothing in these groups differs.", "Nada nestes grupos está diferente.");
    public static string KosReapply => L("Reapply", "Reaplicar");
    public static string KosUndoneKindName(KosUndoneKind k) => k switch
    {
        KosUndoneKind.Tweaks => L("Settings", "Ajustes"),
        KosUndoneKind.Services => L("Services", "Serviços"),
        KosUndoneKind.Hvci => L("Memory integrity (HVCI)", "Integridade da memória (HVCI)"),
        KosUndoneKind.RefreshRate => L("Variable refresh rate (DirectX)", "Taxa de atualização variável (DirectX)"),
        KosUndoneKind.KosStart => L("KOS Start (Windows Start renamed to .old)", "KOS Start (Iniciar do Windows renomeado para .old)"),
        KosUndoneKind.Defender => L("Defender (removed by the KOS)", "Defender (removido pelo KOS)"),
        _ => L("Other", "Outros"),
    };
    public static string KosUndoneRow(KosUndoneRow r) => $"{KosUndoneKindName(r.Kind)} · {r.Item.Title}: {r.Item.Current} → {r.Item.Expected}";

    // ---------- Windows Update, Store and winget health ----------
    public static string HealthTitle => L("Windows Update, Microsoft Store and winget", "Windows Update, Microsoft Store e winget");
    public static string HealthIntro => L("Read-only: the services they need, the Store and App Installer packages and winget's command. Nothing is changed or started. Before and after the debloat are the service backups the KOS setup took (Windows.Default.Services, TheKOS.services); the packages weren't recorded then.",
        "Só leitura: os serviços de que precisam, os pacotes da Store e do App Installer e o comando do winget. Nada é mudado nem iniciado. Antes e depois da limpeza são os backups de serviços que a instalação do KOS fez (Windows.Default.Services, TheKOS.services); os pacotes não foram registrados na época.");
    public static string HealthRun => L("Check", "Verificar");
    public static string HealthColName => "Item";
    public static string HealthColBefore => L("Before debloat", "Antes da limpeza");
    public static string HealthColAfter => L("After debloat", "Depois da limpeza");
    public static string HealthColNow => L("Now", "Agora");
    public static string HealthColStatus => L("Status", "Estado");
    public static string HealthOk => "OK";
    public static string HealthProblem => L("Problem", "Problema");
    public static string HealthStore => "Microsoft Store";
    public static string HealthWinget => "winget (App Installer)";
    public static string HealthNotInstalled => L("Not installed", "Não instalado");
    public static string HealthNotRecorded => "—";
    public static string HealthServiceMissing => L("The service isn't installed.", "O serviço não está instalado.");
    public static string HealthServiceDisabled => L("Disabled: it can't start when needed.", "Desativado: não pode iniciar quando necessário.");
    public static string HealthStoreMissing => L("The Store isn't registered for this account.", "A Store não está registrada para esta conta.");
    public static string HealthAppInstallerMissing => L("App Installer (winget) isn't registered for this account.", "O App Installer (winget) não está registrado para esta conta.");
    public static string HealthWingetAliasMissing => L("winget.exe isn't in WindowsApps: turn its app execution alias on in Settings › Apps › Advanced app settings.",
        "O winget.exe não está em WindowsApps: ligue o alias de execução do aplicativo dele em Configurações › Aplicativos › Configurações avançadas de aplicativos.");
    public static string HealthUnreadable => L("Couldn't be read (details in the log).", "Não pôde ser lido (detalhes no log).");
    public static string HealthService(string start, bool? running) => running switch { true => L($"{start}, running", $"{start}, em execução"), false => L($"{start}, stopped", $"{start}, parado"), _ => start };
    public static string HealthPackage(bool? registered) => registered switch { true => L("Registered", "Registrado"), false => L("Not registered", "Não registrado"), _ => L("Unknown", "Desconhecido") };
    public static string HealthWingetNow(bool? appInstaller, bool alias) => L($"{HealthPackage(appInstaller)}, winget.exe {(alias ? "found" : "not found")}", $"{HealthPackage(appInstaller)}, winget.exe {(alias ? "encontrado" : "não encontrado")}");
    public static string HealthOffByWindowsUpdate(string option) => L($"Disabled by Tweaks › System › Windows Update ({(option == "store" ? "Microsoft Store only" : "Off")}), as the KOS sets it.",
        $"Desativado por Ajustes › Sistema › Windows Update ({(option == "store" ? "só Microsoft Store" : "Desativado")}), como o KOS define.");
    public static string HealthStatus(bool ok, string reason) => ok ? HealthOk : $"{HealthProblem}: {reason}";
}
