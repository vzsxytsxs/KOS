namespace KosToolbox.Core.Text;

/// <summary>Texts for the Network page (advanced network adapter properties).</summary>
public static partial class Txt
{
    public static string PageNetwork => L("Network", "Network");
    public static string PageNetworkSubtitle => L("Advanced properties of your network adapters.", "Advanced properties of your network adapters.");
    public static string NetworkNote => L("The same properties as Device Manager › adapter › Advanced, described by the adapter's driver. Changes stay pending until Apply; the adapter restarts so the driver reads them, which drops the connection for a few seconds.", "The same properties as Device Manager › adapter › Advanced, described by the adapter's driver. Changes stay pending until Apply; the adapter restarts so the driver reads them, which drops the connection for a few seconds.");
    public static string ShowUnlistedSettings => L("Show settings this driver doesn't list", "Show settings this driver doesn't list");
    public static string NetworkAdapter => L("Adapter", "Adapter");
    public static string ShowVirtualAdapters => L("Show virtual adapters", "Show virtual adapters");
    public static string RestartAdapter => L("Restart the adapter after applying", "Restart the adapter after applying");
    public static string NoAdapters => L("No network adapter found.", "No network adapter found.");
    public static string NoProperties => L("This adapter's driver doesn't describe any advanced properties.", "This adapter's driver doesn't describe any advanced properties.");
    public static string DefaultPill => L("Default", "Default");
    public static string DefaultTooltip => L("No value is saved, so the driver uses its default.", "No value is saved, so the driver uses its default.");
    public static string ResetToDefault => L("Use driver default", "Use driver default");
    public static string NicNoInterface => L("No network interface", "No network interface");
    public static string NicDown => L("Not connected", "Not connected");
    public static string NicNotAnOption => L("Choose one of the listed values.", "Choose one of the listed values.");
    public static string NicUp(long bitsPerSecond) => bitsPerSecond >= 1_000_000_000 ? $"Connected · {bitsPerSecond / 1_000_000_000.0:0.#} Gbps" : $"Connected · {bitsPerSecond / 1_000_000} Mbps";
    public static string NicNotANumber(int numberBase) => numberBase == 16 ? "Enter a hexadecimal number." : "Enter a whole number.";
    public static string NicOutOfRange(long? min, long? max) => L($"Enter a value from {min?.ToString() ?? "…"} to {max?.ToString() ?? "…"}.", $"Enter a value from {min?.ToString() ?? "…"} to {max?.ToString() ?? "…"}.");
    public static string LoopbackLargeMtuNote => L("Recommended when BBR2 is enabled: with BBR2, connections to this PC itself (localhost) can stall, as in Steam's web helper. Disabled fixes them (IPv4 and IPv6).", "Recommended when BBR2 is enabled: with BBR2, connections to this PC itself (localhost) can stall, as in Steam's web helper. Disabled fixes them (IPv4 and IPv6).");
    public static string NicNotSupported => L("Not supported by this driver", "Not supported by this driver");
    public static string NicNotSupportedTip => L("This driver doesn't list the setting (drivers built on NetAdapterCx size these rings themselves), so KOS doesn't write it.", "This driver doesn't list the setting (drivers built on NetAdapterCx size these rings themselves), so KOS doesn't write it.");
    public static string NicBuffersMin(int min) => L($"At least {min}: with fewer buffers some adapters drop packets.", $"At least {min}: with fewer buffers some adapters drop packets.");
    public static string NicStep(long step) => L($"The value must go in steps of {step}.", $"The value must go in steps of {step}.");
    public static string NicTextTooLong(int max) => L($"Up to {max} characters, without control characters.", $"Up to {max} characters, without control characters.");
    public static string NicRange(long? min, long? max, long? step) => $"{min}–{max}" + (step is > 1 ? $", steps of {step}" : "");
    public static string NicApplied(int count, bool restarted, bool reboot) =>
        $"{count} value{(count == 1 ? "" : "s")} saved and verified." + (reboot ? " Windows needs a restart to finish." : restarted ? " The adapter was restarted." : " Restart the adapter for them to take effect.");
    public static string NicPending(int count) => count == 1 ? "1 property changed and not applied." : $"{count} properties changed and not applied.";
    public static string NetworkReadFailed(string message) => L($"The network adapters couldn't be read: {message}", $"The network adapters couldn't be read: {message}");
    public static string NetGlobalFailed(string label, string output, int exitCode) => L($"{label}: {(output.Trim().Length > 0 ? output.Trim() : $"netsh exit code {exitCode}")}", $"{label}: {(output.Trim().Length > 0 ? output.Trim() : $"netsh exit code {exitCode}")}");
    public static string NetGlobalNotConfirmed(string label, string written) => L($"{label}: netsh accepted {written}, but the new state could not be read back in this language of Windows, so the change is not confirmed.", $"{label}: netsh accepted {written}, but the new state could not be read back in this language of Windows, so the change is not confirmed.");
    public static string NetGlobalStillReports(string label, string reported, string written) => L($"{label}: Windows still reports {reported} after setting {written}.", $"{label}: Windows still reports {reported} after setting {written}.");
}
