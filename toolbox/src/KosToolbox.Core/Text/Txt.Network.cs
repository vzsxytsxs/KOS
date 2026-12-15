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
    public static string NetValueOneOf(string values) => L($"Enter {values}.", $"Digite {values}.");
    public static string NetWindowsDefault => L("Windows default", "Padrão do Windows");
    public static string NetUseWindowsDefault => L("Use the Windows default", "Usar o padrão do Windows");

    // ---------- the adapter's IPv4 / IPv6 interface (Set-NetIPInterface) ----------
    public static string NetIpInterfaceHeader => L("IP Interface", "Interface IP");
    public static string NetIpInterfaceNote => L("This adapter's own IPv4 and IPv6 settings. They apply at once, without restarting the adapter; some can cut this PC off the network, so each says what it does.",
        "Os ajustes de IPv4 e IPv6 deste adaptador. Valem na hora, sem reiniciar o adaptador; alguns podem desligar este PC da rede, então cada um diz o que faz.");
    public static string? NetIpNote(string name) => name switch
    {
        "Forwarding" => L("Passes packets meant for other devices on to another network (routing). A normal PC leaves it off.",
            "Repassa para outra rede pacotes destinados a outros aparelhos (roteamento). Um PC comum deixa desligado."),
        "Advertising" => L("Sends router advertisements on this network, as a router does. A normal PC leaves it off.",
            "Envia anúncios de roteador nesta rede, como um roteador faz. Um PC comum deixa desligado."),
        "AdvertiseDefaultRoute" => L("With router advertising on, announces this PC as the way to the Internet. A normal PC leaves it off.",
            "Com os anúncios de roteador ligados, anuncia este PC como o caminho para a Internet. Um PC comum deixa desligado."),
        "ClampMss" => L("Shrinks the maximum segment size of TCP connections this PC forwards so they fit this interface. Only matters with Forwarding on.",
            "Reduz o tamanho máximo de segmento das conexões TCP que este PC repassa para caberem nesta interface. Só importa com o Forwarding ligado."),
        "AutomaticMetric" => L("Windows picks the interface metric (which connection wins when several reach the Internet) from the link speed. Disabled keeps a fixed metric.",
            "O Windows escolhe a métrica da interface (qual conexão ganha quando várias chegam à Internet) pela velocidade do link. Desativado mantém uma métrica fixa."),
        "EcnMarking" => L("Explicit Congestion Notification on packets sent here: AppDecide lets each program choose, UseEct0/UseEct1 marks every packet, Disabled never marks.",
            "Notificação explícita de congestionamento nos pacotes enviados aqui: AppDecide deixa cada programa escolher, UseEct0/UseEct1 marca todos, Disabled nunca marca."),
        "IgnoreDefaultRoutes" => L("Ignores the way to the Internet this network offers (the DHCP gateway, router advertisements). Enabled leaves this adapter without Internet.",
            "Ignora o caminho para a Internet que esta rede oferece (o gateway do DHCP, anúncios de roteador). Ativado deixa este adaptador sem Internet."),
        "RouterDiscovery" => L("Finds the network's routers from their advertisements. ControlledByDHCP (IPv4) does what the DHCP server says. Disabled can lose the IPv6 route to the Internet.",
            "Encontra os roteadores da rede pelos anúncios deles. ControlledByDHCP (IPv4) segue o que o servidor DHCP diz. Desativado pode perder a rota IPv6 para a Internet."),
        "ManagedAddressConfiguration" => L("Gets addresses from a DHCPv6 server (the router's \"managed\" flag) instead of making its own.",
            "Pega endereços de um servidor DHCPv6 (a opção \"managed\" do roteador) em vez de criar os próprios."),
        "OtherStatefulConfiguration" => L("Gets other settings, such as DNS servers, from a DHCPv6 server (the router's \"other config\" flag).",
            "Pega outros ajustes, como servidores DNS, de um servidor DHCPv6 (a opção \"other config\" do roteador)."),
        "NeighborDiscoverySupported" => L("Finds the hardware address of devices on the network (ARP, Neighbor Discovery). No leaves this adapter unable to reach anything on Ethernet or Wi-Fi.",
            "Descobre o endereço de hardware dos aparelhos da rede (ARP, Neighbor Discovery). Não deixa este adaptador sem alcançar nada em Ethernet ou Wi-Fi."),
        "NeighborUnreachabilityDetection" => L("Checks that devices it talks to, such as the router, still answer, and finds another path when one stops.",
            "Confere se os aparelhos com quem fala, como o roteador, ainda respondem, e procura outro caminho quando um para."),
        "WeakHostReceive" => L("Accepts packets addressed to this PC's other adapters on this one (weak host). Disabled is the stricter strong host model Windows uses.",
            "Aceita neste adaptador pacotes endereçados aos outros adaptadores do PC (weak host). Desativado é o modelo mais estrito (strong host) que o Windows usa."),
        "WeakHostSend" => L("Sends packets out of this adapter with another adapter's address as the source (weak host).",
            "Envia pacotes por este adaptador com o endereço de outro adaptador como origem (weak host)."),
        "DirectedMacWolPattern" => L("Sleep: wakes the PC on a packet addressed to this adapter's hardware address (needs wake on pattern in the adapter).",
            "Suspensão: acorda o PC com um pacote endereçado ao endereço de hardware deste adaptador (precisa do despertar por padrão no adaptador)."),
        "ForceArpNdWolPattern" => L("Sleep: wakes the PC when another device asks for its hardware address (ARP or Neighbor Discovery).",
            "Suspensão: acorda o PC quando outro aparelho pergunta o endereço de hardware dele (ARP ou Neighbor Discovery)."),
        "CurrentHopLimit" => L("How many routers a packet sent here may cross (TTL). 0 uses the system's (128).",
            "Quantos roteadores um pacote enviado daqui pode atravessar (TTL). 0 usa o do sistema (128)."),
        "NlMtu" => L("Largest packet sent on this adapter, in bytes. Above what the path to a server allows, packets are split or lost; IPv6 needs at least 1280.",
            "Maior pacote enviado por este adaptador, em bytes. Acima do que o caminho até um servidor permite, os pacotes são divididos ou perdidos; o IPv6 precisa de pelo menos 1280."),
        "BaseReachableTime" => L("How long a device that answered counts as reachable, in ms; Windows picks the real time at random between half and one and a half times this.",
            "Por quanto tempo um aparelho que respondeu conta como alcançável, em ms; o Windows sorteia o tempo real entre metade e uma vez e meia este."),
        "RetransmitTime" => L("Wait between tries when a device on the network doesn't answer an address request, in ms.",
            "Espera entre tentativas quando um aparelho da rede não responde a um pedido de endereço, em ms."),
        "DadTransmits" => L("How many times Windows checks that nobody else uses an address before taking it. 0 skips the check.",
            "Quantas vezes o Windows confere que ninguém usa um endereço antes de ficar com ele. 0 pula a conferência."),
        "DadRetransmitTime" => L("Wait between those address checks, in ms.", "Espera entre essas conferências de endereço, em ms."),
        _ => null,
    };

    // ---------- Winsock (AFD), system-wide ----------
    public static string NetWinsockHeader => L("Winsock (AFD)", "Winsock (AFD)");
    public static string NetWinsockNote => L("Settings of Windows' socket driver, for every program and adapter, as Microsoft documents them for Windows Server 2003 (this Windows still has them). Empty = Windows decides. They take effect after Windows restarts.",
        "Ajustes do driver de sockets do Windows, para todos os programas e adaptadores, como a Microsoft os documenta para o Windows Server 2003 (este Windows ainda os tem). Vazio = o Windows decide. Valem depois que o Windows reinicia.");
    public static string NetWinsockRestart => L(" Winsock settings take effect after Windows restarts.", " Os ajustes de Winsock valem depois que o Windows reinicia.");
    public static string? NetAfdNote(string name) => name switch
    {
        "DefaultReceiveWindow" => L("Bytes Winsock holds for a connection on receive before slowing the sender, for programs that don't set their own size. Larger can help some programs and uses more memory.",
            "Bytes que o Winsock guarda por conexão ao receber antes de frear quem envia, para programas que não definem o próprio tamanho. Maior pode ajudar alguns programas e usa mais memória."),
        "DefaultSendWindow" => L("Bytes Winsock holds for a connection on send, for programs that don't set their own size. Larger can help some programs and uses more memory.",
            "Bytes que o Winsock guarda por conexão ao enviar, para programas que não definem o próprio tamanho. Maior pode ajudar alguns programas e usa mais memória."),
        "FastSendDatagramThreshold" => L("UDP packets smaller than this (bytes) are copied and sent at once; larger ones wait until they are really sent. Microsoft doesn't recommend changing it in general.",
            "Pacotes UDP menores que isto (bytes) são copiados e enviados na hora; os maiores esperam até serem enviados de fato. A Microsoft não recomenda mudar em geral."),
        "IgnorePushBitOnReceives" => L("1 = a receive finishes with every packet instead of waiting for the sender's push flag (or half a second). A workaround for senders that never set it.",
            "1 = um recebimento termina a cada pacote em vez de esperar a marca push de quem envia (ou meio segundo). Um contorno para quem envia sem ela."),
        "TransmitWorker" => L("How long file sends (TransmitFile) run: 16 in system threads, 32 in the program's own thread, with fewer context switches.",
            "Como rodam envios longos de arquivo (TransmitFile): 16 em threads do sistema, 32 na própria thread do programa, com menos trocas de contexto."),
        "PriorityBoost" => L("Priority boost (0–16) a thread gets when Winsock finishes its network I/O. Lower it if some threads of a busy program starve.",
            "Aumento de prioridade (0–16) que uma thread ganha quando o Winsock termina a E/S de rede dela. Baixe se algumas threads de um programa ocupado ficam sem vez."),
        "SmallBufferSize" => L("Size in bytes of the small buffers Winsock uses inside.", "Tamanho em bytes dos buffers pequenos que o Winsock usa por dentro."),
        "MediumBufferSize" => L("Size in bytes of the medium buffers Winsock uses inside.", "Tamanho em bytes dos buffers médios que o Winsock usa por dentro."),
        "LargeBufferSize" => L("Size in bytes of the large buffers Winsock uses inside. Smaller saves memory, larger can be faster.",
            "Tamanho em bytes dos buffers grandes que o Winsock usa por dentro. Menor economiza memória, maior pode ser mais rápido."),
        _ => null,
    };
}
