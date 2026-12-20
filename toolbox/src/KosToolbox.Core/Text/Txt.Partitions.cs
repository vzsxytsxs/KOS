namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Partitions page (partitioner v1 and Windows install) ----------
    public static string PagePartitions => L("Partitions", "Partições");
    public static string PagePartitionsSubtitle => L("Disks and partitions through Windows' own storage API: create, delete, format, shrink, extend, letter, label, MBR/GPT and EFI partition; install Windows to a partition or prepare a USB stick. Every change waits in a pending list with its plan; Apply runs the list in order once you type each disk.", "Discos e partições pela API de armazenamento do próprio Windows: criar, excluir, formatar, diminuir, estender, letra, rótulo, MBR/GPT e partição EFI; instalar o Windows numa partição ou preparar um pendrive. Cada mudança espera numa lista de pendentes com o seu plano; Aplicar roda a lista em ordem depois que você digita cada disco.");
    public static string PartsDisks => L("Disks", "Discos");
    public static string PartsInstall => L("Install Windows", "Instalar o Windows");
    public static string PartsReading => L("Reading the disks…", "Lendo os discos…");
    public static string PartsApplying => L("Applying the change…", "Aplicando a mudança…");
    public static string PartsInstalling => L("Installing… (applying an image takes several minutes)", "Instalando… (aplicar uma imagem leva vários minutos)");
    public static string PartsNoPartitions => L("No partitions: the disk is empty or not initialized.", "Nenhuma partição: o disco está vazio ou não inicializado.");
    public static string PartsFree => L("free", "livre");
    public static string PartsWindowsTag => "Windows";
    public static string PartsDiskTitle(int n, string name) => L($"Disk {n} · {name}", $"Disco {n} · {name}");
    public static string PartsIsoFilter => "ISO (*.iso)|*.iso";
    public static string PartsImageFilter => L("Windows image (*.wim;*.esd)|*.wim;*.esd", "Imagem do Windows (*.wim;*.esd)|*.wim;*.esd");
    public static string PartsAdvanced => L("Advanced mode: allow changes on the disk Windows runs from", "Modo avançado: permitir mudanças no disco de onde o Windows roda");
    public static string PartsAdvancedTooltip => L("Without it, the disk Windows runs from is never changed. Even with it, the partitions Windows runs from can't be deleted, formatted or cleared.", "Sem ele, o disco de onde o Windows roda nunca é mudado. Mesmo com ele, as partições de onde o Windows roda não podem ser excluídas, formatadas nem limpas.");
    public static string PartsSizeGb => L("Size (GB, empty = all free space)", "Tamanho (GB, vazio = todo o espaço livre)");
    public static string PartsNewSizeGb => L("New size (GB)", "Novo tamanho (GB)");
    public static string PartsFileSystem => L("File system", "Sistema de arquivos");
    public static string PartsLabel => L("Label", "Rótulo");
    public static string PartsLetter => L("Letter", "Letra");
    public static string PartsStyle => L("Partition style", "Estilo de partição");
    public static string PartsAutoLetter => L("Free letter", "Letra livre");
    public static string PartsNoLetter => L("None", "Nenhuma");
    public static string PartsShowPlan => L("Show plan", "Mostrar plano");
    public static string PartsApply => L("Apply", "Aplicar");
    public static string PartsPlanTitle => L("Plan (nothing is changed yet)", "Plano (nada foi mudado ainda)");
    public static string PartsTypeToConfirm(string text) => L($"Type {text} to confirm", $"Digite {text} para confirmar");
    public static string PartsSelectDisk => L("Select a disk.", "Selecione um disco.");
    public static string PartsSelectPartition => L("Select a partition of the disk first.", "Selecione uma partição do disco primeiro.");
    public static string PartsBadSize => L("Type the size in GB, for example 100 or 250.5.", "Digite o tamanho em GB, por exemplo 100 ou 250.5.");
    public static string PartsChanged => L("Done: the disks were read again.", "Pronto: os discos foram lidos de novo.");
    public static string PartsFailed(string why) => L($"Not changed: {why}", $"Não mudado: {why}");
    public static string PartsNoResult(string folder) => L($"The elevated process wrote no result: see its log in {folder}.", $"O processo de administrador não gravou resultado: veja o log dele em {folder}.");
    public static string PartsResizeHint => L("Shrink frees space at the end of the partition; extend uses the free space right after it.", "Diminuir libera espaço no fim da partição; estender usa o espaço livre logo depois dela.");

    public static (string Key, string Label)[] PartsOps =>
    [
        ("Create", L("Create a partition", "Criar uma partição")), ("CreateEsp", L("Create an EFI system partition", "Criar uma partição de sistema EFI")), ("Delete", L("Delete the partition", "Excluir a partição")), ("Format", L("Format the partition", "Formatar a partição")),
        ("Resize", L("Shrink or extend the partition", "Diminuir ou estender a partição")), ("SetLetter", L("Change the letter", "Mudar a letra")), ("SetLabel", L("Rename (label)", "Renomear (rótulo)")),
        ("Initialize", L("Initialize the disk", "Inicializar o disco")), ("ConvertStyle", L("Convert the empty disk (MBR ↔ GPT)", "Converter o disco vazio (MBR ↔ GPT)")), ("Clear", L("Clear the disk (every partition)", "Limpar o disco (todas as partições)")),
    ];

    /// <summary>The same operations as <see cref="PartsOps"/>, in the same order: the button beside what the operation acts on (a partition, the free space, the disk).</summary>
    public static (string Key, string Label)[] PartsOpsShort =>
    [
        ("Create", L("Create a partition", "Criar uma partição")), ("CreateEsp", L("Create an EFI partition", "Criar uma partição EFI")), ("Delete", L("Delete", "Excluir")), ("Format", L("Format", "Formatar")),
        ("Resize", L("Shrink or extend", "Diminuir ou estender")), ("SetLetter", L("Change the letter", "Mudar a letra")), ("SetLabel", L("Rename", "Renomear")),
        ("Initialize", L("Initialize", "Inicializar")), ("ConvertStyle", L("Convert (MBR ↔ GPT)", "Converter (MBR ↔ GPT)")), ("Clear", L("Clear the disk", "Limpar o disco")),
    ];
    public static string PartsFreeSpace => L("Free space", "Espaço livre");
    public static string PartsLargestFree(string size) => L($"Largest free block of the disk: {size}", $"Maior bloco livre do disco: {size}");
    public static string PartsCreateWhere => L("Windows chooses which free block of the disk the new partition goes in: it may not be the one clicked on the map. With no size typed, it is the largest one.", "O Windows escolhe em qual bloco livre do disco a nova partição fica: pode não ser o que foi clicado no mapa. Sem tamanho digitado, é o maior.");
    public static string PartsPickHint => L("Click a partition or the free space to see what can be done to it.", "Clique numa partição ou no espaço livre para ver o que dá para fazer.");
    public static string PartsMap => L("Map of the disk", "Mapa do disco");

    public static string InstallFrom => L("From install.wim, install.esd or an ISO", "De um install.wim, install.esd ou uma ISO");
    public static string InstallTargetIs(string partition) => L($"Windows goes to the selected partition: {partition}", $"O Windows vai para a partição selecionada: {partition}");
    public static string InstallTo => L("Install to", "Instalar em");
    public static string InstallToPartition => L("A partition (DISM + boot files)", "Uma partição (DISM + arquivos de boot)");
    public static string InstallToUsb => L("A USB stick", "Um pendrive");
    public static string InstallImage => L("Image (install.wim or install.esd)", "Imagem (install.wim ou install.esd)");
    public static string InstallIso => L("ISO to copy (optional)", "ISO para copiar (opcional)");
    public static string InstallIndex => L("Edition (index)", "Edição (índice)");
    public static string InstallBoot => L("Boot partition", "Partição de boot");
    public static string InstallBrowse => L("Browse…", "Procurar…");
    public static string InstallRestart => L("Restart now", "Reiniciar agora");
    public static string PartsStorageOff => L("Windows' storage API lists no disk while the Storage Spaces driver (spaceport) is turned off, and KOS turns it off. Turn it on and restart to manage disks here (Services › Storage can turn it off again).", "A API de armazenamento do Windows não lista nenhum disco enquanto o driver de Espaços de Armazenamento (spaceport) está desligado, e o KOS o desliga. Ligue-o e reinicie para gerenciar discos aqui (Serviços › Armazenamento pode desligá-lo de novo).");
    public static string PartsStorageTurnOn => L("Turn on the Storage Spaces driver", "Ligar o driver de Espaços de Armazenamento");
    public static string PartsStorageOn => L("The Storage Spaces driver starts at the next restart: restart, then come back to this page.", "O driver de Espaços de Armazenamento inicia no próximo reinício: reinicie e depois volte a esta página.");
    public static string PartsStorageNotOn => L("The Storage Spaces driver wasn't turned on: see Services › Storage.", "O driver de Espaços de Armazenamento não foi ligado: veja Serviços › Armazenamento.");
    public static string BuilderReadDisks => L("Read disks", "Ler discos");
    public static string BuilderPartitionsNote => L("Prepare a disk, apply the built image's install.wim/esd to a partition, or copy the ISO to a USB stick. The disks are read only when you ask.", "Prepare um disco, aplique o install.wim/esd da imagem criada numa partição, ou copie a ISO para um pendrive. Os discos só são lidos quando você pede.");
    public static string InstallDone => L("Windows was applied and bcdboot wrote its boot files to the chosen boot partition (the default doesn't change). On a disk of its own, start it from the firmware's boot menu by choosing that disk; whether the firmware also lists a named entry depends on the firmware.", "O Windows foi aplicado e o bcdboot gravou os arquivos de boot na partição de boot escolhida (o padrão não muda). Num disco próprio, inicie-o pelo menu de boot do firmware escolhendo esse disco; se o firmware também lista uma entrada com nome depende do firmware.");
    public static string UsbDone => L("The USB stick is ready.", "O pendrive está pronto.");
    // ---------- The table, the map, the actions beside the selection and the pending list ----------
    public static string PartsColDevice => L("Device", "Dispositivo");
    public static string PartsColFileSystem => L("File system", "Sist. de arquivos");
    public static string PartsColUsed => L("Used", "Usado");
    public static string PartsColCapacity => L("Capacity", "Capacidade");
    public static string PartsColInfo => L("Information", "Informação");
    public static string PartsTable => L("Disks and partitions", "Discos e partições");
    public static string PartsDiskShort(int n) => L($"Disk {n}", $"Disco {n}");
    public static string PartsUnallocated => L("Unallocated", "Não alocado");
    public static string PartsInfoEsp => L("EFI system partition", "Partição de sistema EFI");
    public static string PartsInfoReserved => L("Reserved", "Reservada");
    public static string PartsInfoRecovery => L("Recovery", "Recuperação");
    public static string PartsInfoData => L("Data", "Dados");
    public static string PartsInfoSystem => L("System", "Sistema");
    public static string PartsInfoBoot => L("Boot", "Inicialização");
    public static string PartsInfoActive => L("Active", "Ativa");
    public static string PartsAlmostFull => L("almost full", "quase cheia");
    public static string PartsInfoPending => L("pending", "pendente");
    public static string PartsUsedOf(string used, string size) => L($"{used} used of {size}", $"{used} usados de {size}");
    public static string PartsActions => L("Actions", "Ações");
    public static string PartsPickAction => L("Select a disk, a partition or unallocated space in the table or on the map to see what can be done to it.", "Selecione um disco, uma partição ou um espaço não alocado na tabela ou no mapa para ver o que dá para fazer.");
    public static string PartsAddPending => L("Add to pending", "Adicionar aos pendentes");
    public static string PartsCancel => L("Cancel", "Cancelar");
    public static string PartsPendingHeader => L("Pending changes", "Mudanças pendentes");
    public static string PartsNoPending => L("Nothing pending. An action adds a line here; nothing changes on a disk until Apply.", "Nada pendente. Uma ação adiciona uma linha aqui; nada muda num disco antes de Aplicar.");
    public static string PartsPendingShown => L("The table and the map show the disks as they will be after the pending changes.", "A tabela e o mapa mostram os discos como vão ficar depois das mudanças pendentes.");
    public static string PartsUndo => L("Undo", "Desfazer");
    public static string PartsUndoTip => L("Remove the last pending change", "Remover a última mudança pendente");
    public static string PartsHidePlan => L("Hide plan", "Ocultar plano");
    public static string PartsTypeEachDisk => L("Apply needs each disk typed:", "Aplicar precisa de cada disco digitado:");
    public static string PartsPendingOnDisk(string what, int disk) => L($"{what} (disk {disk})", $"{what} (disco {disk})");
    public static string PartsPendingOnPartition(string what, int disk, int partition) => L($"{what} (disk {disk}, partition {partition})", $"{what} (disco {disk}, partição {partition})");
    public static string PartsAllFree => L("all free space", "todo o espaço livre");
    public static string PartsNoSuchDisk(int disk) => L($"There is no disk {disk}.", $"Não há disco {disk}.");
    public static string PartsPendingAfterStyle(int disk) => L($"A pending change initializes or converts disk {disk}, and Windows may add its own reserved partition when it does: apply it first, then change the disk.",
        $"Uma mudança pendente inicializa ou converte o disco {disk}, e o Windows pode criar uma partição reservada dele ao fazer isso: aplique-a primeiro e depois mude o disco.");
    public static string PartsRefusePlanned => L("A pending change creates this partition: apply it first, then change the new partition.", "Uma mudança pendente cria esta partição: aplique-a primeiro e depois mude a nova partição.");
    public static string PartsPendingNotThatDisk(int disk) => L($"Disk {disk} is no longer the disk this change was planned for.", $"O disco {disk} não é mais o disco para o qual esta mudança foi planejada.");
    public static string PartsPendingDiskChanged(int disk) => L($"Disk {disk} isn't as the plan expected it at this step: read the disks again and add the change again.", $"O disco {disk} não está como o plano esperava neste passo: leia os discos de novo e adicione a mudança de novo.");
    public static string PartsPendingTargetGone => L("The partition isn't where the plan put it any more.", "A partição não está mais onde o plano a colocou.");
    public static string PartsApplyingStep(int step, int count, string title) => L($"Applying {step} of {count}: {title}…", $"Aplicando {step} de {count}: {title}…");
    public static string PartsRunDone(int count) => L(count == 1 ? "The change was applied; the disks were read again." : $"All {count} changes were applied; the disks were read again.", count == 1 ? "A mudança foi aplicada; os discos foram lidos de novo." : $"As {count} mudanças foram aplicadas; os discos foram lidos de novo.");
    public static string PartsRunStopped(string failed, string why, string done, string notRun) => L($"Stopped at “{failed}”: {why} Applied before it: {done}. Not run: {notRun}.", $"Parou em “{failed}”: {why} Aplicadas antes: {done}. Não rodaram: {notRun}.");
    public static string PartsNone => L("none", "nenhuma");
    public static string PartsInstallPendingFirst => L("Apply or discard the pending changes first: Install Windows works on the disks as they are.", "Aplique ou descarte as mudanças pendentes primeiro: Instalar o Windows trabalha com os discos como estão.");
    public static string PartsPendingDropped => L("The disks changed since the pending changes were added: the list was emptied.", "Os discos mudaram desde que as mudanças pendentes foram adicionadas: a lista foi esvaziada.");

    public static string InstallLimits => L("Limits: BitLocker volumes are refused (decrypt first); Secure Boot needs the image's own signed boot files (bcdboot copies them); the EFI system partition needs about 100 MB free per Windows; a USB stick is FAT32 (up to 32 GB used, install.wim over 4 GB is split).", "Limites: volumes com BitLocker são recusados (descriptografe antes); o Secure Boot precisa dos arquivos de boot assinados da própria imagem (o bcdboot os copia); a partição de sistema EFI precisa de cerca de 100 MB livres por Windows; um pendrive fica em FAT32 (até 32 GB usados, install.wim acima de 4 GB é dividido).");
}
