#pragma once
#include "Text.h"
// Phase 26d's texts (TV mode, the notices, the capture button), kept apart from Text.h, with the same rules: each a Pair { English,
// Portuguese } with \u escapes and the same printf specifiers; CouchProtocolTests reads this file too.
namespace KosCouch::Text
{
    // the Controls tab
    inline const Pair TvMode{ L"TV mode", L"Modo TV" };
    inline const Pair TvSetUp{ L"Set up TV mode", L"Configurar o Modo TV" };
    inline const Pair TvNotSetUp{ L"Choose the TV first", L"Escolha a TV antes" };
    inline const Pair AlertsRow{ L"Notices", L"Avisos" };
    inline const Pair AlertsNone{ L"None", L"Nenhum" };
    inline const Pair AlertsCount{ L"%d", L"%d" };
    inline const Pair HintSetUp{ L"Set up", L"Configurar" };
    inline const Pair HintSee{ L"See", L"Ver" };

    // TV mode's setup
    inline const Pair TvSetupTitle{ L"TV mode", L"Modo TV" };
    inline const Pair TvSetupText{ L"One press puts the picture on the TV alone, the sound on its output and HDR as chosen here. Leaving couch mode puts them back.",
        L"Um toque leva a imagem s\u00F3 para a TV, o som para a sa\u00EDda dela e o HDR como escolhido aqui. Sair do modo sof\u00E1 devolve tudo." };
    inline const Pair TvScreen{ L"The TV", L"A TV" };
    inline const Pair TvSound{ L"Sound", L"Som" };
    inline const Pair TvHdr{ L"HDR", L"HDR" };
    inline const Pair TvNoScreen{ L"Looking for screens\u2026", L"Procurando telas\u2026" };
    inline const Pair TvLeaveSound{ L"Leave it as it is", L"Deixar como est\u00E1" };
    inline const Pair TvHdrAsIs{ L"As it is", L"Como est\u00E1" };
    inline const Pair TvHdrOn{ L"On", L"Ligado" };
    inline const Pair TvHdrOff{ L"Off", L"Desligado" };
    inline const Pair TvSave{ L"Save", L"Salvar" };
    inline const Pair TvCancel{ L"Cancel", L"Cancelar" };

    // the notices' list
    inline const Pair AlertsTitle{ L"Notices", L"Avisos" };
    inline const Pair AlertsEmpty{ L"Nothing yet: a controller's low battery, a game that closed with an error and a Steam download that finished show up here.",
        L"Nada ainda: bateria baixa do controle, jogo que fechou com erro e download da Steam terminado aparecem aqui." };
    inline const Pair AlertsClose{ L"Close", L"Fechar" };
    inline const Pair AlertBattery{ L"The controller's battery is low.", L"A bateria do controle est\u00E1 baixa." };
    inline const Pair AlertBatteryPercent{ L"The controller's battery is low (%d%%).", L"A bateria do controle est\u00E1 baixa (%d%%)." };
    inline const Pair AlertCrash{ L"%s closed with an error.", L"%s fechou com erro." };
    inline const Pair AlertDownload{ L"Steam finished downloading %s.", L"A Steam terminou de baixar %s." };

    // a game hidden from the grid
    inline const Pair FilterHidden{ L"Hidden", L"Escondidos" };
    inline const Pair Hide{ L"Hide", L"Esconder" };
    inline const Pair Unhide{ L"Show again", L"Mostrar de novo" };
    inline const Pair HintHide{ L"Hide", L"Esconder" };
    inline const Pair HintUnhide{ L"Show again", L"Mostrar de novo" };
    inline const Pair HiddenNow{ L"Hidden. The Hidden filter shows it, and brings it back.", L"Escondido. O filtro Escondidos mostra o jogo e o traz de volta." };
    inline const Pair ShownAgain{ L"Back in the grid.", L"De volta \u00E0 grade." };
    inline const Pair HiddenFull{ L"This game can't be hidden.", L"Este jogo n\u00E3o pode ser escondido." };

    // the game's page: its settings, captures and sessions
    inline const Pair RowFpsLimit{ L"FPS limit", L"Limite de FPS" };
    inline const Pair RowGpuProfile{ L"GPU profile", L"Perfil de GPU" };
    inline const Pair RowHdr{ L"HDR", L"HDR" };
    inline const Pair RowVibrance{ L"Vibrance", L"Vibrance" };
    inline const Pair RowCaptures{ L"Clips and screenshots of this game", L"Clipes e prints deste jogo" };
    inline const Pair SettingDefault{ L"Default", L"Padr\u00E3o" };
    inline const Pair SettingFps{ L"%d FPS", L"%d FPS" };
    inline const Pair GreyNoProgram{ L"Run the game once first", L"Rode o jogo uma vez antes" };
    inline const Pair GreyFpsHeld{ L"Held off (anti-cheat mode)", L"Suspenso (modo anticheat)" };
    inline const Pair GreyNoGpu{ L"No profile to choose: the toolbox's Games page gives one first", L"Nenhum perfil para escolher: a p\u00E1gina Jogos da Toolbox d\u00E1 um antes" };
    inline const Pair GreyNoHdr{ L"The main screen has no HDR", L"A tela principal n\u00E3o tem HDR" };
    inline const Pair GreyNoVibrance{ L"Only with NVIDIA's driver", L"S\u00F3 com o driver da NVIDIA" };
    inline const Pair SessionsTitle{ L"Sessions", L"Sess\u00F5es" };
    inline const Pair NoSessions{ L"No session yet: one shows up here after the game is played with gamemode on.", L"Nenhuma sess\u00E3o ainda: aparece aqui depois de jogar com o Gamemode ligado." };
    inline const Pair SessionWhen{ L"%02d/%02d %02d:%02d", L"%02d/%02d %02d:%02d" };
    inline const Pair SessionFps{ L"%d FPS", L"%d FPS" };
    inline const Pair SessionLow{ L"1%% low %d", L"1%% m\u00EDn. %d" };
    inline const Pair SessionCpu{ L"CPU up to %d \u00B0C", L"CPU at\u00E9 %d \u00B0C" };
    inline const Pair SessionGpu{ L"GPU up to %d \u00B0C", L"GPU at\u00E9 %d \u00B0C" };
    inline const Pair NoCapturesHere{ L"no clip or screenshot was saved then", L"nenhum clipe ou print foi salvo a\u00ED" };

    // what a button did
    inline const Pair TvSaved{ L"TV mode's choice was saved.", L"A escolha do Modo TV foi salva." };
    inline const Pair TvMissed{ L"Not put back as before TV mode (changed meanwhile, or refused): %s.", L"N\u00E3o voltou ao que era antes do Modo TV (mudou nesse meio-tempo, ou foi recusado): %s." };
    inline const Pair TvMissedScreen{ L"the screens", L"as telas" };
    inline const Pair TvMissedSound{ L"the sound output", L"a sa\u00EDda de som" };
    inline const Pair TvMissedHdr{ L"HDR", L"HDR" };
    inline const Pair ShotSaved{ L"Screenshot saved.", L"Print salvo." };
    inline const Pair ShotFailed{ L"The screenshot wasn't saved.", L"O print n\u00E3o foi salvo." };
    inline const Pair ClipSaved{ L"Clip saved.", L"Clipe salvo." };
    inline const Pair ReplayOff{ L"The instant replay is off: turn it on in KOS Governor (Instant replay) to save clips.", L"O replay instant\u00E2neo est\u00E1 desligado: ligue no KOS Governor (Replay instant\u00E2neo) para salvar clipes." };
    inline const Pair ReplayNotRecording{ L"The instant replay isn't recording right now.", L"O replay instant\u00E2neo n\u00E3o est\u00E1 gravando agora." };
}
