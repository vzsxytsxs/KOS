using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Diagnose › Slow.</summary>
public static partial class Txt
{
    public static string PageSlow => L("What's slow", "O que está lento");
    public static string PageSlowSubtitle => L("Why the PC feels slow right now, from what Windows already records. Nothing is changed.", "Por que o PC parece lento agora, a partir do que o Windows já registra. Nada é mudado.");
    public static string SlowVerdictNothing => L("Nothing stands out right now: no window is frozen, the disks answer quickly and there is free memory.", "Nada se destaca agora: nenhuma janela está travada, os discos respondem rápido e há memória livre.");
    public static string SlowNow => L("Now", "Agora");
    public static string SlowSampling => L("Sampling for 3 seconds…", "Amostrando por 3 segundos…");
    public static string SlowHungNone => L("No window is marked as not responding.", "Nenhuma janela está marcada como sem resposta.");
    public static string SlowDisksNoCounters => L("The disk counters (PhysicalDisk) aren't available, so disk speed can't be read.", "Os contadores de disco (PhysicalDisk) não estão disponíveis, então a velocidade dos discos não pode ser lida.");
    public static string SlowRecentHangs => L("Programs that stopped responding (30 days)", "Programas que pararam de responder (30 dias)");
    public static string SlowHangsNone => L("No program stopped responding in the last 30 days (Application log, Application Hang).", "Nenhum programa parou de responder nos últimos 30 dias (log Application, Application Hang).");
    public static string SlowSinceBoot => L("Since boot", "Desde o boot");
    public static string SlowStartupNone => L("None of the sign-in programs (Run keys and Startup folders) is running in this session, or they started more than 15 minutes after boot.",
        "Nenhum dos programas iniciados ao entrar (chaves Run e pastas de Inicialização) está rodando nesta sessão, ou eles iniciaram mais de 15 minutos depois do boot.");
    public static string SlowStartupNote => L("When each sign-in program started, counted from boot: not how much it slowed the boot. A program that starts late was waiting for something, or for the programs before it.",
        "A hora em que cada programa iniciado ao entrar começou, contada a partir do boot: não quanto ele atrasou o boot. Um programa que inicia tarde estava esperando algo, ou os programas antes dele.");
    public static string SlowBootLogEmpty => L("Windows' own boot-timing log is empty here because the diagnostic services are off, so how long each program delayed the boot isn't known.",
        "O log de tempos de boot do próprio Windows está vazio aqui porque os serviços de diagnóstico estão desligados, então não se sabe quanto cada programa atrasou o boot.");
    public static string SlowMore => L("Drivers holding the processor (DPC/ISR) are measured on Latency; crashes and driver resets are on Stability.", "Drivers que prendem o processador (DPC/ISR) são medidos em Latência; travamentos e reinícios de driver ficam em Estabilidade.");
    public static string SlowOpenLatency => L("Open Latency", "Abrir Latência");
    public static string SlowOpenStability => L("Open Stability", "Abrir Estabilidade");
    public static string SlowFine => L("fine", "normal");
    public static string SlowSlow => L("slow", "lento");
    public static string SlowVerySlow => L("very slow", "muito lento");
    public static string SlowIdle => L("idle", "ocioso");

    public static string SlowVerdictHung(IEnumerable<string> programs) => L($"Not responding now: {string.Join(", ", programs)}.", $"Sem resposta agora: {string.Join(", ", programs)}.");
    public static string SlowVerdictDisk(string disk, double ms) => L($"The disk answers slowly: {ms:N0} ms per request ({disk}).", $"O disco responde devagar: {ms:N0} ms por requisição ({disk}).");
    public static string SlowVerdictMemory(double commitPercent, double availableMb) => L($"Memory is nearly full: {commitPercent:N0} % committed, {availableMb:N0} MB free, so Windows moves memory to the page file.",
        $"A memória está quase cheia: {commitPercent:N0} % comprometida, {availableMb:N0} MB livres, então o Windows move memória para o arquivo de paginação.");
    public static string SlowVerdictHangs(string program, int count) => L($"{program} stopped responding {count} times in the last 30 days.", $"{program} parou de responder {count} vezes nos últimos 30 dias.");

    // layout system: tiles, banner, short lines (the full text goes in the (i) tooltip)
    public static string SlowTileMemory => L("Memory", "Memória");
    public static string SlowSampleAgain => L("Sample again", "Amostrar de novo");
    public static string SlowAboutSinceBoot => L("About these times", "Sobre estes tempos");
    public static string SlowStartupNoneShort => L("No sign-in program is still running from this boot.", "Nenhum programa iniciado ao entrar neste boot ainda está rodando.");
    public static string SlowTileDiskValue(DiskSample d) => d.Speed == DiskSpeed.Idle ? SlowIdle : $"{d.LatencyMs:N1} ms";
    public static string SlowTileDiskDetail(DiskSample d) => d.Speed == DiskSpeed.Idle ? L($"{d.TransfersPerSecond:N0} requests/s", $"{d.TransfersPerSecond:N0} requisições/s")
        : L($"{d.BusyPercent:N0} % busy · queue {d.Queue:N1} · {d.TransfersPerSecond:N0} req/s", $"{d.BusyPercent:N0} % ocupado · fila {d.Queue:N1} · {d.TransfersPerSecond:N0} req/s");
    public static string SlowTileMemoryValue(MemorySample m) => $"{m.CommitPercent:N0} %";
    public static string SlowTileMemoryDetail(MemorySample m) => L($"committed · {m.AvailableMb:N0} MB free", $"comprometida · {m.AvailableMb:N0} MB livres");
    public static string SlowSampledAt(DateTime at) => L($"3 s sample · {at:t}", $"amostra de 3 s · {at:t}");

    public static string SlowDiskName(string number, string? letters) => letters is null ? L($"Disk {number}", $"Disco {number}") : L($"Disk {number} ({letters})", $"Disco {number} ({letters})");
    public static string SlowDiskSpeed(DiskSpeed s) => s switch { DiskSpeed.VerySlow => SlowVerySlow, DiskSpeed.Slow => SlowSlow, DiskSpeed.Idle => SlowIdle, _ => SlowFine };
    public static string SlowDiskDetail(DiskSample d) => L($"{d.LatencyMs:N1} ms per request · queue {d.Queue:N1} · {d.BusyPercent:N0} % busy · {d.TransfersPerSecond:N0} requests/s",
        $"{d.LatencyMs:N1} ms por requisição · fila {d.Queue:N1} · {d.BusyPercent:N0} % ocupado · {d.TransfersPerSecond:N0} requisições/s");
    public static string SlowMemory(MemorySample m) => L($"Memory: {m.CommitPercent:N0} % committed (of RAM plus page file) · {m.AvailableMb:N0} MB of {m.TotalMb:N0} MB free",
        $"Memória: {m.CommitPercent:N0} % comprometida (da RAM mais o arquivo de paginação) · {m.AvailableMb:N0} MB de {m.TotalMb:N0} MB livres");
    public static string SlowHangCount(int count, string? path) => L($"{count} time{(count == 1 ? "" : "s")}{(path is null ? "" : $" · {path}")}", $"{count} {(count == 1 ? "vez" : "vezes")}{(path is null ? "" : $" · {path}")}");
    public static string SlowBoot(DateTime boot, TimeSpan uptime, bool? fastStartup) =>
        L($"Last boot {boot:g} · up for ", $"Último boot {boot:g} · ligado há ")
        + (uptime.TotalDays >= 1 ? $"{(int)uptime.TotalDays} d {uptime.Hours} h" : $"{(int)uptime.TotalHours} h {uptime.Minutes} min")
        + L(" · Fast Startup ", " · Inicialização Rápida ")
        + fastStartup switch
        {
            true => L("on (a shutdown doesn't restart Windows; boot is the last restart)", "ligada (desligar não reinicia o Windows; o boot é o último reinício)"),
            false => L("off", "desligada"),
            null => L("not set (on by default)", "não definida (ligada por padrão)"),
        };
    public static string SlowAfterBoot(double seconds) => $"+{seconds:N0} s";
    public static string SlowStartupRefused(int count) => L($"{count} process{(count == 1 ? "" : "es")} didn't give their start time (running as administrator or another user).",
        $"{count} {(count == 1 ? "processo não informou" : "processos não informaram")} a hora de início (rodando como administrador ou como outro usuário).");
}
