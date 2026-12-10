namespace KosToolbox.Core.Text;

public static partial class Txt
{
    public static string PageDebloat => "Debloat"; // the word Brazilian users know; "Limpeza" is Storage › Cleanup
    public static string PageDebloatSubtitle => L("Telemetry, ads and extras of the installed apps, read from each app on every visit.", "Telemetria, anúncios e extras dos aplicativos instalados, lidos de cada aplicativo a cada visita.");
    public static string DebloatIntro => L("Ticking a box runs that function right away; unticking undoes it, when it can be undone. App updates can bring things back: the boxes are read from the app every time. Click a function's line to see what it does.",
        "Marcar uma caixa executa a função na hora; desmarcar a desfaz, quando dá para desfazer. Atualizações do aplicativo podem trazer coisas de volta: as caixas são lidas do aplicativo toda vez. Clique na linha de uma função para ver o que ela faz.");
    public static string DebloatReadNote => L("Read from each app on every visit", "Lido de cada aplicativo a cada visita");
    public static string DebloatAppliedCount(int n, int m) => L($"{n} of {m} applied", $"{n} de {m} aplicadas");
    public static string DebloatFunctionCount(int n) => n == 1 ? L("1 function", "1 função") : L($"{n} functions", $"{n} funções");
    public static string DebloatPresets => L("Presets", "Predefinições");
    public static string DebloatFunctions => L("Functions", "Funções");
    public static string DebloatNoApps => L("None of the supported apps is installed: Discord, Spotify, Chrome, Brave, Firefox, LibreWolf, Thorium or OBS Studio.", "Nenhum dos aplicativos suportados está instalado: Discord, Spotify, Chrome, Brave, Firefox, LibreWolf, Thorium ou OBS Studio.");
    public static string DebloatApplying => L("Applying…", "Aplicando…");
    public static string DebloatUndoing => L("Undoing…", "Desfazendo…");
    public static string DebloatDone => L("Done.", "Pronto.");
    public static string DebloatConfirmed => L("Applied and confirmed.", "Aplicado e confirmado.");
    public static string DebloatUndone => L("Undone and confirmed.", "Desfeito e confirmado.");
    public static string DebloatNotConfirmed => L("The change ran, but reading it back doesn't show it applied.", "A mudança foi executada, mas a releitura não mostra que ela foi aplicada.");
    public static string DebloatClosesApp => L("Closes the app first.", "Fecha o aplicativo antes.");
    public static string DebloatHeader(string name, string? version) => string.IsNullOrWhiteSpace(version) ? name : $"{name} · {version}";
    public static string DebloatNotFound(string name) => L($"{name} wasn't found.", $"{name} não foi encontrado.");
    public static string DebloatOpenUnelevated => L("This option changes your own user's files, so it doesn't run as administrator. Close the toolbox and open it normally.", "Esta opção muda os arquivos do seu próprio usuário, então não roda como administrador. Feche o Toolbox e abra-o normalmente.");
    public static string DebloatStillOpen(string name) => L($"{name} is still open. Close it and try again.", $"{name} ainda está aberto. Feche-o e tente de novo.");
    public static string DebloatIsLink(string path) => L($"{path} is a link; it was left alone.", $"{path} é um link; foi deixado como está.");

    public static string DebloatLocales => L("Keep only the English language", "Manter só o idioma inglês");
    public static string DebloatLocalesInfo => L("Deletes the other language files from the app.", "Exclui os arquivos dos outros idiomas do aplicativo.");
    public static string DebloatAutostart => L("Don't start with Windows", "Não iniciar com o Windows");

    // ---------- Discord ----------
    public static string DiscordRpc => L("Remove Rich Presence (RPC)", "Remover Rich Presence (RPC)");
    public static string DiscordRpcInfo => L("Deletes the discord_rpc module: games stop showing up as your activity.", "Exclui o módulo discord_rpc: os jogos deixam de aparecer como sua atividade.");
    public static string DiscordKrisp => L("Remove noise suppression (Krisp)", "Remover supressão de ruído (Krisp)");
    public static string DiscordKrispInfo => L("Deletes the discord_krisp module.", "Exclui o módulo discord_krisp.");
    public static string DiscordOverlay => L("Remove the in-game overlay", "Remover o overlay no jogo");
    public static string DiscordOverlayInfo => L("Deletes the discord_overlay2, discord_desktop_overlay and discord_hook modules.", "Exclui os módulos discord_overlay2, discord_desktop_overlay e discord_hook.");
    public static string DiscordModules => L("Remove other optional modules", "Remover outros módulos opcionais");
    public static string DiscordModulesInfo => L("Deletes cloud sync, dispatch, erlpack, game utils, media and spellcheck.", "Exclui cloud sync, dispatch, erlpack, game utils, media e spellcheck.");
    public static string DiscordFiles => L("Remove unused files", "Remover arquivos não usados");
    public static string DiscordFilesInfo => L("Deletes the update packages and logs, the game SDK, the crash reporter DLL and the Xbox network file.", "Exclui os pacotes e logs de atualização, o SDK de jogos, a DLL do relatório de falhas e o arquivo de rede do Xbox.");
    public static string DiscordCache => L("Clear caches and logs", "Limpar caches e logs");
    public static string DiscordCacheInfo => L("Deletes logs, crash reports and the caches in %AppData%. Discord rebuilds them.", "Exclui logs, relatórios de falhas e os caches em %AppData%. O Discord os recria.");
    public static string DiscordAutostartInfo => L("Removes the startup entry and turns off Open on startup in Discord's settings.", "Remove a entrada de inicialização e desliga Abrir ao iniciar nas configurações do Discord.");
    public static string DiscordHwAccel => L("Turn off hardware acceleration", "Desligar a aceleração de hardware");
    public static string DiscordHwAccelInfo => L("Sets the option in settings.json; the other settings stay.", "Define a opção em settings.json; as outras configurações ficam.");
    public static string DiscordOpenAsar => L("Install OpenAsar", "Instalar o OpenAsar");
    public static string DiscordOpenAsarInfo => L("Replaces Discord's app.asar with OpenAsar (latest nightly from its GitHub), with its self-update off: running this again gets the newest. Undo brings the original back.",
        "Substitui o app.asar do Discord pelo OpenAsar (o nightly mais recente do GitHub dele), com a autoatualização desligada: executar de novo pega o mais novo. Desfazer traz o original de volta.");
    public static string DiscordVencord => L("Install Vencord", "Instalar o Vencord");
    public static string DiscordVencordInfo => L("Runs Vencord's own installer from its latest GitHub release.", "Executa o próprio instalador do Vencord, da release mais recente no GitHub dele.");
    public static string DiscordShortcut => L("Desktop shortcut without the updater", "Atalho na área de trabalho sem o atualizador");
    public static string DiscordShortcutInfo => L("Creates a shortcut straight to Discord.exe, so opening it doesn't run the updater. It stops working when Discord updates to a new folder.",
        "Cria um atalho direto para o Discord.exe, para que abrir não execute o atualizador. Ele para de funcionar quando o Discord se atualiza para uma pasta nova.");
    public static string DiscordStartup => L("Debloat at startup, hidden", "Limpar ao iniciar, oculto");
    public static string DiscordStartupInfo => L("At every sign-in, with no window: removes what a Discord update brought back (optional modules, unused files, caches, other languages, plus RPC, Krisp or the overlay if you removed them) and opens Discord minimized to the tray.",
        "A cada entrada, sem janela: remove o que uma atualização do Discord trouxe de volta (módulos opcionais, arquivos não usados, caches, outros idiomas, e também RPC, Krisp ou o overlay se você os removeu) e abre o Discord minimizado na bandeja.");
    public static string DiscordStartupNeedsProgramFiles => L("This option runs the toolbox at every sign-in, so it needs the toolbox installed in Program Files.", "Esta opção executa o Toolbox a cada entrada, então ele precisa estar instalado em Program Files.");
    public static string DiscordPresetNoKrisp => L("Debloat, remove noise suppression", "Limpar, remover supressão de ruído");
    public static string DiscordPresetNoKrispInfo => L("Optional modules with Krisp, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut.",
        "Módulos opcionais com o Krisp, arquivos não usados, caches, inicialização automática, só inglês, OpenAsar, aceleração de hardware desligada e o atalho na área de trabalho.");
    public static string DiscordPresetKeepKrisp => L("Debloat, keep noise suppression", "Limpar, manter supressão de ruído");
    public static string DiscordPresetKeepKrispInfo => L("Optional modules, unused files, caches, autostart, English only, OpenAsar, hardware acceleration off and the desktop shortcut. Krisp stays.",
        "Módulos opcionais, arquivos não usados, caches, inicialização automática, só inglês, OpenAsar, aceleração de hardware desligada e o atalho na área de trabalho. O Krisp fica.");
    public static string DiscordClientModWarning => L("Modified Discord clients are against Discord's terms of service and a Discord update can undo them.", "Clientes modificados do Discord violam os termos de serviço do Discord, e uma atualização do Discord pode desfazê-los.");
    public static string DiscordOpenAsarInvalid => L("The downloaded file isn't OpenAsar; Discord wasn't changed.", "O arquivo baixado não é o OpenAsar; o Discord não foi mudado.");
    public static string DiscordNoStockAsar => L("The original app.asar wasn't saved here. Reinstall Discord to get it back.", "O app.asar original não foi salvo aqui. Reinstale o Discord para recuperá-lo.");
    public static string DiscordSettingsUnreadable(string path, string error) => L($"{path} can't be read, so it wasn't changed: {error}", $"{path} não pode ser lido, então não foi mudado: {error}");
    public static string DiscordVencordFailed(int code, string output) => L($"Vencord's installer ended with code {code}: {output.Trim()}", $"O instalador do Vencord terminou com o código {code}: {output.Trim()}");

    // ---------- Spotify ----------
    public static string SpotifyUpdates => L("Block updates", "Bloquear atualizações");
    public static string SpotifyUpdatesInfo => L("Empties the folder where Spotify downloads updates and denies access to it.", "Esvazia a pasta onde o Spotify baixa atualizações e nega o acesso a ela.");
    public static string SpotifyUpdatesWarning => L("Spotify won't update anymore, including security fixes, until you undo this.", "O Spotify não vai mais se atualizar, nem com correções de segurança, até você desfazer isto.");
    public static string SpotifyAutostartInfo => L("Removes Spotify's startup entry.", "Remove a entrada de inicialização do Spotify.");
    public static string SpotifyHelpers => L("Remove the migrator and startup task", "Remover o migrador e a tarefa de inicialização");
    public static string SpotifyHelpersInfo => L("Deletes SpotifyMigrator.exe and SpotifyStartupTask.exe.", "Exclui SpotifyMigrator.exe e SpotifyStartupTask.exe.");
    public static string SpotifyRuntime => L("Remove unused runtime files", "Remover arquivos de runtime não usados");
    public static string SpotifyRuntimeInfo => L("Deletes the crash reporter, the Direct3D and Vulkan runtime files and the extra resource packs.", "Exclui o relatório de falhas, os arquivos de runtime do Direct3D e do Vulkan e os pacotes de recursos extras.");

    // ---------- browsers ----------
    public static string BrowserUpdater => L("Remove the updater", "Remover o atualizador");
    public static string BrowserUpdaterInfo => L("Deletes the update services, scheduled tasks and folders.", "Exclui os serviços, as tarefas agendadas e as pastas de atualização.");
    public static string BrowserUserUpdate => L("Remove the update folder of your user", "Remover a pasta de atualização do seu usuário");
    public static string BrowserUserUpdateInfo => L(@"Deletes %LocalAppData%\BraveSoftware\Update.", @"Exclui %LocalAppData%\BraveSoftware\Update.");
    public static string BrowserFiles => L("Remove unused files", "Remover arquivos não usados");
    public static string BrowserFilesInfo => L("Deletes crash reporters, helpers and runtime files the browser doesn't need. A browser update brings them back.", "Exclui relatórios de falhas, auxiliares e arquivos de runtime de que o navegador não precisa. Uma atualização do navegador os traz de volta.");
    public static string BrowserNoUpdatesWarning => L("The browser no longer updates by itself, including security fixes. Reinstall it to update.", "O navegador não se atualiza mais sozinho, nem com correções de segurança. Reinstale-o para atualizar.");
    public static string PolicyDescription(string info, int count) => L($"{info} {count} {(count == 1 ? "policy" : "policies")}; takes effect when the browser restarts.", $"{info} {count} {(count == 1 ? "política" : "políticas")}; vale quando o navegador reinicia.");
    public static string PolicyAi => L("Turn off AI features", "Desligar recursos de IA");
    public static string PolicyAiInfo => L("Generative AI, writing help, Lens and AI chat.", "IA generativa, ajuda para escrever, Lens e chat com IA.");
    public static string PolicyTelemetry => L("Turn off telemetry and reporting", "Desligar telemetria e relatórios");
    public static string PolicyTelemetryInfo => L("Usage reports, surveys, field trials and reporting to the cloud.", "Relatórios de uso, pesquisas, testes de campo e relatórios para a nuvem.");
    public static string PolicyAds => L("Turn off ads, promotions and extras", "Desligar anúncios, promoções e extras");
    public static string PolicyAdsInfo => L("Privacy Sandbox, promotions, shopping, cast and the browser's own extras.", "Privacy Sandbox, promoções, compras, transmissão e os extras do próprio navegador.");
    public static string PolicyPerformance => L("Background and network behavior", "Comportamento em segundo plano e de rede");
    public static string PolicyPerformanceInfo => L("No running in the background or prediction; sets efficiency modes and DNS.", "Sem rodar em segundo plano nem previsão; define os modos de eficiência e o DNS.");
    public static string PolicyStartup => L("Search, home page and startup", "Pesquisa, página inicial e inicialização");
    public static string PolicyStartupInfo => L("Sets Google as the search engine and home page, and forces safe search.", "Define o Google como mecanismo de pesquisa e página inicial, e força a pesquisa segura.");
    public static string PolicyPermissions => L("Site permission defaults", "Padrões de permissão dos sites");
    public static string PolicyPermissionsInfo => L("Location, notifications, USB, Bluetooth and similar.", "Localização, notificações, USB, Bluetooth e afins.");
    public static string PolicyExtensions => L("Extensions", "Extensões");
    public static string PolicyExtensionsInfo => L("Allows Manifest V2 and, in Chrome, force-installs uBlock Origin (with its settings), Return YouTube Dislike, Ruffle, I don't care about cookies, and the store ids dcmllfkiihingappljlkffafnlhdpbai and oobhedhmcdceknhbgjaeikeoaphaajlf. Force-installed extensions can't be removed by hand; Undo removes them.",
        "Permite o Manifest V2 e, no Chrome, força a instalação do uBlock Origin (com as configurações dele), Return YouTube Dislike, Ruffle, I don't care about cookies e dos ids da loja dcmllfkiihingappljlkffafnlhdpbai e oobhedhmcdceknhbgjaeikeoaphaajlf. Extensões com instalação forçada não podem ser removidas à mão; Desfazer as remove.");
    public static string PolicyUpdate => L("Update policies", "Políticas de atualização");
    public static string PolicyUpdateInfo => L("Limits Google Update and moves Chrome to the extended channel.", "Limita o Google Update e move o Chrome para o canal estendido.");
    public static string PolicySecurity => L("Turn off security protections", "Desligar proteções de segurança");
    public static string PolicySecurityInfo => L("Safe Browsing, password leak checks, download restrictions, HTTPS upgrades and sandbox hardening.", "Navegação segura, verificação de vazamento de senhas, restrições de download, upgrade para HTTPS e reforço do sandbox.");
    public static string PolicySecurityWarning => L("The browser no longer warns about dangerous sites and downloads, and its sandbox is weaker.", "O navegador não avisa mais sobre sites e downloads perigosos, e o sandbox dele fica mais fraco.");
    public static string PolicyOther => L("Other browser behavior", "Outros comportamentos do navegador");
    public static string PolicyOtherInfo => L("Guest mode, printing, spellcheck, the address bar and compatibility switches.", "Modo visitante, impressão, verificação ortográfica, a barra de endereços e opções de compatibilidade.");

    // ---------- OBS ----------
    public static string ObsProfileTitle => L("Create a profile", "Criar um perfil");
    public static string ObsProfileInfo => L("Streaming and recording profile with replay buffer on F9. It becomes the active profile; the others stay. Closes OBS first.", "Perfil de transmissão e gravação com o replay buffer no F9. Ele vira o perfil ativo; os outros ficam. Fecha o OBS antes.");
    public static string ObsResolution => L("Resolution", "Resolução");
    public static string ObsFps => "FPS";
    public static string ObsEncoderLabel => L("Encoder", "Codificador");
    public static string ObsCreateProfile => L("Create profile", "Criar perfil");
    public static string ObsCustomFps => L("Custom", "Personalizado");
    public static string ObsEncoderNvenc => "NVIDIA NVENC";
    public static string ObsEncoderAmf => "AMD AMF";
    public static string ObsEncoderQsv => "Intel Quick Sync";
    public static string ObsInvalidProfile => L("That resolution or frame rate isn't valid. FPS must be a whole number from 1 to 1000.", "Essa resolução ou taxa de quadros não é válida. O FPS precisa ser um número inteiro de 1 a 1000.");
    public static string ObsActiveProfile(string? name) => name is null ? L("No active profile found.", "Nenhum perfil ativo encontrado.") : L($"Active profile: {name}", $"Perfil ativo: {name}");
    public static string ObsProfileCreated(string name) => L($"Profile {name} created and active.", $"Perfil {name} criado e ativo.");
    public static string ObsPrefs => L("Turn off auto-update and audio ducking", "Desligar a atualização automática e o ducking de áudio");
    public static string ObsPrefsInfo => L("Sets both in OBS's global.ini.", "Define os dois no global.ini do OBS.");
    public static string ObsScene => L("Create a scene collection with a mic noise gate", "Criar uma coleção de cenas com noise gate no microfone");
    public static string ObsSceneInfo => L("New collection named KOS with desktop audio and the mic with a noise gate. It becomes the active one; other collections stay.", "Nova coleção chamada KOS com o áudio da área de trabalho e o microfone com noise gate. Ela vira a ativa; as outras coleções ficam.");
    public static string ObsTheme => L("Fluent Dark (Grey) theme", "Tema Fluent Dark (Grey)");
    public static string ObsThemeInfo => L("Downloads the theme from the OBS forum into your OBS themes folder and selects it. Unticking goes back to OBS's default theme.", "Baixa o tema do fórum do OBS para a sua pasta de temas do OBS e o seleciona. Desmarcar volta ao tema padrão do OBS.");
    public static string ObsThemeInvalid => L("The download doesn't contain the theme; OBS wasn't changed.", "O download não contém o tema; o OBS não foi mudado.");
    public static string ObsReplay => L("Start with Windows with the replay buffer", "Iniciar com o Windows com o replay buffer");
    public static string ObsReplayInfo => L("OBS opens minimized to the tray with the replay buffer on.", "O OBS abre minimizado na bandeja com o replay buffer ligado.");
}
