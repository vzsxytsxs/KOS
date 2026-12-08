namespace KosToolbox.Core.Text;

/// <summary>Texts for the NVIDIA driver settings card (Profile Inspector) on the GPU page.</summary>
public static partial class Txt
{
    public static string NvSettingsNote => L("Global and per-game driver profiles (frame rate limit, low latency mode, texture filtering, V-Sync, power management and the rest), in NVIDIA Profile Inspector from the KOS tools folder. It asks for administrator rights; changes apply to games started afterwards.", "Perfis do driver globais e por jogo (limite de taxa de quadros, modo de baixa latência, filtragem de texturas, V-Sync, gerenciamento de energia e o resto), no NVIDIA Profile Inspector da pasta de ferramentas do KOS. Ele pede direitos de administrador; as mudanças valem para jogos iniciados depois.");
    public static string OpenHiddenSettings => L("Show hidden settings", "Mostrar configurações ocultas");
    public static string ImportNip => L("Import profile (.nip)…", "Importar perfil (.nip)…");
    public static string NipFilter => L("NVIDIA Profile Inspector profiles (*.nip)|*.nip", "Perfis do NVIDIA Profile Inspector (*.nip)|*.nip");
    public static string NipInvalid => L("Choose a .nip file exported by NVIDIA Profile Inspector.", "Escolha um arquivo .nip exportado pelo NVIDIA Profile Inspector.");
    public static string ImportNipTitle => L("Import NVIDIA profile", "Importar perfil NVIDIA");
    public static string ProfileInspectorMissing(string path) => L($"NVIDIA Profile Inspector wasn't found at {path}.", $"O NVIDIA Profile Inspector não foi encontrado em {path}.");
}
