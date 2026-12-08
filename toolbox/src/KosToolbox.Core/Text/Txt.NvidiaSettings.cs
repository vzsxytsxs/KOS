namespace KosToolbox.Core.Text;

/// <summary>Texts for the NVIDIA driver settings card (Profile Inspector) on the GPU page.</summary>
public static partial class Txt
{
    public static string NvSettingsNote => L("Global and per-game driver profiles (frame rate limit, low latency mode, texture filtering, V-Sync, power management and the rest), in NVIDIA Profile Inspector from the KOS tools folder. It asks for administrator rights; changes apply to games started afterwards.", "Global and per-game driver profiles (frame rate limit, low latency mode, texture filtering, V-Sync, power management and the rest), in NVIDIA Profile Inspector from the KOS tools folder. It asks for administrator rights; changes apply to games started afterwards.");
    public static string OpenHiddenSettings => L("Show hidden settings", "Show hidden settings");
    public static string ImportNip => L("Import profile (.nip)…", "Import profile (.nip)…");
    public static string NipFilter => L("NVIDIA Profile Inspector profiles (*.nip)|*.nip", "NVIDIA Profile Inspector profiles (*.nip)|*.nip");
    public static string NipInvalid => L("Choose a .nip file exported by NVIDIA Profile Inspector.", "Choose a .nip file exported by NVIDIA Profile Inspector.");
    public static string ImportNipTitle => L("Import NVIDIA profile", "Import NVIDIA profile");
    public static string ProfileInspectorMissing(string path) => L($"NVIDIA Profile Inspector wasn't found at {path}.", $"NVIDIA Profile Inspector wasn't found at {path}.");
}
