namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- KOS Governor: per-game gamemode settings (game list) ----------
    public static string GameColumnProfile => L("Profile", "Perfil");
    public static string GameActiveProfile => L("Active profile", "Perfil ativo");
    public static string GameProfileCell(string? profile, bool extras) => (profile ?? (extras ? GameActiveProfile : "")) + (extras ? " +" : "");
    public static string GameSettingsMenu => L("Settings for this game…", "Configurações deste jogo…");
    public static string GameSettingsClear => L("Remove this game's settings", "Remover as configurações deste jogo");
    public static string GameOpenInGames => L("Settings in Games", "Configurações em Jogos");
    public static string GameOpenInGamesTip => L("This game's page in KOS Toolbox › Games: its peripherals, screen, equalizer, GPU and FPS limit", "A página deste jogo no KOS Toolbox › Jogos: periféricos, tela, equalizador, GPU e limite de FPS");
    public static string GameProfileSet(string program, string profile) => L($"{program}: profile {profile}.", $"{program}: perfil {profile}.");
    public static string GvGamesComfortTitle => L("Peripherals, lighting, equalizer, screen and each game's settings", "Periféricos, iluminação, equalizador, tela e as configurações de cada jogo");
    public static string GvGamesComfortText => L("What gamemode changes for any game and for each one is in KOS Toolbox › Games. Here: what runs and how fast.", "O que o Gamemode muda em qualquer jogo e em cada um fica no KOS Toolbox › Jogos. Aqui: o que roda e com que desempenho.");
    public static string GvOpenGames => L("Open Games", "Abrir Jogos");
    public static string GvOpenGamesTip => L("Opens KOS Toolbox on its Games page", "Abre o KOS Toolbox na página Jogos");
    public static string GameSettingsSaved(string program) => L($"{program}: settings saved.", $"{program}: configurações salvas.");
    public static string GameSettingsRemoved(string program) => L($"{program}: settings removed.", $"{program}: configurações removidas.");

    // ---------- .kosprofile: per-game settings, KOS Start, Stream Deck, equalizer ----------
    public static string ProfileItemBad(string section) => L($"An entry of the \"{section}\" section isn't in the expected form: left out.", $"Uma entrada da seção \"{section}\" não está no formato esperado: deixada de fora.");
    public static string ProfileGamesHeader => L("KOS Governor per-game settings", "Configurações por jogo do KOS Governor");
    public static string ProfileStartHeader => "KOS Start";
    public static string ProfileDeckHeader => L("Stream Deck buttons", "Botões do Stream Deck");
    public static string ProfileEqHeader => L("KOS Equalizer profiles", "Perfis do KOS Equalizer");
    public static string ProfileGameRow(string program, string what) => $"{program}: {what}";
    public static string ProfileGameReplaces(string program) => L($"{program}: replaces this PC's settings for it", $"{program}: substitui as configurações deste PC para ele");
    public static string ProfileGameNoProfile(string profile) => L($"its profile \"{profile}\" is neither in the file nor on this PC", $"o perfil \"{profile}\" dele não está no arquivo nem neste PC");
    public static string ProfileGamesNeedAdmin => L("KOS Governor per-game settings: restart KOS Toolbox as administrator to import them.", "Configurações por jogo do KOS Governor: reinicie o KOS Toolbox como administrador para importá-las.");
    public static string ProfileStartLayoutName => "layout";
    public static string ProfileStartUnknown => L("not a value KOS Start knows: left as it is", "não é um valor que o KOS Start conhece: deixado como está");
    public static string ProfileStartLayout(string from, string to) => $"Layout: {from} → {to}";
    public static string ProfileStartQuick(IReadOnlyList<string> ids) => ids.Count == 0 ? L("Quick buttons: none", "Botões rápidos: nenhum") : L($"Quick buttons: {string.Join(", ", ids)}", $"Botões rápidos: {string.Join(", ", ids)}");
    public static string ProfileStartPins(int count) => L($"Pinned: {count} app{(count == 1 ? "" : "s")} (apps this PC doesn't have aren't shown)", $"Fixado: {count} app{(count == 1 ? "" : "s")} (apps que este PC não tem não aparecem)");
    public static string ProfileStartFolders(IReadOnlyList<string> folders) => folders.Count == 0 ? L("Folders: none", "Pastas: nenhuma") : L($"Folders: {string.Join(", ", folders)}", $"Pastas: {string.Join(", ", folders)}");
    public static string ProfileStartDropped(string value) => L($"\"{(value.Length > 60 ? value[..60] + "…" : value)}\" isn't one KOS Start takes: left out", $"\"{(value.Length > 60 ? value[..60] + "…" : value)}\" não é um que o KOS Start aceita: deixado de fora");
    public static string ProfileStartNotRead => L("KOS Start's file doesn't read back as the profile", "O arquivo do KOS Start não é lido de volta como no perfil");
    public static string ProfileStartTooMany(int max) => L($"more than {max}: the rest left out", $"mais de {max}: o resto deixado de fora");
    public static string ProfileDeckRow(string name, string program) => L($"{name}: {program} · waits for you to confirm it (Settings › Phone › Edit › Save) before the phone sees or runs it", $"{name}: {program} · espera você confirmar (Configurações › Celular › Editar › Salvar botão) antes de o celular ver ou executar");
    public static string ProfileDeckAlready => L("this PC's Stream Deck already has a button for that program", "o Stream Deck deste PC já tem um botão para esse programa");
    public static string ProfileDeckFull(int max) => L($"the Stream Deck holds at most {max} buttons", $"o Stream Deck comporta no máximo {max} botões");
    public static string ProfileDeckNeedsAdmin => L("Stream Deck buttons: restart KOS Toolbox as administrator to import them.", "Botões do Stream Deck: reinicie o KOS Toolbox como administrador para importá-los.");
    public static string ProfileEqRow(string name, int devices) => L($"{name}: added to {devices} device{(devices == 1 ? "" : "s")} (not played until you pick it)", $"{name}: adicionado a {devices} dispositivo{(devices == 1 ? "" : "s")} (não toca até ser escolhido)");
    public static string ProfileEqBadName(int max) => L($"a profile name must have 1 to {max} characters", $"um nome de perfil deve ter de 1 a {max} caracteres");
    public static string ProfileEqNoDevice => L("KOS Equalizer isn't set up for any device on this PC yet", "O KOS Equalizer ainda não está configurado para nenhum dispositivo deste PC");
    public static string ProfileEqAlready => L("every device already has a profile by that name", "todos os dispositivos já têm um perfil com esse nome");
    public static string ProfileEqNeedsAdmin => L("KOS Equalizer profiles: restart KOS Toolbox as administrator to import them.", "Perfis do KOS Equalizer: reinicie o KOS Toolbox como administrador para importá-los.");
    public static string DeckUnconfirmed => L("Imported, not confirmed: Edit and Save to use it ·", "Importado, não confirmado: Editar e Salvar botão para usar ·");

    // ---------- Steam suggestions ----------
    public static string SteamSuggest => L("Steam games", "Jogos da Steam");
    public static string SteamNotFound => L("Steam isn't installed for this user (no SteamPath under HKCU\\Software\\Valve\\Steam).", "A Steam não está instalada para este usuário (sem SteamPath em HKCU\\Software\\Valve\\Steam).");
    public static string SteamFound(int installed, int inList, int known) => L($"Steam: {installed} installed game{(installed == 1 ? "" : "s")}, {inList} already turn gamemode on, {known - inList} known by name but not a game now, {installed - known} the list doesn't know (right-click to add with its program name).", $"Steam: {installed} jogo{(installed == 1 ? "" : "s")} instalado{(installed == 1 ? "" : "s")}, {inList} já ligam o Gamemode, {known - inList} conhecidos pelo nome mas que não são jogos agora, {installed - known} que a lista não conhece (clique com o botão direito para adicionar com o nome do programa).");
    public static string SteamStatusInList => L("Steam · game", "Steam · jogo");
    public static string SteamStatusKnown => L("Steam · not a game", "Steam · não é jogo");
    public static string SteamStatusUnknown => L("Steam · not in the list", "Steam · fora da lista");
    public static string SteamAddAs => L("Add as a game…", "Adicionar como jogo…");
    public static string SteamAskProgram(string game) => L($"The program name of {game} (Steam's files don't say which one it is), like game.exe.", $"O nome do programa de {game} (os arquivos da Steam não dizem qual é), como game.exe.");
}
