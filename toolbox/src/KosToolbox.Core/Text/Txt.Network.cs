namespace KosToolbox.Core.Text;

/// <summary>Texts for the Network page (advanced network adapter properties).</summary>
public static partial class Txt
{
    public static string PageNetwork => L("Network", "Rede");
    public static string PageNetworkSubtitle => L("Advanced properties of your network adapters.", "Propriedades avançadas dos adaptadores de rede.");
    public static string NetworkNote => L("The same properties as Device Manager › adapter › Advanced, described by the adapter's driver. Changes stay pending until Apply; the adapter restarts so the driver reads them, which drops the connection for a few seconds.",
        "As mesmas propriedades de Gerenciador de Dispositivos › adaptador › Avançado, descritas pelo driver do adaptador. As mudanças ficam pendentes até Aplicar; o adaptador reinicia para o driver lê-las, o que derruba a conexão por alguns segundos.");
    public static string ShowUnlistedSettings => L("Show settings this driver doesn't list", "Mostrar configurações que este driver não lista");
    public static string NetworkAdapter => L("Adapter", "Adaptador");
    public static string ShowVirtualAdapters => L("Show virtual adapters", "Mostrar adaptadores virtuais");
    public static string NetRestartNow => L("Restart adapter", "Reiniciar adaptador");
    public static string NetKosRecommends(string value) => L($"KOS recommends {value}", $"O KOS recomenda {value}");
    public static string NetUseRecommended => L("Use the recommended value", "Usar o valor recomendado");
    public static string NetNotRecommended(int n) => L($"{n} not at the recommended value", $"{n} fora do valor recomendado");
    public static string NetApplyNote => L("The connection drops for a few seconds.", "A conexão cai por alguns segundos.");
    public static string NoAdapters => L("No network adapter found. Turn one on in Windows' network settings and read again (F5).", "Nenhum adaptador de rede encontrado. Ative um nas configurações de rede do Windows e leia de novo (F5).");
    public static string NoProperties => L("This adapter's driver doesn't describe any advanced properties.", "O driver deste adaptador não descreve nenhuma propriedade avançada.");
    public static string DefaultPill => L("Default", "Padrão");
    public static string DefaultTooltip => L("No value is saved, so the driver uses its default.", "Nenhum valor está salvo, então o driver usa o padrão dele.");
    public static string ResetToDefault => L("Use driver default", "Usar o padrão do driver");
    public static string NicNoInterface => L("No network interface", "Sem interface de rede");
    public static string NicDown => L("Not connected", "Desconectado");
    public static string NicNotAnOption => L("Choose one of the listed values.", "Escolha um dos valores da lista.");
    public static string NicUp(long bitsPerSecond) => bitsPerSecond >= 1_000_000_000
        ? L($"Connected · {bitsPerSecond / 1_000_000_000.0:0.#} Gbps", $"Conectado · {bitsPerSecond / 1_000_000_000.0:0.#} Gbps")
        : L($"Connected · {bitsPerSecond / 1_000_000} Mbps", $"Conectado · {bitsPerSecond / 1_000_000} Mbps");
    public static string NicNotANumber(int numberBase) => numberBase == 16 ? L("Enter a hexadecimal number.", "Digite um número hexadecimal.") : L("Enter a whole number.", "Digite um número inteiro.");
    public static string NicOutOfRange(long? min, long? max) => L($"Enter a value from {min?.ToString() ?? "…"} to {max?.ToString() ?? "…"}.", $"Digite um valor de {min?.ToString() ?? "…"} a {max?.ToString() ?? "…"}.");
    public static string LoopbackLargeMtuNote => L("Recommended when BBR2 is enabled: with BBR2, connections to this PC itself (localhost) can stall, as in Steam's web helper. Disabled fixes them (IPv4 and IPv6).",
        "Recomendado quando o BBR2 está ativado: com o BBR2, conexões com o próprio PC (localhost) podem travar, como no web helper da Steam. Desativado as corrige (IPv4 e IPv6).");
    public static string NicNotSupported => L("Not supported by this driver", "Não suportado por este driver");
    public static string NicNotSupportedTip => L("This driver doesn't list the setting (drivers built on NetAdapterCx size these rings themselves), so KOS doesn't write it.",
        "Este driver não lista a configuração (drivers feitos sobre o NetAdapterCx dimensionam esses anéis sozinhos), então o KOS não a grava.");
    public static string NicBuffersMin(int min) => L($"At least {min}: with fewer buffers some adapters drop packets.", $"No mínimo {min}: com menos buffers alguns adaptadores perdem pacotes.");
    public static string NicStep(long step) => L($"The value must go in steps of {step}.", $"O valor precisa ir em passos de {step}.");
    public static string NicTextTooLong(int max) => L($"Up to {max} characters, without control characters.", $"Até {max} caracteres, sem caracteres de controle.");
    public static string NicRange(long? min, long? max, long? step) => $"{min}–{max}" + (step is > 1 ? L($", steps of {step}", $", passos de {step}") : "");
    public static string NicApplied(int count, bool restarted, bool reboot) =>
        L($"{count} value{(count == 1 ? "" : "s")} saved and verified.", $"{count} {(count == 1 ? "valor salvo e verificado" : "valores salvos e verificados")}.")
        + (reboot ? L(" Windows needs a restart to finish.", " O Windows precisa reiniciar para terminar.")
            : restarted ? L(" The adapter was restarted.", " O adaptador foi reiniciado.")
            : L(" Restart the adapter for them to take effect.", " Reinicie o adaptador para que eles valham."));
    public static string NicPending(int count) => count == 1 ? L("1 property changed and not applied.", "1 propriedade mudada e não aplicada.") : L($"{count} properties changed and not applied.", $"{count} propriedades mudadas e não aplicadas.");
    public static string NetworkReadFailed(string message) => L($"The network adapters couldn't be read: {message}", $"Não foi possível ler os adaptadores de rede: {message}");
    public static string NetGlobalFailed(string label, string output, int exitCode) => L($"{label}: {(output.Trim().Length > 0 ? output.Trim() : $"netsh exit code {exitCode}")}", $"{label}: {(output.Trim().Length > 0 ? output.Trim() : $"código de saída do netsh {exitCode}")}");
    public static string NetGlobalNotConfirmed(string label, string written) => L($"{label}: netsh accepted {written}, but the new state could not be read back in this language of Windows, so the change is not confirmed.",
        $"{label}: o netsh aceitou {written}, mas o novo estado não pôde ser relido neste idioma do Windows, então a mudança não está confirmada.");
    public static string NetGlobalStillReports(string label, string reported, string written) => L($"{label}: Windows still reports {reported} after setting {written}.", $"{label}: o Windows ainda informa {reported} depois de definir {written}.");
}
