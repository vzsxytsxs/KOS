#pragma once
#include <atomic>
// Every text KOS Start shows, in English and Portuguese (Brazil), in one place: the shell's texts live with the shell's code.
// Each one is a Pair { L"English", L"Portugu\u00EAs" } (non-ASCII as \u escapes) with the same printf specifiers in both;
// KosToolbox.Core.Tests' KosStartTextTests reads this file and holds that. Call sites read Text::Name() (the current language's).
namespace KosStart::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, as UiLanguage reads it; never Windows' language). Read again each
    /// time the menu is refreshed (KosStart.cpp's ReadLanguage), so a change applies at the next open; the states worker reads it too.
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    inline const Pair SearchShort{ L"Search", L"Pesquisar" };
    inline const Pair SearchLong{ L"Search apps, settings and files", L"Pesquisar aplicativos, configura\u00E7\u00F5es e arquivos" };
    inline const Pair Pinned{ L"Pinned", L"Fixado" };
    inline const Pair AllApps{ L"All apps", L"Todos os aplicativos" };
    inline const Pair Back{ L"Back", L"Voltar" };
    inline const Pair Quick{ L"Quick", L"A\u00E7\u00F5es r\u00E1pidas" };
    inline const Pair Folders{ L"Folders", L"Pastas" };
    inline const Pair Recent{ L"Recent", L"Recentes" };
    inline const Pair RecentOff{ L"Recent files are off in Windows", L"Arquivos recentes est\u00E3o desligados no Windows" };
    inline const Pair RecentTurnOn{ L"Turn on", L"Ligar" };
    inline const Pair NoResults{ L"No results", L"Nenhum resultado" };
    inline const Pair FilesOff{ L"File search needs Windows Search indexing, which is off", L"Pesquisa de arquivos: a indexa\u00E7\u00E3o do Windows Search est\u00E1 desligada" }; // one line in the menu's width
    inline const Pair FilesTurnOn{ L"Turn on in KOS Toolbox", L"Ligar no KOS Toolbox" };
    inline const Pair Apps{ L"Apps", L"Aplicativos" };
    inline const Pair Settings{ L"Settings", L"Configura\u00E7\u00F5es" };
    inline const Pair FoldersGroup{ L"Folders", L"Pastas" };
    inline const Pair Files{ L"Files", L"Arquivos" };
    inline const Pair Pin{ L"Pin to Start", L"Fixar em Iniciar" };
    inline const Pair Unpin{ L"Unpin from Start", L"Desafixar de Iniciar" };
    inline const Pair AddFolder{ L"Add a folder", L"Adicionar uma pasta" };
    inline const Pair RemoveFolder{ L"Remove from Start", L"Remover de Iniciar" };
    inline const Pair PickFolder{ L"Add a folder to KOS Start", L"Adicionar uma pasta ao KOS Start" };
    inline const Pair Commands{ L"Command", L"Comando" };
    inline const Pair RunAdmin{ L"Run as administrator", L"Executar como administrador" };
    inline const Pair Games{ L"Games", L"Jogos" };
    inline const Pair GameDetail{ L"Game \u00B7 ", L"Jogo \u00B7 " }; // the detail is followed by the launcher's name

    // The taskbar apps' right-click menu.
    inline const Pair BarNoWindows{ L"No open windows", L"Nenhuma janela aberta" };
    inline const Pair BarClose{ L"Close window", L"Fechar janela" };
    inline const Pair BarCloseAllFormat{ L"Close all windows (%d)", L"Fechar todas as janelas (%d)" };
    inline const Pair BarEndTask{ L"End task", L"Finalizar tarefa" };
    inline const Pair BarEndDenied{ L"Can't end task: the app runs as administrator", L"N\u00E3o d\u00E1 para finalizar: o app est\u00E1 aberto como administrador" };
    inline const Pair JumpPinned{ L"Pinned", L"Fixados" };
    inline const Pair JumpRecent{ L"Recent", L"Recentes" };
    inline const Pair JumpFrequent{ L"Frequent", L"Frequentes" };
    inline const Pair JumpTasks{ L"Tasks", L"Tarefas" };
    inline const Pair JumpOpen{ L"Open", L"Abrir" };
    inline const Pair JumpRemove{ L"Remove from this list", L"Remover desta lista" };
    inline const Pair TaskbarPin{ L"Pin to taskbar", L"Fixar na barra de tarefas" };
    inline const Pair TaskbarUnpin{ L"Unpin from taskbar", L"Desafixar da barra de tarefas" };
    inline const Pair TaskbarFailed{ L"Couldn't change the taskbar's pins", L"N\u00E3o deu para mudar os fixados da barra" };

    inline const Pair Wifi{ L"Wi-Fi", L"Wi-Fi" };
    inline const Pair Bluetooth{ L"Bluetooth", L"Bluetooth" };
    inline const Pair Volume{ L"Volume", L"Volume" };
    inline const Pair KosState{ L"KOS state", L"Estado do KOS" };
    inline const Pair Gamemode{ L"Gamemode", L"Gamemode" };
    inline const Pair On{ L"On", L"Ligado" };
    inline const Pair Off{ L"Off", L"Desligado" };
    inline const Pair Muted{ L"Muted", L"Mudo" };
    inline const Pair NotAvailable{ L"Not available", L"Indispon\u00EDvel" };
    inline const Pair BluetoothOffInToolbox{ L"Bluetooth is off in KOS Toolbox", L"O Bluetooth est\u00E1 desligado no KOS Toolbox" };
    inline const Pair GamemodeNeedsGovernor{ L"Needs KOS Governor running", L"Requer o KOS Governor em execu\u00E7\u00E3o" };
    inline const Pair KosAsSet{ L"KOS state as set", L"Estado do KOS como definido" };
    inline const Pair KosNotChecked{ L"KOS state not checked", L"Estado do KOS n\u00E3o verificado" };
    inline const Pair KosWindowsChanged{ L"Windows changed since the last KOS check", L"O Windows mudou desde a \u00FAltima verifica\u00E7\u00E3o do KOS" };
    inline const Pair KosChangedFormat{ L"%d KOS settings changed", L"%d ajustes do KOS alterados" };

    inline const Pair Lock{ L"Lock", L"Bloquear" };
    inline const Pair SignOut{ L"Sign out", L"Sair" };
    inline const Pair Sleep{ L"Sleep", L"Suspender" };
    inline const Pair Restart{ L"Restart", L"Reiniciar" };
    inline const Pair ShutDown{ L"Shut down", L"Desligar" };
    inline const Pair Power{ L"Power", L"Energia" };

    // The quick panel (Panel.h).
    inline const Pair PanelNoOutput{ L"No sound output", L"Nenhuma sa\u00EDda de som" };
    inline const Pair PanelAppFormat{ L"%d app playing", L"%d app tocando" };
    inline const Pair PanelAppsFormat{ L"%d apps playing", L"%d apps tocando" };
    inline const Pair PanelGame{ L"Gamemode", L"Modo jogo" };
    inline const Pair PanelMic{ L"Microphone", L"Microfone" };
    inline const Pair PanelHdr{ L"HDR", L"HDR" };
    inline const Pair PanelVpn{ L"VPN", L"VPN" };
    inline const Pair PanelNight{ L"Night light", L"Luz noturna" };
    inline const Pair PanelTimeFormat{ L"%d h %d min", L"%d h %d min" };
    inline const Pair PanelCharging{ L"Plugged in", L"Na tomada" };
    inline const Pair PanelOwnScreen{ L"Built-in display", L"Tela integrada" };
    inline const Pair PanelScreenName{ L"Display", L"Tela" };
    inline const Pair PanelSound{ L"Sound", L"Som" };
    inline const Pair PanelOutput{ L"Output", L"Sa\u00EDda" };
    inline const Pair PanelAppVolume{ L"Volume by app", L"Volume por app" };
    inline const Pair PanelAppOutFormat{ L"Output of %ls", L"Sa\u00EDda de %ls" };
    inline const Pair PanelAppDefault{ L"Windows default", L"Padr\u00E3o do Windows" };
    inline const Pair PanelAppDefaultHow{ L"Follows the output chosen for the PC", L"Segue a sa\u00EDda escolhida para o PC" };
    inline const Pair PanelSilent{ L"No app is playing sound now.", L"Nenhum app est\u00E1 tocando som agora." };
    inline const Pair PanelMoreSound{ L"More sound settings", L"Mais op\u00E7\u00F5es de som" };
    inline const Pair PanelConnected{ L"Connected", L"Conectado" };
    inline const Pair PanelPaired{ L"Paired", L"Pareado" };
    inline const Pair PanelConnecting{ L"Connecting\u2026", L"Conectando\u2026" };
    inline const Pair PanelDisconnecting{ L"Disconnecting\u2026", L"Desconectando\u2026" };
    inline const Pair PanelPairedFormat{ L"%d paired", L"%d pareados" };
    inline const Pair PanelAddDevice{ L"Add device", L"Adicionar dispositivo" };
    inline const Pair PanelBtOff{ L"Turn Bluetooth on to see the devices.", L"Ligue o Bluetooth para ver os dispositivos." };
    inline const Pair PanelBtNone{ L"This PC has no Bluetooth.", L"Este PC n\u00E3o tem Bluetooth." };
    inline const Pair PanelBtLocked{ L"Turned off by KOS", L"Desligado pelo KOS" };
    inline const Pair PanelBtLockedHow{ L"To use Bluetooth again, turn it on in KOS Toolbox.", L"Para usar o Bluetooth de novo, ligue-o no KOS Toolbox." };
    inline const Pair PanelOpenToolbox{ L"Open KOS Toolbox", L"Abrir o KOS Toolbox" };

    // The clock's calendar (Calendar.h), in the language of Windows' regional format.
    inline const Pair CalendarToday{ L"Today", L"Hoje" };
    inline const Pair CalendarInOne{ L"in %d day", L"daqui a %d dia" };
    inline const Pair CalendarInFormat{ L"in %d days", L"daqui a %d dias" };
    inline const Pair CalendarAgoOne{ L"%d day ago", L"h\u00E1 %d dia" };
    inline const Pair CalendarAgoFormat{ L"%d days ago", L"h\u00E1 %d dias" };

    // KOS's notifications (Notices.h).
    inline const Pair Notices{ L"Notifications", L"Notifica\u00E7\u00F5es" };
    inline const Pair NoticesClear{ L"Clear", L"Limpar" };
    inline const Pair NoticesNone{ L"Nothing new here.", L"Nada novo por aqui." };
    inline const Pair NoticesNoEngine{ L"KOS Engine isn't running.", L"O KOS Engine n\u00E3o est\u00E1 aberto." };
    inline const Pair NoticesByGame{ L"Do Not Disturb is on until gamemode ends.", L"N\u00E3o perturbe ligado at\u00E9 o modo jogo acabar." };
    inline const Pair NoticesQuietKos{ L"Only KOS's own stay off the screen.", L"S\u00F3 os do KOS deixam de aparecer na tela." };
    inline const Pair NoticesWindowsOff{ L"Other apps' don't come in: Notifications is off in KOS Toolbox (Tweaks, System).", L"Os dos outros apps n\u00E3o chegam: Notifica\u00E7\u00F5es est\u00E1 desligado no KOS Toolbox (Ajustes, Sistema)." };
    inline const Pair NoticesUnreadable{ L"Other apps' can't be read on this Windows.", L"Os dos outros apps n\u00E3o podem ser lidos neste Windows." };
    inline const Pair NoticeOpen{ L"Open", L"Abrir" };

    // The phone's panel (PhonePanel.h).
    inline const Pair PhoneTitle{ L"Phone", L"Celular" };
    inline const Pair PhoneConnected{ L"Connected over Wi-Fi", L"Conectado pelo Wi-Fi" };
    inline const Pair PhoneCharging{ L"Charging", L"Carregando" };
    inline const Pair PhoneFullFormat{ L"Charging, full in %d min", L"Carregando, cheio em %d min" };
    inline const Pair PhoneFullHoursFormat{ L"Charging, full in about %d h", L"Carregando, cheio em cerca de %d h" };
    inline const Pair PhoneFind{ L"Find", L"Achar" };
    inline const Pair PhoneStop{ L"Stop", L"Parar" };
    inline const Pair PhoneSilence{ L"Silence", L"Sil\u00EAncio" };
    inline const Pair PhoneNotes{ L"Notifications", L"Notifica\u00E7\u00F5es" };
    inline const Pair PhoneClear{ L"Clear all", L"Limpar todas" };
    inline const Pair PhoneNoNotes{ L"No notifications.", L"Nenhuma notifica\u00E7\u00E3o." };
    inline const Pair PhoneHeldOne{ L"1 held back", L"1 guardada" };
    inline const Pair PhoneHeldFormat{ L"%d held back", L"%d guardadas" };
    inline const Pair PhoneHeldHow{ L"They show when gamemode turns off.", L"Aparecem quando o modo jogo desligar." };
    inline const Pair PhoneReply{ L"Reply", L"Responder" };
    inline const Pair PhoneSend{ L"Send", L"Enviar" };
    inline const Pair PhoneSent{ L"Sent.", L"Enviado." };
    inline const Pair PhoneFailed{ L"The phone couldn't do that.", L"O celular n\u00E3o conseguiu fazer isso." };
    inline const Pair PhoneDndKept{ L"Do Not Disturb was turned on in the phone itself: turn it off there.", L"O N\u00E3o perturbe foi ligado no pr\u00F3prio celular: desligue-o l\u00E1." };
    inline const Pair PhoneFile{ L"File", L"Arquivo" };
    inline const Pair PhonePaste{ L"Paste there", L"Colar l\u00E1" };
    inline const Pair PhonePhotos{ L"Recent photos", L"Fotos recentes" };
    inline const Pair PhonePick{ L"Send to the phone", L"Enviar para o celular" };
    inline const Pair PhoneDrop{ L"Drop to send to the phone", L"Solte para enviar ao celular" };
    inline const Pair PhoneFileSent{ L"Sent: it is in Downloads\u203AKOS on the phone.", L"Enviado: est\u00E1 em Downloads\u203AKOS no celular." };
    inline const Pair PhoneFileFailed{ L"The file wasn't sent.", L"O arquivo n\u00E3o foi enviado." };
    inline const Pair PhoneFileBig{ L"Too big: files of up to 2 GB can be sent.", L"Grande demais: d\u00E1 para enviar arquivos de at\u00E9 2 GB." };
    inline const Pair PhonePhotoSaved{ L"Saved in Pictures\u203AKOS.", L"Salva em Imagens\u203AKOS." };
    inline const Pair PhonePhotoFailed{ L"The photo wasn't saved.", L"A foto n\u00E3o foi salva." };
    inline const Pair PhoneClipSent{ L"The text copied here is on the phone's clipboard.", L"O texto copiado aqui est\u00E1 na \u00E1rea de transfer\u00EAncia do celular." };
    inline const Pair PhoneClipNone{ L"No text is copied on this PC.", L"Nenhum texto copiado neste PC." };
    inline const Pair PhoneClipLong{ L"That text is too long: up to 20,000 characters.", L"Esse texto \u00E9 longo demais: at\u00E9 20.000 caracteres." };
    inline const Pair PhoneTextHere{ L"Text from the phone copied here.", L"Texto do celular copiado aqui." };
    inline const Pair PhoneTextFailed{ L"The phone's text couldn't be copied.", L"N\u00E3o deu para copiar o texto do celular." };
    inline const Pair PhoneCallFormat{ L"%ls is calling", L"%ls est\u00E1 ligando" };
    inline const Pair PhoneCallNobody{ L"The phone is ringing", L"O celular est\u00E1 tocando" };
    inline const Pair PhoneCallHow{ L"Answer and talk on the phone.", L"Atenda e fale no celular." };
    inline const Pair PhoneCallHush{ L"Silence", L"Silenciar" };
    inline const Pair PhoneCallHushed{ L"Silenced", L"Silenciado" };
    inline const Pair PhoneCallDecline{ L"Decline", L"Recusar" };
    inline const Pair PhonePlaying{ L"Playing on the phone", L"Tocando no celular" };

    /// Name as Windows calls the page in each language; the search finds a page by either language's name or keywords, whatever
    /// the language shown (the search doesn't fold accents: the Portuguese keywords repeat accented words without them).
    struct Setting { Pair Name; const wchar_t* Uri; Pair Keys; };
    /// Windows settings the search finds (ms-settings: pages; opening one never leaves the PC).
    inline const Setting SettingsPages[] = {
        { { L"Bluetooth & devices", L"Bluetooth e dispositivos" }, L"ms-settings:bluetooth", { L"bluetooth bt devices pair", L"dispositivos parear emparelhar" } },
        { { L"Display", L"Tela" }, L"ms-settings:display", { L"screen monitor resolution refresh hz scale", L"monitor resolu\u00E7\u00E3o resolucao taxa de atualiza\u00E7\u00E3o atualizacao escala" } },
        { { L"Sound", L"Som" }, L"ms-settings:sound", { L"audio output input volume speakers microphone", L"\u00E1udio audio sa\u00EDda saida entrada alto-falantes microfone" } },
        { { L"Wi-Fi", L"Wi-Fi" }, L"ms-settings:network-wifi", { L"wifi wireless network", L"rede sem fio" } },
        { { L"Network & internet", L"Rede e Internet" }, L"ms-settings:network", { L"ethernet internet proxy vpn", L"rede conex\u00E3o conexao" } },
        { { L"Windows Update", L"Windows Update" }, L"ms-settings:windowsupdate", { L"update patch", L"atualiza\u00E7\u00E3o atualizacao" } },
        { { L"Default apps", L"Aplicativos padr\u00E3o" }, L"ms-settings:defaultapps", { L"browser default open with", L"navegador padr\u00E3o padrao abrir com" } },
        { { L"Installed apps", L"Aplicativos instalados" }, L"ms-settings:appsfeatures", { L"uninstall programs apps", L"desinstalar programas" } },
        { { L"Mouse", L"Mouse" }, L"ms-settings:mousetouchpad", { L"pointer sensitivity cursor", L"ponteiro sensibilidade" } },
        { { L"Keyboard", L"Teclado" }, L"ms-settings:keyboard", { L"typing language input", L"digita\u00E7\u00E3o digitacao idioma entrada" } },
        { { L"Power & battery", L"Energia e bateria" }, L"ms-settings:powersleep", { L"energy sleep battery", L"suspender" } },
        { { L"Graphics", L"Gr\u00E1ficos" }, L"ms-settings:display-advancedgraphics", { L"gpu hags vrr", L"graficos placa de v\u00EDdeo video" } },
        { { L"Game Mode", L"Modo de Jogo" }, L"ms-settings:gaming-gamemode", { L"game gaming", L"jogos" } },
        { { L"Personalization", L"Personaliza\u00E7\u00E3o" }, L"ms-settings:personalization", { L"background wallpaper theme colors", L"personalizacao plano de fundo papel de parede tema cores" } },
        { { L"Taskbar", L"Barra de tarefas" }, L"ms-settings:taskbar", { L"tray start", L"bandeja iniciar" } },
        { { L"Date & time", L"Data e hora" }, L"ms-settings:dateandtime", { L"clock time zone", L"rel\u00F3gio relogio fuso hor\u00E1rio horario" } },
        { { L"Storage", L"Armazenamento" }, L"ms-settings:storagesense", { L"disk space cleanup", L"disco espa\u00E7o espaco limpeza" } },
        { { L"Notifications", L"Notifica\u00E7\u00F5es" }, L"ms-settings:notifications", { L"alerts focus", L"notificacoes alertas foco n\u00E3o incomodar nao" } },
        { { L"Privacy & security", L"Privacidade e seguran\u00E7a" }, L"ms-settings:privacy", { L"permissions camera location", L"seguranca permiss\u00F5es permissoes c\u00E2mera camera localiza\u00E7\u00E3o localizacao" } },
        { { L"Accounts", L"Contas" }, L"ms-settings:yourinfo", { L"user account sign-in", L"usu\u00E1rio usuario conta entrar" } },
        { { L"About", L"Sobre" }, L"ms-settings:about", { L"system pc name specs version", L"sistema nome do pc especifica\u00E7\u00F5es especificacoes vers\u00E3o versao" } },
        { { L"Printers & scanners", L"Impressoras e scanners" }, L"ms-settings:printers", { L"print printer scanner", L"imprimir impressora" } },
    };
}
