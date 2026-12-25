namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- automatic clips (the instant replay: KOS Governor's page, a game's page, the engine) ----------
    public static string AutoClipTitle => L("Automatic clips", "Clipes automáticos");
    public static string AutoClipIntro => L("The instant replay saves a clip by itself after a good play, from what the game itself reports on this PC. Nothing is read from the game's memory, screen or sound, and nothing goes to the internet. A clip is saved 5 to 15 s after the play, plays close together go in one clip, and a match gets at most 10. When the clip folder is full, automatic clips are deleted before the ones you saved. The replay must be recording. Other games keep the save key.",
        "O replay instantâneo salva um clipe sozinho depois de um bom lance, a partir do que o próprio jogo informa neste PC. Nada é lido da memória, da tela ou do som do jogo, e nada vai para a internet. O clipe é salvo de 5 a 15 s depois do lance, lances próximos vão num clipe só, e cada partida tem no máximo 10. Quando a pasta de clipes enche, os automáticos são apagados antes dos que você salvou. O replay precisa estar gravando. Os outros jogos continuam com o atalho de salvar.");
    public static string AutoClipCs2 => "Counter-Strike 2";
    public static string AutoClipLol => "League of Legends";
    public static string AutoClipRiotNotice => L("KOS isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.",
        "O KOS não é endossado pela Riot Games e não reflete as opiniões da Riot Games nem de ninguém oficialmente envolvido na produção ou gestão das propriedades da Riot Games. Riot Games e todas as propriedades associadas são marcas comerciais ou registradas da Riot Games, Inc.");
    public static string AutoClipKills => L("Kills", "Abates");
    public static string AutoClipKillsName(string game) => L($"{game}: kills that save a clip", $"{game}: abates que salvam um clipe");
    public static string AutoClipKillsNever => L("Never", "Nunca");
    public static string AutoClipKillsInRound(int n) => L($"{n} or more in a round", $"{n} ou mais na rodada");
    public static string AutoClipKillsInRow(int n) => L($"{n} or more in a row", $"{n} ou mais seguidos");
    public static string AutoClipWin => L("Match won", "Partida vencida");
    public static string AutoClipWinName(string game) => L($"{game}: a match won saves a clip", $"{game}: uma partida vencida salva um clipe");
    public static string AutoClipNotice => L("Notice for automatic clips", "Aviso nos clipes automáticos");
    public static string AutoClipSwitched(string game, bool on) => on ? L($"Automatic clips on for {game}.", $"Clipes automáticos ligados no {game}.") : L($"Automatic clips off for {game}.", $"Clipes automáticos desligados no {game}.");
    public static string AutoClipYes => L("Yes", "Sim");
    public static string AutoClipNo => L("No", "Não");
    // in a clip's file name: AutoClipName and ReplayCore.cpp know both languages' words
    public static string AutoClipKillsWord => L("kills", "abates");
    public static string AutoClipWinWord => L("win", "vitória");

    public static string AutoClipReceiving => L("Receiving the game's data", "Recebendo os dados do jogo");
    public static string AutoClipNoDataCs2 => L("Counter-Strike 2 is open but sends nothing. If it was open when you turned this on, close it and open it again.", "O Counter-Strike 2 está aberto, mas não envia nada. Se ele já estava aberto quando você ligou isto, feche e abra de novo.");
    public static string AutoClipNoDataLol => L("League of Legends is open: waiting for the match to answer", "O League of Legends está aberto: esperando a partida responder");
    public static string AutoClipWaitsGame => L("Waiting for the game to open", "Esperando o jogo abrir");
    public static string AutoClipWaitsReplay => L("Waiting for the instant replay to record", "Esperando o replay instantâneo gravar");
    public static string AutoClipReplayOff => L("The instant replay is off: turn it on to get clips.", "O replay instantâneo está desligado: ligue-o para ter clipes.");
    public static string AutoClipNoEngine => L("KOS Engine isn't running.", "O KOS Engine não está em execução.");
    public static string AutoClipCs2NotFound => L("Counter-Strike 2 wasn't found in Steam's libraries.", "O Counter-Strike 2 não foi encontrado nas bibliotecas da Steam.");
    public static string AutoClipFileTaken(string path) => L($"{path} isn't KOS's, so it wasn't changed. Rename it and turn this off and on.", $"{path} não é do KOS, então não foi alterado. Renomeie o arquivo e desligue e ligue isto.");
    public static string AutoClipPortTaken(int port, string error) => L($"Port {port} of this PC couldn't be opened: {error}", $"A porta {port} deste PC não pôde ser aberta: {error}");
    public static string AutoClipKillsRange(int min, int max) => L($"The kills for an automatic clip must be {min} to {max}, or never.", $"Os abates para um clipe automático precisam ser de {min} a {max}, ou nunca.");
    public static string AutoClipChoosePlay => L("Choose at least one play for the automatic clips, or turn them off.", "Escolha pelo menos um lance para os clipes automáticos, ou desligue-os.");
}
