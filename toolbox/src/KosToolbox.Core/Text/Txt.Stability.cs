using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Hardware › Stability.</summary>
public static partial class Txt
{
    public static string PageStability => L("Stability", "Estabilidade");
    public static string PageStabilitySubtitle => L("Blue screens, unexpected restarts, display driver resets and hardware errors, from the System log.", "Telas azuis, reinícios inesperados, reinícios do driver de vídeo e erros de hardware, do log System.");
    public static string StabilityNote => L("Check here after changing an overclock, an undervolt or memory timings. The KOS cleanup's \"Clear event logs\" erases this history, and its crash dump cleanup deletes the dumps.",
        "Confira aqui depois de mudar um overclock, um undervolt ou os timings da memória. O \"Limpar logs de eventos\" da limpeza do KOS apaga este histórico, e a limpeza de despejos de memória apaga os despejos.");
    public static string StabilityEvents => L("History", "Histórico");
    public static string StabilityNone => L("Nothing in the System log: no crashes, driver resets or hardware errors recorded.", "Nada no log System: nenhum travamento, reinício de driver ou erro de hardware registrado.");
    public static string StabilityDumps => L("Crash dumps", "Despejos de memória");
    public static string StabilityOpenDumps => L("Open folder", "Abrir pasta");
    public static string StabilityNoDumps => L("No crash dumps.", "Nenhum despejo de memória.");
    public static string StabilityDumpsOff => L("No crash dumps: Windows can't write one while the page file is off or too small (\"No crash dump written\" above).",
        "Nenhum despejo de memória: o Windows não consegue gravar um enquanto o arquivo de paginação está desligado ou pequeno demais (\"No crash dump written\" acima).");
    public static string StabilityDumpsNeedAdmin => L("Listing the crash dumps needs the toolbox running as administrator.", "Listar os despejos de memória exige o Toolbox rodando como administrador.");
    public static string ColTime => L("Time", "Hora");
    public static string ColEvent => L("Event", "Evento");
    public static string ColDetails => L("Details", "Detalhes");
    public static string StabilitySessions => L("Gamemode sessions", "Sessões do Gamemode");
    public static string StabilitySessionsNote => L("KOS Engine records each gamemode session: CPU, memory and GPU load, clocks and limits, and what interfered (busy programs, the game losing focus, devices and network links dropping, driver resets).",
        "O KOS Engine registra cada sessão do Gamemode: carga de CPU, memória e GPU, clocks e limites, e o que atrapalhou (programas ocupados, o jogo perdendo o foco, dispositivos e links de rede caindo, reinícios de driver).");
    public static string StabilityNoSessions => L("No sessions yet: turn gamemode on in KOS Governor, play, and turn it off.", "Nenhuma sessão ainda: ligue o Gamemode no KOS Governor, jogue e desligue.");

    // layout system: tiles and grouped history
    public static string StabilityTileRestarts => L("Unexpected restarts · 30 days", "Reinícios inesperados · 30 dias");
    public static string StabilityTileBlueScreens => L("Blue screens", "Telas azuis");
    public static string StabilityTileDriverResets => L("Display driver resets", "Reinícios do driver de vídeo");
    public static string StabilityTileHardware => L("Hardware errors (WHEA)", "Erros de hardware (WHEA)");
    public static string StabilityTileDumps => L("Crash dumps", "Despejos de memória");
    public static string StabilityDumpsOffShort => L("Page file off: a crash leaves no dump", "Arquivo de paginação desligado: um travamento não deixa despejo");
    public static string StabilityAfterOverclock => L("Check here after an overclock or undervolt", "Confira aqui depois de um overclock ou undervolt");
    public static string StabilityOff => L("Off", "Desligado");
    public static string StabilityLast30 => L("last 30 days", "últimos 30 dias");
    public static string StabilityTimes(int n) => $"{n}×";
    public static string StabilityRange(DateTime first, DateTime last) =>
        first.Date == last.Date ? L($"{last:MMM d}, {last.ToShortTimeString()}", $"{last:d MMM}, {last.ToShortTimeString()}") : L($"{first:MMM d} → {last:MMM d}", $"{first:d MMM} → {last:d MMM}");
    public static string StabilityDumpsCount(int n) => n == 0 ? L("None", "Nenhum") : n.ToString();

    public static string StabilitySessionLabel(DateTime start, DateTime end, string? game)
    {
        var t = end - start;
        var length = t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min" : $"{Math.Max(0, (int)t.TotalSeconds)} s";
        return $"{start:g} · {length}{(game is null ? "" : $" · {game}")}";
    }

    /// <summary>Counts of the last 30 days by kind; empty = nothing.</summary>
    public static string StabilitySummary(IReadOnlyDictionary<StabilityKind, int> recent) =>
        StabilityCounts(recent) is { Length: > 0 } text ? L($"Last 30 days: {text}.", $"Últimos 30 dias: {text}.") : L("Nothing in the last 30 days.", "Nada nos últimos 30 dias.");

    public static string StabilityCounts(IReadOnlyDictionary<StabilityKind, int> recent)
    {
        string? Part(StabilityKind k, string one, string many) => recent.TryGetValue(k, out var n) && n > 0 ? $"{n} {(n == 1 ? one : many)}" : null;
        return string.Join(", ", new[]
        {
            Part(StabilityKind.BlueScreen, L("blue screen", "tela azul"), L("blue screens", "telas azuis")),
            Part(StabilityKind.UnexpectedRestart, L("unexpected restart", "reinício inesperado"), L("unexpected restarts", "reinícios inesperados")),
            Part(StabilityKind.DriverReset, L("display driver reset", "reinício do driver de vídeo"), L("display driver resets", "reinícios do driver de vídeo")),
            Part(StabilityKind.HardwareError, L("hardware error", "erro de hardware"), L("hardware errors", "erros de hardware")),
        }.Where(p => p is not null));
    }
}
