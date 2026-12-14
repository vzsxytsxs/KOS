namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string ServicesKeyMissing => L(@"HKLM\SYSTEM\CurrentControlSet\Services couldn't be opened.", @"Não foi possível abrir HKLM\SYSTEM\CurrentControlSet\Services.");
    public static string KeyNotOpened => L("the key couldn't be opened", "não foi possível abrir a chave");
    public static string ServiceUnreadable(string name, string message) => L($"Couldn't read service '{name}': {message}", $"Não foi possível ler o serviço '{name}': {message}");
    public static string TooFewServices(int count) => L($"Only {count} service entries were read; an incomplete snapshot was refused.", $"Só {count} entradas de serviço foram lidas; um snapshot incompleto foi recusado.");
    public static string InvalidSnapshotName => L("Use only letters, numbers, dot, underscore and hyphen in the snapshot name.", "Use só letras, números, ponto, sublinhado e hífen no nome do snapshot.");
    public static string SnapshotMissing(string path) => L($"Snapshot not found: {path}", $"Snapshot não encontrado: {path}");
    public static string SnapshotInvalid(string path, string reason) => L($"Invalid snapshot file {path} ({reason}).", $"Arquivo de snapshot inválido {path} ({reason}).");
    public static string SnapshotIncomplete(string path) => L($"Incomplete snapshot: {path} (fewer than 20 services, or the service count doesn't match).", $"Snapshot incompleto: {path} (menos de 20 serviços, ou o número de serviços não confere).");
    public static string SnapshotNewer(string path, int version) => L($"{path} uses format version {version}, which is newer than this toolbox supports.", $"{path} usa a versão de formato {version}, mais nova do que este Toolbox aceita.");
    public static string SnapshotValidationFailed => L("The snapshot file failed validation; nothing was replaced.", "O arquivo de snapshot falhou na validação; nada foi substituído.");
    public static string RegValidationFailed => L("The .reg reference file failed validation; nothing was replaced.", "O arquivo de referência .reg falhou na validação; nada foi substituído.");
    public static string UnexpectedStart(string name) => L($"Unexpected Start value for {name}.", $"Valor Start inesperado para {name}.");
    public static string RestoreNeedsNames => L("Choose a snapshot and at least one service. Nothing is restored by default.", "Escolha um snapshot e pelo menos um serviço. Nada é restaurado por padrão.");
    public static string RestoreFromCurrent => L("You can't restore from the current state.", "Não dá para restaurar a partir do estado atual.");
    public static string InvalidServiceName(string name) => L($"Invalid service name: {name}", $"Nome de serviço inválido: {name}");
    public static string ServiceNotInSnapshot(string name) => L($"The service {name} isn't in the snapshot.", $"O serviço {name} não está no snapshot.");
    public static string ServiceDeleted(string name) => L($"The service {name} no longer exists; deleted services are never recreated.", $"O serviço {name} não existe mais; serviços excluídos nunca são recriados.");
    public static string RestoreSkippedDisplayPolicy => L("Skipped: the snapshot has it Disabled, and without it Windows doesn't save the display configuration (full-screen scaling goes back to aspect ratio).",
        "Pulado: o snapshot o tem Desativado, e sem ele o Windows não salva a configuração de tela (a escala tela cheia volta para proporção).");
    public static string RestoreMismatch(string actual, string expected) => L($"Now {actual}, expected {expected}.", $"Agora {actual}, esperado {expected}.");
    public static string ServiceMissingState => L("Missing (deleted)", "Ausente (excluído)");
}
