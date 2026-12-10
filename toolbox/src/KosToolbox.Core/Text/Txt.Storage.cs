using System.Globalization;

namespace KosToolbox.Core.Text;

/// <summary>Texts for the Storage page (disk usage and cleanup).</summary>
public static partial class Txt
{
    public static string PageStorage => L("Storage", "Armazenamento");
    public static string PageStorageSubtitle => L("What uses your disk space, and junk files you can delete.", "O que ocupa o espaço do disco, e arquivos inúteis que dá para excluir.");
    public static string TabDiskUsage => L("Disk usage", "Uso do disco");
    public static string TabCleanup => L("Cleanup", "Limpeza");

    /// <summary>Human-readable size in base 1024 (like Explorer).</summary>
    public static string Size(long bytes)
    {
        string[] units = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes:N0} bytes" : v.ToString(v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + units[i];
    }

    // ---------- disk usage ----------
    public static string Scan => L("Scan", "Escanear");
    public static string Up => L("Up", "Acima");
    public static string ShowInExplorer => L("Show in Explorer", "Mostrar no Explorador");
    public static string LargestFiles => L("Largest files", "Maiores arquivos");
    public static string Folders => L("Folders", "Pastas");
    public static string ColSize => L("Size", "Tamanho");
    public static string ColFiles => L("Files", "Arquivos");
    public static string ColPath => L("Path", "Caminho");
    public static string DriveOrFolder => L("Drive", "Unidade");
    public static string ChooseFolder => L("Folder…", "Pasta…");
    public static string DiskNote => L("Sizes are file sizes, not size on disk. Junctions, symbolic links and cloud-only files aren't counted. Double-click a folder to open it. Nothing is deleted here.", "Os tamanhos são dos arquivos, não o tamanho em disco. Junções, links simbólicos e arquivos só na nuvem não são contados. Clique duas vezes em uma pasta para abri-la. Nada é excluído aqui.");
    public static string DriveLabel(string name, string label, long free, long total) => L($"{name.TrimEnd('\\')}{(label.Length > 0 ? " · " + label : "")} · {Size(free)} free of {Size(total)}", $"{name.TrimEnd('\\')}{(label.Length > 0 ? " · " + label : "")} · {Size(free)} livres de {Size(total)}");
    public static string Scanning(long files, string folder) => L($"Scanning… {files:N0} files · {folder}", $"Escaneando… {files:N0} arquivos · {folder}");
    public static string ScanDone(long files, long bytes, int skipped, TimeSpan time, bool fromMft = false) =>
        L($"{files:N0} files, {Size(bytes)}, in {time.TotalSeconds:0.0} s{(fromMft ? " (from the file table)" : "")}.", $"{files:N0} arquivos, {Size(bytes)}, em {time.TotalSeconds:0.0} s{(fromMft ? " (da tabela de arquivos)" : "")}.")
        + (skipped > 0 ? fromMft ? L($" {skipped:N0} entries inside links and cloud folders weren't counted.", $" {skipped:N0} entradas dentro de links e pastas na nuvem não foram contadas.")
            : L($" {skipped:N0} folders couldn't be read{(Execution.Elevation.IsAdmin ? "" : " (run as administrator to include them)")}.", $" {skipped:N0} pastas não puderam ser lidas{(Execution.Elevation.IsAdmin ? "" : " (execute como administrador para incluí-las)")}.") : "");
    public static string ScanCancelled => L("Scan cancelled.", "Análise cancelada.");
    public static string MenuShowInExplorer => L("Show in Explorer", "Mostrar no Explorador");
    public static string MenuRecycle => L("Move to Recycle Bin", "Mover para a Lixeira");
    public static string MenuDelete => L("Delete permanently", "Excluir permanentemente");
    public static string StorageDeleteNotAPath => L("that isn't a full path.", "isso não é um caminho completo.");
    public static string StorageDeleteDrive => L("a whole drive isn't deleted from here.", "uma unidade inteira não é excluída daqui.");
    public static string StorageDeleteInsideWindows => L("Windows' own files aren't deleted from here (only the contents of its Temp folder).", "Os arquivos do próprio Windows não são excluídos daqui (só o conteúdo da pasta Temp dele).");
    public static string StorageDeleteCancelled => L("Windows cancelled it (it would have deleted the file for good).", "O Windows cancelou (teria excluído o arquivo para sempre).");
    public static string StorageDeleteSystemItem(string name) => L($"{name} belongs to Windows and isn't deleted from here.", $"{name} pertence ao Windows e não é excluído daqui.");
    public static string StorageDeleteProtected(string name) => L($"{name} (or what it holds) is a folder Windows or the toolbox needs, so it isn't deleted from here.", $"{name} (ou o que ela contém) é uma pasta de que o Windows ou o Toolbox precisa, então não é excluída daqui.");
    public static string MapRecycled(string name, long bytes) => L($"{name} ({Size(bytes)}) moved to the Recycle Bin.", $"{name} ({Size(bytes)}) movido para a Lixeira.");
    public static string MapDeleted(string name, long bytes) => L($"{name} ({Size(bytes)}) deleted for good.", $"{name} ({Size(bytes)}) excluído para sempre.");
    public static string MapDeleteFailed(string name, string message) => L($"{name} wasn't deleted completely: {message} Scan again to see what is left.", $"{name} não foi excluído por completo: {message} Escaneie de novo para ver o que restou.");
    public static string ViewList => L("List", "Lista");
    public static string ViewMap => L("Map", "Mapa");
    public static string TreemapFiles => L("files here", "arquivos aqui");
    public static string MapNote => L("Each rectangle is a folder, as big as its size; inside it, its own biggest folders. Click a folder to open it, right-click to show it in Explorer.", "Cada retângulo é uma pasta, do tamanho que ela ocupa; dentro dele, as maiores pastas dela. Clique em uma pasta para abri-la, clique com o botão direito para mostrá-la no Explorador.");
    public static string ScanFailed(string message) => L($"The scan failed: {message}", $"A análise falhou: {message}");
    public static string FolderSummary(string path, long bytes, long files) => L($"{path} · {Size(bytes)} · {files:N0} files", $"{path} · {Size(bytes)} · {files:N0} arquivos");

    // ---------- cleanup ----------
    public static string CleanupNote => L("Deletes files only in the locations listed for each category. Files in use are skipped and the folders themselves stay. Deleted files don't go to the Recycle Bin. KOS cleanup (Tools › Maintenance) also clears logs and old devices.", "Exclui arquivos só nos locais listados em cada categoria. Arquivos em uso são pulados e as próprias pastas ficam. Arquivos excluídos não vão para a Lixeira. A limpeza do KOS (Ferramentas › Manutenção) também limpa logs e dispositivos antigos.");
    public static string Analyze => L("Analyze", "Analisar");
    public static string CleanSelected => L("Clean selected", "Limpar selecionados");
    public static string CleanupKindsChecked(int n) => n == 1 ? L("1 kind checked", "1 tipo marcado") : L($"{n} kinds checked", $"{n} tipos marcados");
    public static string CleanupNoRecycleBin => L("These files don't go to the Recycle Bin.", "Esses arquivos não vão para a Lixeira.");
    public static string CleanupCanFree(string size) => L($"{size} can be freed", $"{size} podem ser liberados");
    public static string CleanupStateNote => L("What is checked below, measured when you click Analyze. Files in use are skipped.", "O que está marcado abaixo, medido quando você clica em Analisar. Arquivos em uso são pulados.");
    public static string Measuring => L("Measuring…", "Medindo…");
    public static string Cleaning => L("Deleting…", "Excluindo…");
    public static string AdminBadge => L("Administrator", "Administrador");
    public static string SizeNotMeasured => L("Not measured", "Não medido");
    public static string SizeNeedsAdmin => L("Some folders need administrator to read", "Algumas pastas precisam de administrador para ler");
    public static string CleanupNothingSelected => L("Select the categories to clean first.", "Selecione primeiro as categorias a limpar.");
    public static string CleanupSize(long bytes, long files, bool complete) => L($"{Size(bytes)} · {files:N0} files", $"{Size(bytes)} · {files:N0} arquivos") + (complete ? "" : L(" · at least", " · no mínimo"));
    public static string CleanupDone(long freed, long left) =>
        L($"{Size(freed)} freed (measured again after cleaning).", $"{Size(freed)} liberados (medido de novo depois da limpeza).")
        + (left > 0 ? L($" {left:N0} files are still there (in use or protected).", $" {left:N0} arquivos continuam lá (em uso ou protegidos).") : "");
    public static string CleanupFailed(string message) => L($"Cleanup failed: {message}", $"A limpeza falhou: {message}");

    public static string JunkUserTemp => L("Your temporary files", "Seus arquivos temporários");
    public static string JunkUserTempDetail => L("%TEMP%. Files changed in the last hour are kept, since programs may still be using them.", "%TEMP%. Arquivos alterados na última hora são mantidos, pois programas podem ainda estar usando.");
    public static string JunkWindowsTemp => L("Windows temporary files", "Arquivos temporários do Windows");
    public static string JunkWindowsTempDetail => L(@"C:\Windows\Temp. Files changed in the last hour are kept.", @"C:\Windows\Temp. Arquivos alterados na última hora são mantidos.");
    public static string JunkThumbnails => L("Thumbnail cache", "Cache de miniaturas");
    public static string JunkThumbnailsDetail => L("Explorer's picture and video thumbnails (thumbcache_*.db). Files Explorer has open are skipped; thumbnails are rebuilt when needed.", "Miniaturas de imagens e vídeos do Explorador (thumbcache_*.db). Arquivos que o Explorador tem abertos são pulados; as miniaturas são refeitas quando preciso.");
    public static string JunkInetCache => L("Internet cache", "Cache da internet");
    public static string JunkInetCacheDetail => L("INetCache used by Windows components and older apps. Browsers keep their own caches.", "INetCache usado por componentes do Windows e apps antigos. Os navegadores têm os próprios caches.");
    public static string JunkUserCrash => L("Your crash dumps and error reports", "Seus despejos de falha e relatórios de erro");
    public static string JunkUserCrashDetail => L(@"CrashDumps and Windows Error Reporting files in your AppData\Local.", @"Arquivos de CrashDumps e do Relatório de Erros do Windows na sua AppData\Local.");
    public static string JunkSystemCrash => L("System crash dumps and error reports", "Despejos de falha e relatórios de erro do sistema");
    public static string JunkSystemCrashDetail => L("Minidump, MEMORY.DMP, LiveKernelReports and the shared Windows Error Reporting queue and archive. Delete them only if you don't need to investigate a crash.", "Minidump, MEMORY.DMP, LiveKernelReports e a fila e o arquivo compartilhados do Relatório de Erros do Windows. Exclua só se não precisar investigar uma falha.");
    public static string JunkShaderCache => L("Shader caches", "Caches de shader");
    public static string JunkShaderCacheDetail => L("DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first launch afterwards can stutter.", "Caches de shader do DirectX, da NVIDIA e da AMD. Os jogos os refazem, então a primeira abertura depois pode engasgar.");
    public static string JunkWuDownloads => L("Windows Update downloads", "Downloads do Windows Update");
    public static string JunkWuDownloadsDetail => L(@"SoftwareDistribution\Download. Don't clean while updates are installing; Windows downloads again what it still needs.", @"SoftwareDistribution\Download. Não limpe enquanto atualizações estão sendo instaladas; o Windows baixa de novo o que ainda precisar.");
    public static string JunkWindowsLogs => L("Windows logs", "Logs do Windows");
    public static string JunkWindowsLogsDetail => L(@"C:\Windows\Logs: servicing (CBS, DISM), setup, update and other Windows logs. Logs in use are skipped; they only matter for troubleshooting.", @"C:\Windows\Logs: logs de manutenção (CBS, DISM), instalação, atualização e outros do Windows. Logs em uso são pulados; eles só importam para solucionar problemas.");
    public static string JunkDeliveryOptimization => L("Delivery Optimization cache", "Cache da Otimização de Entrega");
    public static string JunkDeliveryOptimizationDetail => L(@"SoftwareDistribution\DeliveryOptimization: update and Store files kept to share with other PCs.", @"SoftwareDistribution\DeliveryOptimization: arquivos de atualizações e da Store guardados para compartilhar com outros PCs.");
    public static string JunkPatchCache => L("Windows Installer patch cache", "Cache de patches do Windows Installer");
    public static string JunkPatchCacheDetail => L(@"C:\Windows\Installer\$PatchCache$: copies kept for removing Office and other MSI updates. Afterwards, removing such an update may ask for the original installer.", @"C:\Windows\Installer\$PatchCache$: cópias guardadas para remover atualizações do Office e outras MSI. Depois, remover uma dessas atualizações pode pedir o instalador original.");
    public static string JunkWindowsOld => L("Previous Windows installation", "Instalação anterior do Windows");
    public static string JunkWindowsOldDetail => L(@"C:\Windows.old, left by a Windows upgrade or reinstall: going back to that version is no longer possible afterwards. Windows' own Disk Cleanup handler (Previous Installations) removes it; a Windows.old that is a link or isn't owned by Windows is refused.", @"C:\Windows.old, deixado por uma atualização ou reinstalação do Windows: depois não dá mais para voltar àquela versão. O manipulador da Limpeza de Disco do próprio Windows (Previous Installations) o remove; um Windows.old que seja um link ou que não pertença ao Windows é recusado.");
    public static string CleanupHandlerMissing(string handler) => L($"Windows' Disk Cleanup handler \"{handler}\" isn't on this installation.", $"O manipulador \"{handler}\" da Limpeza de Disco do Windows não existe nesta instalação.");
    public static string JunkPrefetch => "Prefetch";
    public static string JunkPrefetchDetail => L("Prefetch files (*.pf). Windows recreates them; programs can start a little slower until it does.", "Arquivos de prefetch (*.pf). O Windows os recria; os programas podem abrir um pouco mais devagar até isso acontecer.");
    public static string JunkRecycleBin => L("Recycle Bin", "Lixeira");
    public static string JunkRecycleBinDetail => L("Empties the Recycle Bin on every drive.", "Esvazia a Lixeira em todas as unidades.");
}
