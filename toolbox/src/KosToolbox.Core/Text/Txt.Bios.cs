using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- BIOS page (AMI SCEWIN) ----------
    public static string PageBios => "BIOS";
    public static string PageBiosSubtitle => L("Read the BIOS (UEFI) settings with AMI SCEWIN, change them, and keep the previous settings as a backup at every change.", "Leia as configurações da BIOS (UEFI) com o AMI SCEWIN, mude-as e guarde as anteriores como backup a cada mudança.");
    public static string BiosTabSettings => L("Settings", "Configurações");
    public static string BiosTabBackups => "Backups";
    public static string BiosRead => L("Read BIOS", "Ler BIOS");
    public static string BiosOpenTools => L("Open tools folder", "Abrir pasta tools");
    public static string BiosFilter => L("Filter settings", "Filtrar configurações");
    public static string BiosReadTooltip => L("Runs SCEWIN (administrator) and saves every BIOS setting to nvram.txt. Nothing is written to the BIOS.", "Executa o SCEWIN (administrador) e salva todas as configurações da BIOS em nvram.txt. Nada é gravado na BIOS.");
    public static string BiosReading => L("Reading the BIOS with SCEWIN…", "Lendo a BIOS com o SCEWIN…");
    public static string BiosWriting => L("Writing to the BIOS with SCEWIN…", "Gravando na BIOS com o SCEWIN…");
    public static string BiosReadDone(int count) => L($"BIOS read: {count} settings saved to nvram.txt.", $"BIOS lida: {count} configurações salvas em nvram.txt.");
    public static string BiosNotRead => L("The BIOS hasn't been read yet. Read BIOS saves all its settings to nvram.txt; SCEWIN needs administrator rights.", "A BIOS ainda não foi lida. Ler BIOS salva todas as configurações dela em nvram.txt; o SCEWIN precisa de direitos de administrador.");
    public static string BiosStatus(DateTime at, int count, string? crc, string? version) => L($"Read {at:g} · {count} settings · HIICrc32 {crc ?? "?"}{(version is null ? "" : $" · SCEWIN {version}")}", $"Lida em {at:g} · {count} configurações · HIICrc32 {crc ?? "?"}{(version is null ? "" : $" · SCEWIN {version}")}");
    public static string BiosFewSettings(int count) =>
        L($"SCEWIN found only {count} settings: this BIOS doesn't make the others available to Windows. On some ASUS and ASRock boards, " +
        "turning on Publish HII Resources or turning off Password protection of Runtime Variables in the BIOS makes them available.",
        $"O SCEWIN encontrou só {count} configurações: esta BIOS não disponibiliza as outras para o Windows. Em algumas placas ASUS e ASRock, " +
        "ligar Publish HII Resources ou desligar Password protection of Runtime Variables na BIOS as disponibiliza.");
    public static string BiosChipNotDefault(int n) => L($"Different from BIOS default {n}", $"Diferente do padrão da BIOS {n}");
    public static string BiosChipPending(int n) => L($"Pending {n}", $"Pendentes {n}");
    public static string BiosChipNotRecommended(int n) => L($"Not at recommended {n}", $"Fora do recomendado {n}");
    public static string BiosNotReadTitle => L("The BIOS hasn't been read yet", "A BIOS ainda não foi lida");
    public static string BiosNotAtRecommended(int n) => n == 1 ? L("1 setting is not at the recommended value", "1 configuração está fora do valor recomendado")
        : L($"{n} settings are not at the recommended value", $"{n} configurações estão fora do valor recomendado");
    public static string BiosAllRecommended => L("Every recommended setting is in effect", "Todas as configurações recomendadas estão em vigor");
    public static string BiosNoMatches => L("No settings match the filter. Clear it to see every setting.", "Nenhuma configuração corresponde ao filtro. Limpe para ver todas.");
    public static string BiosCount(int shown, int total) => shown == total ? L($"{total} settings", $"{total} configurações") : L($"{shown} of {total} settings", $"{shown} de {total} configurações");
    public static string BiosPending(int n, int invalid) => string.Join(" · ", new[]
    {
        n == 0 ? null : n == 1 ? L("1 pending change", "1 mudança pendente") : L($"{n} pending changes", $"{n} mudanças pendentes"),
        invalid == 0 ? null : invalid == 1 ? L("1 invalid value (fix or discard it to apply)", "1 valor inválido (corrija ou descarte para aplicar)") : L($"{invalid} invalid values (fix or discard them to apply)", $"{invalid} valores inválidos (corrija ou descarte para aplicar)"),
    }.Where(s => s is not null));
    public static string BiosApplyNote => L("The toolbox saves a backup, writes, and reads the BIOS again to confirm. Takes effect after a restart.", "O Toolbox salva um backup, grava e lê a BIOS de novo para confirmar. Vale depois de reiniciar.");
    public static string BiosDefault(string value) => L($"Default: {value}", $"Padrão: {value}");
    public static string BiosWas(string value) => L($"Was: {value}", $"Era: {value}");
    public static string BiosNotSet => L("Not set", "Não definido");
    public static string BiosDiscardSetting => L("Discard this change", "Descartar esta mudança");
    public static string BiosNumberHint(int bytes) => L($"Whole number ({bytes} byte{(bytes == 1 ? "" : "s")}). The BIOS checks its own limits when it's written.", $"Número inteiro ({bytes} byte{(bytes == 1 ? "" : "s")}). A BIOS confere os próprios limites quando é gravada.");
    public static string BiosReadOnlyHint => L("Shown only: the toolbox doesn't change this kind of setting.", "Só exibido: o Toolbox não muda este tipo de configuração.");
    public static string BiosPendingName => L("BIOS settings", "Configurações da BIOS");

    // recommended values
    public static string BiosRecommended => L("Mark the recommended values", "Marcar os valores recomendados");
    public static string BiosRecommendedTooltip => L("Marks the KOS recommended value on every setting of this BIOS that has one, except the optional ones. Nothing is written before Apply.", "Marca o valor recomendado pelo KOS em toda configuração desta BIOS que tenha um, exceto as opcionais. Nada é gravado antes de Aplicar.");
    public static string BiosRecommendedUse => L("KOS recommended value: click to use it.", "Valor recomendado pelo KOS: clique para usar.");
    public static string BiosRecommendedAlready => L("Everything is already at the recommended values.", "Tudo já está nos valores recomendados.");
    public static string BiosRecommendedOptional => L("Optional, so Recommended leaves it out.", "Opcional, então Recomendado a deixa de fora.");
    public static string BiosRecommendedMarked(int n) => L($"{n} recommended setting{(n == 1 ? "" : "s")} marked. Review {(n == 1 ? "it" : "them")} and press Apply.", $"{n} {(n == 1 ? "configuração recomendada marcada" : "configurações recomendadas marcadas")}. Revise-{(n == 1 ? "a" : "as")} e pressione Aplicar.");
    /// <summary>"Recommended for: Intel, no E-cores. Windows reports 6 cores… 87 settings found in this BIOS, 12 differ (3 optional)."</summary>
    public static string BiosRecommendedStatus(string processor, string why, int found, int differ, int optional) => L($"Recommended for: {processor}. {why} {found} setting{(found == 1 ? "" : "s")} found in this BIOS, {differ} differ{(optional == 0 ? "" : $" ({optional} optional, not marked by the button)")}.", $"Recomendado para: {processor}. {why} {found} {(found == 1 ? "configuração encontrada" : "configurações encontradas")} nesta BIOS, {differ} {(differ == 1 ? "difere" : "diferem")}{(optional == 0 ? "" : $" ({optional} {(optional == 1 ? "opcional, que o botão não marca" : "opcionais, que o botão não marca")})")}.");
    public static string BiosRecommendedNone => L("No recommended list for this processor.", "Nenhuma lista recomendada para este processador.");

    /// <summary>What KOS recognized the processor as (<see cref="CpuType.Kind"/>).</summary>
    public static string CpuTypeName(CpuType cpu) => cpu.Kind switch
    {
        CpuKind.IntelNoECores => L("Intel, no E-cores", "Intel, sem E-cores"),
        CpuKind.IntelHybrid => L("Intel with E-cores", "Intel com E-cores"),
        CpuKind.Ryzen => "AMD Ryzen" + (cpu.Ccds > 1 ? $", {cpu.Ccds} CCDs" : "") + (cpu.VCache ? ", 3D V-Cache" : ""),
        _ => (cpu.IsIntel ? "Intel" : cpu.IsAmd ? "AMD" : L("Processor", "Processador")) + L(", type not recognized", ", tipo não reconhecido"),
    };
    /// <summary>What was read that makes it that type.</summary>
    public static string CpuTypeWhy(CpuType cpu) => cpu.Kind switch
    {
        CpuKind.IntelNoECores => L($"Windows reports {cpu.PCores} cores, all of the same type, with {(cpu.Smt ? "two threads" : "one thread")} each.", $"O Windows informa {cpu.PCores} núcleos, todos do mesmo tipo, com {(cpu.Smt ? "duas threads" : "uma thread")} cada."),
        CpuKind.IntelHybrid => L($"Windows reports {cpu.PCores} P-cores and {cpu.ECores} E-cores.", $"O Windows informa {cpu.PCores} P-cores e {cpu.ECores} E-cores."),
        CpuKind.Ryzen => L($"The processor identifies itself as Zen {cpu.Zen}{(cpu.PCores > 0 ? $", and Windows reports {cpu.PCores} cores" : "")}.", $"O processador se identifica como Zen {cpu.Zen}{(cpu.PCores > 0 ? $", e o Windows informa {cpu.PCores} núcleos" : "")}."),
        _ => L("KOS couldn't tell its type, so the power settings are left on.", "O KOS não conseguiu identificar o tipo, então os ajustes de energia ficam ligados."),
    };

    /// <summary>Why this type of processor gets the recommended value; <paramref name="key"/> is the "@key" of the table (BiosRecommended.Data.cs).</summary>
    public static string BiosWhy(string key, CpuKind kind, bool antiCheatOn)
    {
        var off = kind == CpuKind.IntelNoECores;
        var lead = off ? L("Off for an Intel without E-cores.", "Desligado para um Intel sem E-cores.") : kind == CpuKind.Unknown ? L("Left on, because KOS couldn't tell this processor's type.", "Fica ligado, porque o KOS não conseguiu identificar o tipo deste processador.")
            : L("Left on for this processor.", "Fica ligado neste processador.");
        var idle = key == "eist" ? L("Turning it off keeps the cores from slowing down when they have little to do", "Desligar impede que os núcleos baixem o clock quando têm pouco a fazer")
            : L("Turning it off keeps the cores awake", "Desligar deixa os núcleos acordados");
        idle += L(" and can lower latency, but it uses more power, runs hotter and can lower the boost when only a few cores work, so it is recommended only on Intel without E-cores.",
            " e pode baixar a latência, mas gasta e esquenta mais e pode baixar o boost quando só poucos núcleos trabalham; por isso só é recomendado nos Intel sem E-cores.");
        return key switch
        {
            "cstates" => $"{lead} {idle} " + L($"KOS Governor's gamemode has an option, {GmCStatesName}, that does this only while you play and puts it back afterwards.", $"O gamemode do KOS Governor tem uma opção, {GmCStatesName}, que faz isso só durante o jogo e desfaz depois."),
            "eist" => $"{lead} {idle} " + L("What it changes depends on the board. The KOS power plan already keeps the processor's minimum at 100 % when plugged in.", "O que muda depende da placa. O plano de energia do KOS já deixa o mínimo do processador em 100% na tomada."),
            "tvb" => off ? L("Off, as KOS has always recommended for an Intel without E-cores.", "Desligado, como o KOS sempre recomendou para um Intel sem E-cores.") : lead + " " + L("Thermal Velocity Boost raises the clock while the processor is cool; off, that extra clock is lost.", "O Thermal Velocity Boost sobe o clock enquanto o processador está frio; desligado, esse clock a mais se perde."),
            "cppc" => lead + " " + L("CPPC and Preferred Cores tell Windows which cores are the best ones and, with two CCDs, which CCD to use.", "O CPPC e o Preferred Cores dizem ao Windows quais são os melhores núcleos e, com dois CCDs, qual CCD usar."),
            "boost" => lead + " " + L("Off, the processor never goes above its base clock.", "Desligado, o processador nunca passa do clock base."),
            "opcache" => lead + " " + L("The op cache holds instructions already decoded; off, every core works slower.", "O op cache guarda instruções já decodificadas; desligado, todos os núcleos ficam mais lentos."),
            "pstates" => lead + " " + L("This is how Windows asks the processor for more or less clock.", "É por aqui que o Windows pede mais ou menos clock ao processador."),
            "iommu" => antiCheatOn ? L("Kept on because anti-cheat compatibility mode is on: some games with an anti-cheat don't open without it.", "Fica ligado porque o modo de compatibilidade com anticheat está ligado: alguns jogos com anticheat não abrem sem ele.")
                : L("Off because anti-cheat compatibility mode is off. Without it, some games with an anti-cheat may not open, and Windows loses its protection against connected devices that read the memory directly (DMA).", "Desligado porque o modo de compatibilidade com anticheat está desligado. Sem ele, alguns jogos com anticheat podem não abrir, e o Windows perde a proteção contra dispositivos conectados que leem a memória diretamente (DMA)."),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, null),
        };
    }

    // the question before turning VT-d or the IOMMU off
    public static string BiosIommuTitle => L("Turn off VT-d / IOMMU?", "Desligar o VT-d / IOMMU?");
    public static string BiosIommuMessage(IReadOnlyList<string> settings, IReadOnlyList<string> antiCheats) =>
        L($"These settings will be turned off:\n{Bullets(settings)}\n\nWithout them, Windows loses its protection against connected devices that read the memory directly (DMA), and some games with an anti-cheat may not open.", $"Estas configurações serão desligadas:\n{Bullets(settings)}\n\nSem elas, o Windows perde a proteção contra dispositivos conectados que leem a memória diretamente (DMA), e alguns jogos com anticheat podem não abrir.")
        + (antiCheats.Count == 0 ? "" : " " + L($"Installed on this PC: {string.Join(", ", antiCheats)}.", $"Instalado neste PC: {string.Join(", ", antiCheats)}."));
    static string Bullets(IEnumerable<string> items) => string.Join("\n", items.Select(i => "• " + i));
    public static string BiosIommuKeep => L("Keep them on", "Manter ligadas");
    public static string BiosIommuTurnOff => L("Turn off anyway", "Desligar mesmo assim");
    public static string BiosIommuKept => L("They stay as they are. There was nothing else to write.", "Elas ficam como estão. Não havia mais nada para gravar.");
    public static string BiosIommuNotConfirmed(string name) => L($"\"{name}\" would be turned off without your confirmation, so nothing was written.", $"\"{name}\" seria desligada sem a sua confirmação, então nada foi gravado.");
    public static string BiosPendingFirst => L("Apply or discard the pending changes first.", "Aplique ou descarte primeiro as mudanças pendentes.");

    // validation
    public static string BiosNotAnOption(string name) => L($"\"{name}\": the value isn't one of the options of this BIOS.", $"\"{name}\": o valor não é uma das opções desta BIOS.");
    public static string BiosCheckboxValue => L("Use 0 (disabled) or 1 (enabled).", "Use 0 (desativado) ou 1 (ativado).");
    public static string BiosNotANumber => L("Type a whole number.", "Digite um número inteiro.");
    public static string BiosOutOfRange(string min, string max) => L($"Use a number from {min} to {max}.", $"Use um número de {min} a {max}.");
    public static string BiosNotEditable(string name) => L($"\"{name}\" can't be changed here.", $"\"{name}\" não pode ser mudado aqui.");
    public static string BiosQuestionMissing => L("A setting to write doesn't exist in the BIOS anymore. Nothing was written.", "Uma configuração a gravar não existe mais na BIOS. Nada foi gravado.");
    public static string BiosLayoutChanged => L("The BIOS settings layout changed since the last read (another HIICrc32, for example after a BIOS update). Nothing was written; the settings shown now are the current ones.", "O layout das configurações da BIOS mudou desde a última leitura (outro HIICrc32, por exemplo depois de uma atualização da BIOS). Nada foi gravado; as configurações mostradas agora são as atuais.");

    // SCEWIN
    public static string ScewinMissing(string tools) => L($"SCEWIN wasn't found in {tools}. Copy SCEWIN_64.exe, amifldrv64.sys and amigendrv64.sys into a folder there (for example tools\\SCEWIN).", $"O SCEWIN não foi encontrado em {tools}. Copie SCEWIN_64.exe, amifldrv64.sys e amigendrv64.sys para uma pasta lá (por exemplo tools\\SCEWIN).");
    public static string ScewinChoose => L("Choose the file", "Escolher o arquivo");
    public static string ScewinChooseTitle => L("Choose SCEWIN_64.exe (its two drivers must be in the same folder)", "Escolha o SCEWIN_64.exe (os dois drivers dele precisam estar na mesma pasta)");
    public static string ScewinWhere => L("AMI doesn't offer SCEWIN as a public download, so KOS can't download it for you. It usually comes in your motherboard maker's tools package. Choose its SCEWIN_64.exe: it is copied into tools\\SCEWIN with amifldrv64.sys and amigendrv64.sys from the same folder, and each file must be signed by AMI.",
        "A AMI não oferece o SCEWIN como download público, então o KOS não pode baixá-lo para você. Ele costuma vir no pacote de ferramentas do fabricante da placa-mãe. Escolha o SCEWIN_64.exe dele: ele é copiado para tools\\SCEWIN com o amifldrv64.sys e o amigendrv64.sys da mesma pasta, e cada arquivo precisa ser assinado pela AMI.");
    public static string ScewinCopying => L("Copying SCEWIN into the tools folder…", "Copiando o SCEWIN para a pasta tools…");
    public static string ScewinCopied(string folder) => L($"SCEWIN is now in {folder}. You can read the BIOS.", $"O SCEWIN agora está em {folder}. Você já pode ler a BIOS.");
    public static string ScewinAlreadyThere(string path) => L($"SCEWIN is already in the tools folder ({path}); it was left as it is.", $"O SCEWIN já está na pasta tools ({path}); ele foi deixado como está.");
    public static string ScewinFileMissing(string path) => L($"{path} is missing; SCEWIN needs its two drivers in the same folder.", $"{path} está faltando; o SCEWIN precisa dos dois drivers dele na mesma pasta.");
    public static string ScewinIsLink(string path) => L($"{path} is a link to another file, so SCEWIN wasn't run. Copy the real file there.", $"{path} é um link para outro arquivo, então o SCEWIN não foi executado. Copie o arquivo real para lá.");
    public static string ScewinNotSigned(string path) => L($"{path} isn't signed by AMI (American Megatrends), so it wasn't run.", $"{path} não é assinado pela AMI (American Megatrends), então não foi executado.");
    public static string ScewinTimedOut => L("SCEWIN didn't finish in 3 minutes and was stopped.", "O SCEWIN não terminou em 3 minutos e foi interrompido.");
    public static string ScewinFailed(int code, string details) => L($"SCEWIN failed (exit code {code}). {details}", $"O SCEWIN falhou (código de saída {code}). {details}").TrimEnd();
    public static string ScewinInvalidExport => L("SCEWIN didn't write a valid nvram.txt (it has no HIICrc32 line).", "O SCEWIN não gravou um nvram.txt válido (falta a linha HIICrc32).");
    public static string ScewinDriverHint => L("SCEWIN couldn't load its driver. Windows blocks it while Core isolation (memory integrity) or the Vulnerable driver blocklist is on (Tweaks › Security).", "O SCEWIN não conseguiu carregar o driver dele. O Windows o bloqueia enquanto o Isolamento de núcleo (integridade da memória) ou a lista de bloqueio de drivers vulneráveis estiver ligado (Ajustes › Segurança).");
    public static string ScewinNotCompatibleHint => L("SCEWIN only works with AMI Aptio BIOSes, and newer boards need a newer SCEWIN.", "O SCEWIN só funciona com BIOS AMI Aptio, e placas mais novas precisam de um SCEWIN mais novo.");
    public static string BiosNoResult(string logs) => L($"The elevated task didn't report a result. Details are in the log ({logs}).", $"A tarefa de administrador não informou resultado. Os detalhes estão no log ({logs}).");

    // write result
    public static string BiosApplied(int ok, int total, string? backup) =>
        (ok == total ? L($"{total} BIOS setting{(total == 1 ? "" : "s")} written and confirmed by reading the BIOS again. Restart to use {(total == 1 ? "it" : "them")}.",
                $"{total} {(total == 1 ? "configuração da BIOS gravada e confirmada" : "configurações da BIOS gravadas e confirmadas")} lendo a BIOS de novo. Reinicie para {(total == 1 ? "usá-la" : "usá-las")}.")
            : L($"{ok} of {total} BIOS settings written and confirmed. Restart to use them.", $"{ok} de {total} configurações da BIOS gravadas e confirmadas. Reinicie para usá-las."))
        + (backup is null ? "" : L($" Previous settings saved as {backup}.", $" Configurações anteriores salvas como {backup}."));
    public static string BiosNotApplied(IEnumerable<string> names, IEnumerable<string> messages) => L($"Not written: {string.Join(", ", names)}.{(messages.Any() ? " SCEWIN: " + string.Join(" ", messages) : "")}", $"Não gravadas: {string.Join(", ", names)}.{(messages.Any() ? " SCEWIN: " + string.Join(" ", messages) : "")}");
    public static string BiosNothingWritten => L("Nothing was written to the BIOS.", "Nada foi gravado na BIOS.");
    public static string BiosBackupKept(string backup) => L($"The settings from before were saved as {backup}.", $"As configurações de antes foram salvas como {backup}.");

    // backups
    public static string BiosBackupsNote => L("Before every write, the toolbox saves the BIOS settings in use as a backup (an nvram.txt that SCEWIN can import). Choose one to compare it with the last read and restore what you check.", "Antes de cada gravação, o Toolbox salva as configurações da BIOS em uso como backup (um nvram.txt que o SCEWIN pode importar). Escolha um para comparar com a última leitura e restaurar o que marcar.");
    public static string BiosNoBackups => L("No backups yet. The toolbox saves one every time it writes to the BIOS.", "Nenhum backup ainda. O Toolbox salva um toda vez que grava na BIOS.");
    public static string BiosBackupChanged(IReadOnlyList<string> names) =>
        names.Count == 0 ? "" : L($"Before: {string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" (+{names.Count - 3})" : "")}", $"Antes: {string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" (+{names.Count - 3})" : "")}");
    public static string BiosNotBooted => L("Saved after another change, before a restart: the PC hasn't used these settings yet.", "Salvo depois de outra mudança, antes de reiniciar: o PC ainda não usou estas configurações.");
    public static string BiosBackupStats(int diffs, int checkedCount, DateTime? current) => L($"{diffs} difference{(diffs == 1 ? "" : "s")} · {checkedCount} checked{(current is { } at ? $" · current = read {at:g}" : "")}", $"{diffs} {(diffs == 1 ? "diferença" : "diferenças")} · {checkedCount} marcadas{(current is { } atPt ? $" · atual = lida em {atPt:g}" : "")}");
    public static string BiosOtherLayout(string? backup, string? current) => L($"This backup is from another BIOS layout (HIICrc32 {backup ?? "?"}, now {current ?? "?"}), so it can't be restored.", $"Este backup é de outro layout da BIOS (HIICrc32 {backup ?? "?"}, agora {current ?? "?"}), então não pode ser restaurado.");
    public static string BiosCompareNeedsRead => L("Read the BIOS to compare the backups with the current settings.", "Leia a BIOS para comparar os backups com as configurações atuais.");
    public static string ColSetting => L("Setting", "Configuração");
    public static string ColInBackup => L("In backup", "No backup");
    public static string BiosNotInBackup => L("Not in the backup", "Fora do backup");
    public static string BiosNotInBios => L("Not in the BIOS now", "Fora da BIOS agora");
    public static string BiosCantRestoreValue => L("The value in the backup isn't valid for this setting now.", "O valor do backup não é válido para esta configuração agora.");
    public static string BiosRestoreNote => L("Restoring writes the checked settings to the BIOS, the same way as Apply: the current settings become a new backup first. Restart afterwards.", "Restaurar grava as configurações marcadas na BIOS, do mesmo jeito que Aplicar: antes, as configurações atuais viram um backup novo. Reinicie depois.");
    public static string BiosRestoreChecked => L("Restore checked", "Restaurar marcadas");
    public static string BiosSettingsCountFormat => L("{0} settings", "{0} configurações");
}
