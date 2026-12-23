#pragma once
#include <atomic>
// Every text couch mode shows, in English and Portuguese (Brazil), in one place: the app's texts live with the app's code.
// Each one is a Pair { L"English", L"Portuguese" } (non-ASCII as \u escapes: the compiler doesn't read these files as UTF-8) with the
// same printf specifiers in both; KosGovernor.Core.Tests' CouchProtocolTests reads this file and holds that. Call sites read Text::Name().
namespace KosCouch::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, as UiLanguage reads it; never Windows' language). Read each
    /// time the window is shown.
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    inline const Pair AppName{ L"KOS Couch", L"KOS Couch" }; // a product name, like KOS Start: not translated

    // the top bar
    inline const Pair TabGames{ L"Games", L"Jogos" };
    inline const Pair TabControls{ L"Controls", L"Controles" };
    inline const Pair TabCaptures{ L"Captures", L"Capturas" };
    inline const Pair BatteryEmpty{ L"Battery empty", L"Bateria vazia" };
    inline const Pair BatteryLow{ L"Battery low", L"Bateria baixa" };
    inline const Pair BatteryMedium{ L"Battery medium", L"Bateria m\u00E9dia" };
    inline const Pair BatteryFull{ L"Battery full", L"Bateria cheia" };
    inline const Pair BatteryPercent{ L"Controller %d%%", L"Controle %d%%" };
    inline const Pair GamemodeOn{ L"Gamemode on", L"Gamemode ligado" };
    inline const Pair GamemodeOff{ L"Gamemode off", L"Gamemode desligado" };

    // games
    inline const Pair Continue{ L"Continue", L"Continuar" };
    inline const Pair PlayingNow{ L"Playing now", L"Jogando agora" };
    inline const Pair LastPlayedLine{ L"Last played %s", L"Jogado pela \u00FAltima vez %s" };
    inline const Pair RunningFor{ L"Running for %s", L"Rodando h\u00E1 %s" };
    inline const Pair GamemodeProfile{ L"Gamemode: %s", L"Gamemode: %s" };
    inline const Pair Play{ L"Play", L"Jogar" };
    inline const Pair BackToGame{ L"Back to the game", L"Voltar ao jogo" };
    inline const Pair CloseGame{ L"Close the game", L"Fechar o jogo" };
    inline const Pair FilterAll{ L"All", L"Todos" };
    inline const Pair FilterFavorites{ L"Favorites", L"Favoritos" };
    inline const Pair StoreAdded{ L"Added", L"Adicionado" };
    inline const Pair NoGames{ L"No games here.", L"Nenhum jogo aqui." };

    // a game's page
    inline const Pair RowStore{ L"Store", L"Loja" };
    inline const Pair RowLastPlayed{ L"Last played", L"Jogado pela \u00FAltima vez" };
    inline const Pair RowProfile{ L"Gamemode profile", L"Perfil do gamemode" };
    inline const Pair RowTimePlayed{ L"Time played", L"Tempo jogado" };
    inline const Pair Favorite{ L"Add to favorites", L"Favoritar" };
    inline const Pair Unfavorite{ L"Remove from favorites", L"Tirar dos favoritos" };
    inline const Pair NoProfile{ L"The active one", L"O ativo" };

    // when
    inline const Pair Today{ L"Today, %02d:%02d", L"Hoje, %02d:%02d" };
    inline const Pair Yesterday{ L"Yesterday, %02d:%02d", L"Ontem, %02d:%02d" };
    inline const Pair DaysAgo{ L"%d days ago", L"H\u00E1 %d dias" };
    inline const Pair WeekAgo{ L"1 week ago", L"H\u00E1 1 semana" };
    inline const Pair WeeksAgo{ L"%d weeks ago", L"H\u00E1 %d semanas" };
    inline const Pair MonthAgo{ L"1 month ago", L"H\u00E1 1 m\u00EAs" };
    inline const Pair MonthsAgo{ L"%d months ago", L"H\u00E1 %d meses" };
    inline const Pair LongAgo{ L"Over a year ago", L"H\u00E1 mais de um ano" };
    inline const Pair Never{ L"Never", L"Nunca" };
    inline const Pair Minutes{ L"%d min", L"%d min" };
    inline const Pair Hours{ L"%d h", L"%d h" };
    inline const Pair HoursMinutes{ L"%d h %02d min", L"%d h %02d min" };

    // controls
    inline const Pair BlockSound{ L"Sound", L"Som" };
    inline const Pair BlockGame{ L"Game", L"Jogo" };
    inline const Pair BlockPower{ L"Power", L"Energia" };
    inline const Pair BlockDisplay{ L"Display", L"Tela" };
    inline const Pair Volume{ L"Volume", L"Volume" };
    inline const Pair Mute{ L"Mute", L"Mudo" };
    inline const Pair Muted{ L"muted", L"mudo" };
    inline const Pair Output{ L"Sound output", L"Sa\u00EDda de som" };
    inline const Pair MenuSounds{ L"Menu sounds", L"Sons do menu" };
    inline const Pair OpenSound{ L"Opening sound", L"Som de abertura" };
    inline const Pair OpenSoundDefault{ L"Default", L"Padr\u00E3o" };
    inline const Pair OpenSoundOther{ L"Alternative", L"Alternativo" };
    inline const Pair Gamemode{ L"Gamemode", L"Gamemode" };
    inline const Pair Profile{ L"Profile", L"Perfil" };
    inline const Pair Where{ L"Show on", L"Onde mostrar" };
    inline const Pair Hdr{ L"HDR", L"HDR" };
    inline const Pair WhereOne{ L"This screen only", L"S\u00F3 esta tela" };
    inline const Pair WhereExtend{ L"Extend", L"Estender" };
    inline const Pair WhereDuplicate{ L"Duplicate", L"Duplicar" };
    inline const Pair NotAvailable{ L"Not available", L"N\u00E3o dispon\u00EDvel" };
    inline const Pair Sleep{ L"Sleep", L"Suspender" };
    inline const Pair Restart{ L"Restart", L"Reiniciar" };
    inline const Pair Shutdown{ L"Shut down", L"Desligar" };
    inline const Pair Lock{ L"Lock", L"Bloquear" };
    inline const Pair Desktop{ L"Exit to the desktop", L"Sair para a \u00E1rea de trabalho" };

    // captures
    inline const Pair CapturesNote{ L"Clips from the replay and screenshots, the newest first.", L"Clipes do replay e capturas de tela, os mais novos primeiro." };
    inline const Pair NoCaptures{ L"No clips or screenshots yet.", L"Nenhum clipe ou captura de tela ainda." };
    // the viewer: a capture that gave no picture, or a clip Windows can't play here (the hint beside it names the app that may)
    inline const Pair ViewerFailed{ L"This one can't be shown here.", L"N\u00E3o d\u00E1 para mostrar este aqui." };

    // the hints at the foot
    inline const Pair HintOpen{ L"Open", L"Abrir" };
    inline const Pair HintFilter{ L"Filter", L"Filtrar" };
    inline const Pair HintBack{ L"Back", L"Voltar" };
    inline const Pair HintFilters{ L"Filters", L"Filtros" };
    inline const Pair HintFavorite{ L"Favorite", L"Favoritar" };
    inline const Pair HintTabs{ L"Tabs", L"Abas" };
    inline const Pair HintCloseCouch{ L"Close couch mode", L"Fechar o modo sof\u00E1" };
    inline const Pair HintTapBack{ L"Tap: back to the game", L"Toque: voltar ao jogo" };
    inline const Pair HintAdjust{ L"Adjust", L"Ajustar" }; // A takes a value: left and right change it then
    inline const Pair HintDone{ L"Done", L"Pronto" };
    inline const Pair HintOnOff{ L"Turn on or off", L"Ligar ou desligar" };
    inline const Pair HintChoose{ L"Choose", L"Escolher" };
    inline const Pair HintOpenApp{ L"Open in an app", L"Abrir em um app" }; // X on a capture: KOS Video or KOS Photos when installed, else Windows' own
    inline const Pair HintOther{ L"Previous or next", L"Anterior ou pr\u00F3ximo" }; // the shoulder buttons, in the viewer
    inline const Pair HintPlayClip{ L"Play", L"Reproduzir" };
    inline const Pair HintPause{ L"Pause", L"Pausar" };

    // the notices
    inline const Pair GameBarTitle{ L"The Game Bar opened too", L"A Game Bar abriu junto" };
    inline const Pair GameBarText{ L"It also answers the controller's logo button. KOS doesn't need it: you can close it now, and uninstall it so it doesn't open again.",
        L"Ela tamb\u00E9m responde ao bot\u00E3o do logo do controle. O KOS n\u00E3o precisa dela: d\u00E1 para fechar agora, e desinstalar para que n\u00E3o abra de novo." };
    inline const Pair GameBarClose{ L"Close the Game Bar", L"Fechar a Game Bar" };
    inline const Pair GameBarRemove{ L"Uninstall the Game Bar (recommended)", L"Desinstalar a Game Bar (recomendado)" };
    inline const Pair StuckTitle{ L"The game didn't close", L"O jogo n\u00E3o fechou" };
    inline const Pair StuckText{ L"It was asked to close 10 seconds ago and is still open. Forcing it ends its process: what it hasn't saved is lost.",
        L"Ele recebeu o pedido para fechar h\u00E1 10 segundos e continua aberto. For\u00E7ar o fechamento encerra o processo: o que n\u00E3o foi salvo se perde." };
    inline const Pair StuckWait{ L"Keep waiting", L"Continuar esperando" };
    inline const Pair StuckForce{ L"Force it to close", L"For\u00E7ar o fechamento" };
    inline const Pair DisplayTitle{ L"Keep the picture this way?", L"Manter a imagem assim?" };
    inline const Pair DisplayText{ L"If nobody answers, it goes back to how it was in %d s.", L"Se ningu\u00E9m responder, volta a como estava em %d s." };
    inline const Pair DisplayKeep{ L"Keep", L"Manter" };
    inline const Pair DisplayBackNow{ L"Go back now", L"Voltar agora" };

    // what a button did
    inline const Pair GameClosing{ L"Asking the game to close\u2026", L"Pedindo para o jogo fechar\u2026" };
    inline const Pair GameClosed{ L"The game was closed.", L"O jogo foi fechado." };
    inline const Pair ForceRefused{ L"Not forced: the game is in exclusive full screen right now, and ending it there can hang the display. Take it out of full screen first.",
        L"N\u00E3o for\u00E7ado: o jogo est\u00E1 em tela cheia exclusiva agora, e encerr\u00E1-lo assim pode travar a tela. Tire-o da tela cheia primeiro." };
    inline const Pair GameBarClosed{ L"The Game Bar was closed.", L"A Game Bar foi fechada." };
    inline const Pair GameBarRemoved{ L"The Game Bar was uninstalled.", L"A Game Bar foi desinstalada." };
    inline const Pair GameBarRemoveFailed{ L"The Game Bar couldn't be uninstalled.", L"N\u00E3o foi poss\u00EDvel desinstalar a Game Bar." };
    inline const Pair PlayFailed{ L"The game couldn't be started.", L"N\u00E3o foi poss\u00EDvel abrir o jogo." };
    inline const Pair CaptureFailed{ L"That one couldn't be opened.", L"N\u00E3o foi poss\u00EDvel abrir esse." };
    inline const Pair DisplayWentBack{ L"The picture went back to how it was.", L"A imagem voltou a como estava." };
    inline const Pair HoldNeedsGame{ L"Holding the logo button opens the overlay only with a game in front.", L"Segurar o bot\u00E3o do logo s\u00F3 abre o overlay com um jogo na frente." };
    inline const Pair ActionFailed{ L"That didn't work.", L"Isso n\u00E3o funcionou." };
    inline const Pair PinsFull{ L"KOS Start's pins are full (24): unpin something first.", L"Os fixados do KOS Start est\u00E3o cheios (24): tire um antes." };
}
