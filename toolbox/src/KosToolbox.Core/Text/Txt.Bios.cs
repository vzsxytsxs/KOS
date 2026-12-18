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
    public static string BiosRecommendedNewerRyzen => L("Ryzen 7000 and newer lose boost and performance with C-states off, so Auto is recommended here.", "Ryzen 7000 e mais novos perdem boost e desempenho com os C-states desligados, então Auto é o recomendado aqui.");
    public static string BiosRecommendedMarked(int n) => L($"{n} recommended setting{(n == 1 ? "" : "s")} marked. Review {(n == 1 ? "it" : "them")} and press Apply.", $"{n} {(n == 1 ? "configuração recomendada marcada" : "configurações recomendadas marcadas")}. Revise-{(n == 1 ? "a" : "as")} e pressione Aplicar.");
    /// <summary>"Recommended for Intel: 87 settings found in this BIOS, 12 differ (3 optional)."</summary>
    public static string BiosRecommendedStatus(string processor, int found, int differ, int optional) => L($"Recommended for {processor}: {found} setting{(found == 1 ? "" : "s")} found in this BIOS, {differ} differ{(optional == 0 ? "" : $" ({optional} optional, not marked by the button)")}.", $"Recomendado para {processor}: {found} {(found == 1 ? "configuração encontrada" : "configurações encontradas")} nesta BIOS, {differ} {(differ == 1 ? "difere" : "diferem")}{(optional == 0 ? "" : $" ({optional} {(optional == 1 ? "opcional, que o botão não marca" : "opcionais, que o botão não marca")})")}.");
    public static string BiosRecommendedNone => L("No recommended list for this processor.", "Nenhuma lista recomendada para este processador.");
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
