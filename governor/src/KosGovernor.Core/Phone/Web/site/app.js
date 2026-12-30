// KOS web client: the page KOS Engine serves to phones on the local network (docs/phone-api.md, protocol version 3).
// Rules this file keeps: text from the PC goes into the page only as text (textContent, text nodes, alt, aria-label), images only as
// checked base64 data URLs, nothing is loaded from anywhere but this page's own origin, and the token lives only in localStorage.
"use strict";
(() => {
  // ---- Texts (English and Portuguese (Brazil), as the Android app words them) ----
  const STR = {
    en: {
      app_name: "KOS", tab_pc: "PC", tab_gamemode: "Gamemode", tab_deck: "Deck", deck_tab_games: "Games", deck_tab_sound: "Sound",
      deck_hold_hint: "Hold to force close", deck_games_count: "%1 games",
      link_online: "Connected", link_connecting: "Connecting…", link_retrying: "Reconnecting…", link_off: "Not connected",
      settings: "Settings", settings_forget_help: "Forget this PC deletes the pairing in this browser; revoke it in KOS Toolbox too.",
      settings_forget: "Forget this PC", close: "Close",
      pair_title: "Pair with your PC",
      pair_help: "In KOS Toolbox, open Settings › Phone › iPhone (web page) and choose Pair iPhone: after the certificate check it shows a code. Type it here. Phone and PC must be on the same network.",
      pair_code: "Pairing code", pair_name: "Name of this phone", pair_button: "Pair",
      msg_not_a_code: "That isn't a KOS pairing code: 10 letters and digits, as KOS Toolbox shows it.",
      msg_saving_clip: "Saving a clip on the PC.",
      msg_no_answer: "The PC didn't answer: same network? Is the phone API on in the toolbox?",
      msg_access_ended: "This phone's access ended (expired or revoked): pair it again from the toolbox.",
      msg_code_used: "That code is wrong, was used or has expired: make a new code in the toolbox.",
      msg_full: "The PC already has as many phones as it allows: revoke one in the toolbox.",
      msg_refused: "The PC refused (%1).", msg_lost: "The connection to the PC was lost.",
      alert_gpu_hot: "GPU at %1 °C: it's running hot.", alert_cpu_hot: "CPU at %1 °C: it's running hot.",
      alert_game_hung: "%1 isn't responding.", alert_the_game: "The game",
      pc_no_game: "No game in front", label_fps: "FPS", pc_frame_time: "frame time",
      gamemode_turning_on: "Turning gamemode on…", gamemode_turning_off: "Turning gamemode off…",
      gamemode_on: "Gamemode on", gamemode_off: "Gamemode off", gamemode_game_profile: "%1 · this game's profile",
      label_cpu: "CPU", label_gpu: "GPU", label_ram: "RAM", label_vram: "VRAM", label_cpu_number: "CPU %1", pc_gpu_clock: "GPU clock",
      hold_description: "%1: hold for a second", power_title: "Power", power_help: "Hold a button for a second.",
      power_shutdown: "Shut down", power_restart: "Restart", power_sleep: "Sleep", power_lock: "Lock",
      clip_button: "Save clip", clip_help: "The PC keeps the last seconds of the game: this saves them as a video on the PC.",
      typing_title: "Write on the PC", typing_send: "Send",
      shot_pending: "Taking a screenshot…", shot_button: "Screenshot", shot_description: "The PC's screenshot",
      session_ended: "Session ended", session_played: "Played", session_minutes: "%1 min", session_fps: "Average FPS",
      session_low1: "1 % low", session_cpu: "CPU average", session_gpu: "GPU average",
      gamemode_tab_director: "Director", gamemode_tab_options: "Options",
      director_idle: "Not directing a game now: it directs the game in front once one runs.",
      director_off: "The thread director runs while gamemode is on.", director_directing: "Directing %1",
      director_summary_one: "CPU %1, %2 thread on its own core, game load %3 %",
      director_summary_other: "CPU %1, %2 threads on their own core, game load %3 %",
      director_widened: "Widened to all cores while the game is this busy", director_widens_at: "Widens to all cores at %1 % for %2 s",
      director_threads: "Game threads", director_thread_id: "Thread %1", director_other_programs: "Other programs",
      director_moved: "Moved off the game's cores: %1", director_lowered: "Realtime lowered: %1", director_history: "Last decisions",
      core_thread: "Thread", core_game: "Game", core_avoided: "Avoided", core_free: "Kept free", core_other: "Other", core_compositor: "Compositor",
      options_waiting: "The PC hasn't sent its options yet.", options_offline: "Connect to the PC to change its options.",
      heavy_auto: "Auto", options_held: "Held off by anti-cheat compatibility",
      options_footer: "Saved on the PC as KOS Governor saves them; what gamemode changes is put back when it turns off.",
      option_about: "About %1",
      deck_empty: "No buttons yet. Add them in KOS Toolbox, Settings › Phone › Stream Deck.", deck_running: "Running",
      deck_running_description: "%1, running: tap to close, hold to force close", deck_tap_to_close: "Tap to close", deck_all: "All",
      deck_item_running: "%1, running", deck_footer: "Buttons are made in the Toolbox on the PC",
      games_reading: "Reading the library…", games_offline: "Connect to the PC to see its games.",
      games_none: "No games found on the PC (Steam, Epic, GOG, EA, Ubisoft, Riot, Xbox, Battle.net, Rockstar, Minecraft, or added in KOS Toolbox).",
      games_search: "Search %1 games", games_search_description: "Search games", game_open_description: "%1, open",
      game_play_description: "%1, tap to play", game_open_profile: "Open · %1", game_active_profile: "active profile",
      sound_reading: "Reading the sound…", sound_offline: "Connect to the PC to change its sound.", sound_volume: "Volume",
      media_previous: "Previous", media_play_pause: "Play/Pause", media_next: "Next", sound_output: "Output", sound_programs: "Programs",
      sound_no_programs: "No program is playing sound.", sound_muted: "Muted", sound_mute: "Mute", sound_muted_description: "Muted: tap to unmute",
      reply_profile: "The PC couldn't switch to that profile.",
      reply_deck_unknown: "That button is no longer on the PC's Stream Deck.",
      reply_deck_missing: "The program of that button isn't on the PC any more.",
      reply_deck_needs_admin: "That program needs administrator rights: the Stream Deck never opens a program as administrator.",
      reply_deck_no_window: "That program runs without a window to close: hold the button to end it.",
      reply_deck_not_running: "That program isn't running.",
      reply_deck_failed: "The PC couldn't run that button (see KOS Engine's log).",
      reply_option: "The PC refused that setting (see KOS Engine's log).",
      reply_game_unknown: "That game isn't in the PC's library any more.",
      reply_game_failed: "The PC couldn't start that game (see KOS Engine's log).",
      reply_power_off: "Turn on Power from the phone in KOS Toolbox (Settings › Phone).",
      reply_power_failed: "Windows didn't do it (see KOS Engine's log).",
      reply_audio_unknown: "That sound device or program is gone.", reply_audio_failed: "The PC couldn't change the sound.",
      reply_shot_off: "Turn on Screenshots in KOS Toolbox (Settings › Phone).",
      reply_shot_busy: "One screenshot every 3 seconds: try again in a moment.", reply_shot_failed: "The PC couldn't take the screenshot.",
      reply_clip_off: "Turn on Save clip in KOS Toolbox (Settings › Phone).",
      reply_clip_busy: "One clip per clip length: try again when this one is over.",
      reply_clip_limit: "12 clips an hour from phones: try again later.",
      reply_replay_off: "Instant replay is off on the PC (KOS Governor › Instant replay).",
      reply_replay_not_recording: "Instant replay isn't recording right now (it records while gamemode is on).",
      reply_replay_unavailable: "Instant replay can't record on this PC (see KOS Governor › Instant replay).",
      tab_devices: "Devices", devices_connected: "%1 connected",
      devices_reading: "Reading the devices…", devices_offline: "Connect to the PC to see its devices.",
      devices_none: "No supported device is connected to the PC.", devices_refresh: "Refresh",
      device_open: "Open", device_closed: "Closed", device_charging: "%1 %, charging", device_asleep: "asleep",
      dock_battery_shown: "The dock is showing the mouse battery.", dock_battery_off: "Turn off battery on the dock",
      dock_battery_off_toolbox: "Turn it off in KOS Toolbox, Peripherals.", dock_battery_on: "Show mouse battery on the dock",
      device_no_answer: "Didn't answer (asleep or unplugged).", device_dpi: "DPI", device_polling: "Polling rate",
      device_profile: "Onboard profile", device_lighting: "Lighting",
      effect_off: "Off", effect_static: "Static", effect_breathing: "Breathing", effect_spectrum: "Spectrum",
      device_colour: "Colour #%1", device_brightness: "Brightness %1 %", device_brightness_label: "Brightness",
      reply_device_unknown: "That device isn't connected to the PC any more: refresh.",
      reply_device_refused: "The device doesn't take that value (see KOS Engine's log).",
      reply_device_dock_battery: "The dock is showing the mouse battery: turn that off first.",
      reply_device_failed: "The device didn't take the change (asleep or busy?): try again.",
      reply_other: "The PC refused: %1",
    },
    pt: {
      app_name: "KOS", tab_pc: "PC", tab_gamemode: "Gamemode", tab_deck: "Deck", deck_tab_games: "Jogos", deck_tab_sound: "Som",
      deck_hold_hint: "Segure para encerrar", deck_games_count: "%1 jogos",
      link_online: "Conectado", link_connecting: "Conectando…", link_retrying: "Reconectando…", link_off: "Desconectado",
      settings: "Configurações", settings_forget_help: "Esquecer este PC apaga o pareamento neste navegador; revogue-o também no KOS Toolbox.",
      settings_forget: "Esquecer este PC", close: "Fechar",
      pair_title: "Parear com seu PC",
      pair_help: "No KOS Toolbox, abra Configurações › Celular › iPhone (página web) e escolha Parear iPhone: depois da conferência do certificado ele mostra um código. Digite-o aqui. O celular e o PC precisam estar na mesma rede.",
      pair_code: "Código de pareamento", pair_name: "Nome deste celular", pair_button: "Parear",
      msg_not_a_code: "Isso não é um código de pareamento do KOS: 10 letras e números, como o KOS Toolbox mostra.",
      msg_saving_clip: "Salvando um clipe no PC.",
      msg_no_answer: "O PC não respondeu: mesma rede? A API do celular está ligada no Toolbox?",
      msg_access_ended: "O acesso deste celular terminou (expirou ou foi revogado): pareie de novo pelo Toolbox.",
      msg_code_used: "Esse código está errado, já foi usado ou expirou: crie um novo código no Toolbox.",
      msg_full: "O PC já tem o máximo de celulares que permite: revogue um no Toolbox.",
      msg_refused: "O PC recusou (%1).", msg_lost: "A conexão com o PC caiu.",
      alert_gpu_hot: "GPU a %1 °C: está esquentando demais.", alert_cpu_hot: "CPU a %1 °C: está esquentando demais.",
      alert_game_hung: "%1 não está respondendo.", alert_the_game: "O jogo",
      pc_no_game: "Nenhum jogo em foco", label_fps: "FPS", pc_frame_time: "tempo de quadro",
      gamemode_turning_on: "Ligando o Gamemode…", gamemode_turning_off: "Desligando o Gamemode…",
      gamemode_on: "Gamemode ligado", gamemode_off: "Gamemode desligado", gamemode_game_profile: "%1 · perfil deste jogo",
      label_cpu: "CPU", label_gpu: "GPU", label_ram: "RAM", label_vram: "VRAM", label_cpu_number: "CPU %1", pc_gpu_clock: "Clock GPU",
      hold_description: "%1: segure por um segundo", power_title: "Energia", power_help: "Segure um botão por um segundo.",
      power_shutdown: "Desligar", power_restart: "Reiniciar", power_sleep: "Suspender", power_lock: "Bloquear",
      clip_button: "Salvar clipe", clip_help: "O PC guarda os últimos segundos do jogo: isto os salva como vídeo no PC.",
      typing_title: "Escrever no PC", typing_send: "Enviar",
      shot_pending: "Capturando a tela…", shot_button: "Captura de tela", shot_description: "A captura de tela do PC",
      session_ended: "Sessão encerrada", session_played: "Tempo de jogo", session_minutes: "%1 min", session_fps: "FPS médio",
      session_low1: "1 % low", session_cpu: "Média da CPU", session_gpu: "Média da GPU",
      gamemode_tab_director: "Diretor", gamemode_tab_options: "Opções",
      director_idle: "Não está dirigindo nenhum jogo agora: ele dirige o jogo em foco assim que um rodar.",
      director_off: "O diretor de threads roda enquanto o Gamemode está ligado.", director_directing: "Dirigindo %1",
      director_summary_one: "CPU %1, %2 thread com núcleo só dela, carga do jogo %3 %",
      director_summary_other: "CPU %1, %2 threads com núcleo só delas, carga do jogo %3 %",
      director_widened: "Ampliado para todos os núcleos enquanto o jogo estiver tão ocupado",
      director_widens_at: "Amplia para todos os núcleos a %1 % por %2 s",
      director_threads: "Threads do jogo", director_thread_id: "Thread %1", director_other_programs: "Outros programas",
      director_moved: "Tirados dos núcleos do jogo: %1", director_lowered: "Tempo real reduzido: %1", director_history: "Últimas decisões",
      core_thread: "Thread", core_game: "Jogo", core_avoided: "Evitado", core_free: "Mantido livre", core_other: "Outro", core_compositor: "Compositor",
      options_waiting: "O PC ainda não enviou as opções.", options_offline: "Conecte-se ao PC para mudar as opções.",
      heavy_auto: "Auto", options_held: "Suspensa pela compatibilidade com anticheat",
      options_footer: "Salvas no PC como o KOS Governor as salva; o que o Gamemode muda volta ao que era quando ele desliga.",
      option_about: "Sobre %1",
      deck_empty: "Nenhum botão ainda. Adicione no KOS Toolbox, Configurações › Celular › Stream Deck.", deck_running: "Em execução",
      deck_running_description: "%1, em execução: toque para fechar, segure para encerrar", deck_tap_to_close: "Tocar fecha", deck_all: "Todos",
      deck_item_running: "%1, em execução", deck_footer: "Os botões são criados no Toolbox do PC",
      games_reading: "Lendo a biblioteca…", games_offline: "Conecte-se ao PC para ver os jogos.",
      games_none: "Nenhum jogo encontrado no PC (Steam, Epic, GOG, EA, Ubisoft, Riot, Xbox, Battle.net, Rockstar, Minecraft ou adicionado no KOS Toolbox).",
      games_search: "Pesquisar em %1 jogos", games_search_description: "Pesquisar jogos", game_open_description: "%1, aberto",
      game_play_description: "%1, toque para jogar", game_open_profile: "Aberto · %1", game_active_profile: "perfil ativo",
      sound_reading: "Lendo o som…", sound_offline: "Conecte-se ao PC para mudar o som.", sound_volume: "Volume",
      media_previous: "Anterior", media_play_pause: "Tocar/Pausar", media_next: "Próxima", sound_output: "Saída", sound_programs: "Programas",
      sound_no_programs: "Nenhum programa está tocando som.", sound_muted: "Mudo", sound_mute: "Silenciar", sound_muted_description: "Mudo: toque para reativar o som",
      reply_profile: "O PC não conseguiu mudar para esse perfil.",
      reply_deck_unknown: "Esse botão não está mais no Stream Deck do PC.",
      reply_deck_missing: "O programa desse botão não está mais no PC.",
      reply_deck_needs_admin: "Esse programa precisa de direitos de administrador: o Stream Deck nunca abre um programa como administrador.",
      reply_deck_no_window: "Esse programa roda sem uma janela para fechar: segure o botão para encerrá-lo.",
      reply_deck_not_running: "Esse programa não está em execução.",
      reply_deck_failed: "O PC não conseguiu executar esse botão (veja o log do KOS Engine).",
      reply_option: "O PC recusou esse ajuste (veja o log do KOS Engine).",
      reply_game_unknown: "Esse jogo não está mais na biblioteca do PC.",
      reply_game_failed: "O PC não conseguiu iniciar esse jogo (veja o log do KOS Engine).",
      reply_power_off: "Permita a energia pelo celular no KOS Toolbox (Configurações › Celular).",
      reply_power_failed: "O Windows não fez isso (veja o log do KOS Engine).",
      reply_audio_unknown: "Esse dispositivo de som ou programa não existe mais.", reply_audio_failed: "O PC não conseguiu mudar o som.",
      reply_shot_off: "Permita as capturas de tela no KOS Toolbox (Configurações › Celular).",
      reply_shot_busy: "Uma captura de tela a cada 3 segundos: tente de novo em instantes.", reply_shot_failed: "O PC não conseguiu fazer a captura de tela.",
      reply_clip_off: "Permita salvar clipes no KOS Toolbox (Configurações › Celular).",
      reply_clip_busy: "Um clipe por duração de clipe: tente de novo quando este terminar.",
      reply_clip_limit: "12 clipes por hora pelos celulares: tente de novo mais tarde.",
      reply_replay_off: "O replay instantâneo está desligado no PC (KOS Governor › Replay instantâneo).",
      reply_replay_not_recording: "O replay instantâneo não está gravando agora (ele grava enquanto o Gamemode está ligado).",
      reply_replay_unavailable: "O replay instantâneo não pode gravar neste PC (veja KOS Governor › Replay instantâneo).",
      tab_devices: "Dispositivos", devices_connected: "%1 conectados",
      devices_reading: "Lendo os dispositivos…", devices_offline: "Conecte-se ao PC para ver os dispositivos.",
      devices_none: "Nenhum dispositivo compatível está conectado ao PC.", devices_refresh: "Atualizar",
      device_open: "Aberto", device_closed: "Fechado", device_charging: "%1 %, carregando", device_asleep: "em repouso",
      dock_battery_shown: "O dock está mostrando a bateria do mouse.", dock_battery_off: "Desligar a bateria no dock",
      dock_battery_off_toolbox: "Desligue no KOS Toolbox, Periféricos.", dock_battery_on: "Mostrar a bateria do mouse no dock",
      device_no_answer: "Não respondeu (em repouso ou desconectado).", device_dpi: "DPI", device_polling: "Taxa de polling",
      device_profile: "Perfil interno", device_lighting: "Iluminação",
      effect_off: "Desligado", effect_static: "Estático", effect_breathing: "Pulsante", effect_spectrum: "Espectro",
      device_colour: "Cor #%1", device_brightness: "Brilho %1 %", device_brightness_label: "Brilho",
      reply_device_unknown: "Esse dispositivo não está mais conectado ao PC: atualize.",
      reply_device_refused: "O dispositivo não aceita esse valor (veja o log do KOS Engine).",
      reply_device_dock_battery: "O dock está mostrando a bateria do mouse: desligue isso primeiro.",
      reply_device_failed: "O dispositivo não aceitou a mudança (em repouso ou ocupado?): tente de novo.",
      reply_other: "O PC recusou: %1",
    },
  };
  const PT = /^pt/i.test(navigator.language || "");
  const L = PT ? STR.pt : STR.en;
  document.documentElement.lang = PT ? "pt-BR" : "en";
  /** A text with its arguments in place of %1, %2, %3. */
  const t = (key, ...args) => args.reduce((s, a, i) => s.split("%" + (i + 1)).join(String(a)), L[key] ?? STR.en[key] ?? key);

  /** What the app says when the PC refuses a request; an unknown code is shown as it came. */
  const REPLIES = {
    "profile": "reply_profile", "deck-unknown": "reply_deck_unknown", "deck-missing": "reply_deck_missing",
    "deck-needs-admin": "reply_deck_needs_admin", "deck-no-window": "reply_deck_no_window", "deck-not-running": "reply_deck_not_running",
    "deck-invalid": "reply_deck_failed", "deck-failed": "reply_deck_failed", "option": "reply_option",
    "game-unknown": "reply_game_unknown", "game-failed": "reply_game_failed", "power-off": "reply_power_off", "power-failed": "reply_power_failed",
    "audio-unknown": "reply_audio_unknown", "audio-failed": "reply_audio_failed", "shot-off": "reply_shot_off", "shot-busy": "reply_shot_busy",
    "shot-failed": "reply_shot_failed", "clip-off": "reply_clip_off", "clip-busy": "reply_clip_busy", "clip-limit": "reply_clip_limit",
    "replay-off": "reply_replay_off", "replay-not-recording": "reply_replay_not_recording", "replay-unavailable": "reply_replay_unavailable",
    "device-unknown": "reply_device_unknown", "device-refused": "reply_device_refused", "device-dock-battery": "reply_device_dock_battery",
    "device-failed": "reply_device_failed",
  };
  const has = (o, k) => Object.prototype.hasOwnProperty.call(o, k); // ES2020: the newer static helper is missing before iOS 15.4
  const reply = (code) => has(REPLIES, code) ? t(REPLIES[code]) : t("reply_other", code);

  // ---- Values from the PC: never trusted for their type ----
  const arr = (v) => Array.isArray(v) ? v : [];
  const num = (v, d = -1) => typeof v === "number" && Number.isFinite(v) ? Math.trunc(v) : d;
  const str = (v, max = 200) => typeof v === "string" ? v.slice(0, max) : "";
  const obj = (v) => v && typeof v === "object" && !Array.isArray(v) ? v : {};
  const flag = (v) => v === true || v === 1;
  const B64 = /^[A-Za-z0-9+/=]+$/;
  /** A data URL for base64 [v] only when it is base64 of at most [max] bytes and starts as that image type does ([magic]); else null. */
  const image = (v, mime, max, magic) =>
    typeof v === "string" && v.length <= Math.ceil(max / 3) * 4 && v.startsWith(magic) && B64.test(v) ? "data:" + mime + ";base64," + v : null;
  const JPEG = "/9j/", PNG = "iVBORw0KGgo";
  const maybe = (v) => typeof v === "number" && Number.isFinite(v) ? Math.trunc(v) : null;
  const EFFECTS = ["off", "static", "breathing", "spectrum"];
  /** The colours offered for a static or breathing light, as the app offers them. */
  const SWATCHES = [0xFFFFFF, 0xFF3B30, 0xFF9500, 0xFFD60A, 0x3DDC84, 0x0A84FF, 0xBF5AF2];
  /** A peripheral as the PC sends it ("devices" or "device"), each value checked for its type and range. */
  function device(d) {
    const battery = maybe(d.battery), color = maybe(d.color), profiles = maybe(d.profiles), brightness = maybe(d.brightness);
    return {
      id: d.id, name: str(d.name, 48), kind: str(d.kind, 16), dpi: maybe(d.dpi), dpiMin: maybe(d.dpiMin), dpiMax: maybe(d.dpiMax), dpiStep: maybe(d.dpiStep),
      pollingHz: maybe(d.pollingHz), pollingRates: arr(d.pollingRates).slice(0, 16).map((r) => num(r, 0)).filter((r) => r > 0),
      profile: maybe(d.profile), profiles: profiles === null ? null : Math.min(16, Math.max(0, profiles)),
      effect: EFFECTS.includes(d.effect) ? d.effect : null, color: color !== null && color >= 0 && color <= 0xFFFFFF ? color : null,
      brightness: brightness === null ? null : Math.min(100, Math.max(0, brightness)),
      settings: arr(d.settings).slice(0, 8).filter((x) => typeof x === "string"), dockBattery: flag(d.dockBattery), asleep: flag(d.asleep),
      battery: battery === null ? null : Math.min(100, Math.max(0, battery)), charging: flag(d.charging),
    };
  }
  /** DPI steps offered as chips (each one the device takes), with the device's own value added when it is another. */
  function dpiStages(d) {
    if (d.dpiMin === null || d.dpiMax === null) return d.dpi === null ? [] : [d.dpi];
    const step = d.dpiStep > 0 ? d.dpiStep : 1;
    const list = [400, 800, 1600, 3200].filter((v) => v >= d.dpiMin && v <= d.dpiMax && (v - d.dpiMin) % step === 0);
    if (d.dpi !== null) list.push(d.dpi);
    return [...new Set(list)].sort((a, b) => a - b);
  }

  // ---- Typing into KOS couch mode's text field (protocol version 3): pure, the clock passed in ----
  /** The PC takes at most 200 UTF-16 units, no control character (C0, DEL, C1), no line separator, no lone surrogate (else it disconnects). */
  const TYPE_MAX = 200;
  /** [s] as the PC takes it, cut at 200 without splitting an emoji (for...of walks code points; a lone surrogate comes alone). */
  function cleanTyped(s) {
    let out = "";
    for (const ch of String(s)) {
      const c = ch.codePointAt(0);
      if (ch.length === 1 && (c < 0x20 || (c >= 0x7f && c <= 0x9f) || c === 0x2028 || c === 0x2029 || (c >= 0xd800 && c <= 0xdfff))) continue;
      if (out.length + ch.length > TYPE_MAX) break;
      out += ch;
    }
    return out;
  }
  /** At most one "type" every [gap] ms: the first change goes at once, later ones are held and only the latest goes; Enter goes at once. */
  function typePacer(gap = 100) {
    let lastAt = -Infinity, sent = null;
    const mark = (text, now) => { sent = text; lastAt = now; p.pending = null; return text; };
    const p = {
      pending: null,
      /** The field changed: the text to send now, or null (held: call due() after waitMs(), or nothing new). */
      change(text, now) {
        if (text === sent) { p.pending = null; return null; }
        if (now - lastAt >= gap) return mark(text, now);
        p.pending = text;
        return null;
      },
      waitMs: (now) => Math.max(0, lastAt + gap - now),
      due: (now) => p.pending === null || now - lastAt < gap ? null : mark(p.pending, now),
      enter: (text, now) => mark(text, now),
      reset() { lastAt = -Infinity; sent = null; p.pending = null; },
    };
    return p;
  }

  // ---- The pairing, kept in this browser only ----
  const KEY = "kos.web.v1";
  function loadSaved() {
    try {
      const v = JSON.parse(localStorage.getItem(KEY) || "null");
      if (v && typeof v.id === "string" && typeof v.token === "string" && v.id && v.token) return { id: v.id, token: v.token, pc: str(v.pc, 64) };
    } catch { /* unreadable: pair again */ }
    return null;
  }
  function store(v) {
    try { if (v) localStorage.setItem(KEY, JSON.stringify(v)); else localStorage.removeItem(KEY); } catch { /* private mode: kept for this visit only */ }
  }

  /** The web pairing code: Crockford base32, 10 characters. Typed as the toolbox shows it (ABCDE-FGHJK), in any case, O for 0, I or L for 1. */
  const CODE = /^[0-9ABCDEFGHJKMNPQRSTVWXYZ]{10}$/;
  const normalizeCode = (s) => s.toUpperCase().replace(/[\s-]/g, "").replace(/O/g, "0").replace(/[IL]/g, "1");

  // ---- State ----
  const DEF = {
    cpu: -1, cpuTemp: -1, gpu: -1, gpuTemp: -1, ramUsedMb: -1, ramTotalMb: -1, fps: -1, frameTimeUs: -1, vramUsedMb: -1, vramTotalMb: -1,
    gpuClockMhz: -1, gamemode: false, profile: -1, profiles: [], game: "", hung: false, gameProfile: "", running: [], director: {},
    options: {}, held: [], gameId: "", replay: false, typing: false, typingLabel: "",
  };
  const S = {
    saved: loadSaved(), link: "off", st: { ...DEF }, v: 1, power: false, shotOn: false, clipOn: false, pc: "", texts: [],
    deck: [], deckVer: 0, games: null, covers: new Map(), audio: null, audioVer: 0, summary: null, shot: null, shotVer: 0, shotPending: false,
    message: null, pending: null, tab: 0, gmTab: 0, deckTab: 0, settings: false, infoSheet: null, search: "",
    devices: null, devOpen: new Map(),
  };
  S.pc = S.saved ? S.saved.pc : "";
  const online = () => S.link === "online";

  /** A "state" line holds only what changed: each field it has replaces ours when it has the expected type. */
  function mergeState(m) {
    for (const k of Object.keys(DEF)) {
      if (!has(m, k)) continue;
      const d = DEF[k], v = m[k];
      if (typeof d === "boolean") S.st[k] = flag(v);
      else if (Array.isArray(d)) { if (Array.isArray(v)) S.st[k] = v; }
      else if (typeof d === "object") S.st[k] = obj(v);
      else if (typeof v === typeof d) S.st[k] = v;
    }
  }

  // ---- The connection ----
  let ws = null, nextN = 1, pingTimer = 0, retryTimer = 0, pendingTimer = 0, retryMs = 1000, signedIn = false, lastHeard = 0;
  /** The PC answers each ping, so 45 s without a message means the connection died without a close (sleep, Wi-Fi gone). */
  const SILENT_MS = 45000;
  function checkSilence() {
    if (ws && signedIn && Date.now() - lastHeard > SILENT_MS) { const sock = ws; ws = null; try { sock.close(); } catch { /* gone */ } closed(false); }
  }
  const sent = new Map(); // n -> the request's type, to know what an "ok" or "error" answers
  const wsUrl = () => (location.protocol === "https:" ? "wss://" : "ws://") + location.host + "/ws";

  /** One request; returns its n, or -1 when there is no open connection. */
  function send(type, fields = {}) {
    if (!ws || ws.readyState !== WebSocket.OPEN) return -1;
    const n = nextN++;
    sent.set(n, type);
    ws.send(JSON.stringify({ t: type, n, ...fields }));
    return n;
  }

  function connect(code, name) {
    clearTimeout(retryTimer);
    drop();
    S.link = S.link === "off" ? "connecting" : "retrying";
    nextN = 1;
    sent.clear();
    coverReset();
    S.shotPending = false;
    let sock;
    try { sock = new WebSocket(wsUrl()); } catch { S.link = "off"; S.message = t("msg_no_answer"); render(); return; }
    ws = sock;
    sock.addEventListener("open", () => {
      if (ws !== sock) return;
      if (code) send("pair", { code, name });
      else if (S.saved) send("auth", { id: S.saved.id, token: S.saved.token });
    });
    sock.addEventListener("message", (e) => { if (ws === sock) { lastHeard = Date.now(); onLine(e.data); } });
    sock.addEventListener("close", () => { if (ws === sock) closed(!!code); });
    render();
  }

  /** Forgets the current socket (its late events are ignored) and closes it. */
  function drop() {
    const old = ws;
    ws = null;
    signedIn = false;
    clearInterval(pingTimer);
    if (old) try { old.close(); } catch { /* already closed */ }
  }

  function closed(wasPairing) {
    drop();
    S.devices = null; // read again on the next connection
    coverReset();
    S.shotPending = false;
    if (!S.saved) {
      S.link = "off";
      S.message = t(wasPairing ? "msg_no_answer" : "msg_lost");
    } else {
      S.link = "retrying";
      retryTimer = setTimeout(() => { if (!ws && S.saved) connect(); }, retryMs);
      retryMs = Math.min(retryMs * 2, 10000);
    }
    render();
  }

  /** An "error" before "hello": the PC refused the pairing or the token. No retry: a token it refused is forgotten. */
  function refused(code) {
    drop();
    clearTimeout(retryTimer);
    S.link = "off";
    if (code === "auth" || code === "expired") { forget(); S.message = t("msg_access_ended"); }
    else if (code === "pair-code" || code === "pair-closed" || code === "pair-expired") S.message = t("msg_code_used");
    else if (code === "full") S.message = t("msg_full");
    else S.message = t("msg_refused", code);
  }

  function forget() {
    drop();
    clearTimeout(retryTimer);
    store(null);
    S.saved = null;
    S.link = "off";
    Object.assign(S, { st: { ...DEF }, pc: "", texts: [], deck: [], games: null, audio: null, summary: null, shot: null, settings: false, infoSheet: null, pending: null, tab: 0, devices: null });
    S.covers.clear();
    coverDone.clear();
  }

  function onLine(text) {
    if (typeof text !== "string") return;
    let m;
    try { m = JSON.parse(text); } catch { return; }
    if (!m || typeof m !== "object" || Array.isArray(m)) return;
    let what = "";
    if (typeof m.n === "number" && sent.has(m.n)) { what = sent.get(m.n); sent.delete(m.n); }
    switch (m.t) {
      case "paired":
        if (typeof m.id === "string" && typeof m.token === "string" && m.id && m.token) {
          S.saved = { id: m.id, token: m.token, pc: "" };
          store(S.saved);
          pairCode.value = ""; // it works once
        }
        break;
      case "hello":
        signedIn = true;
        retryMs = 1000;
        S.link = "online";
        S.message = null;
        S.v = num(m.v, 1);
        S.power = flag(m.power);
        S.shotOn = flag(m.shot);
        S.clipOn = flag(m.clip);
        typingOff(); // a new connection: the PC says again whether its field waits
        S.pc = str(m.pc, 64);
        S.texts = arr(m.optionTexts).map(obj).filter((o) => typeof o.key === "string" && o.key)
          .map((o) => ({ key: str(o.key, 40), group: str(o.group, 40), name: str(o.name, 80) || str(o.key, 40), help: str(o.help, 400) }));
        if (S.saved && S.saved.pc !== S.pc) { S.saved.pc = S.pc; store(S.saved); }
        clearInterval(pingTimer);
        pingTimer = setInterval(() => { checkSilence(); send("ping"); }, 15000);
        askForTab();
        break;
      case "state": {
        const before = S.st.gamemode, wasTyping = S.st.typing;
        mergeState(m);
        if (S.pending !== null && S.st.gamemode === S.pending && before !== S.st.gamemode) S.pending = null;
        if (wasTyping !== S.st.typing) typingOff(S.st.typing); // a new field starts empty
        break;
      }
      case "deck":
        S.deck = arr(m.deck).slice(0, 24).map(obj).filter((b) => typeof b.id === "string" && /^[A-Za-z0-9_-]{1,32}$/.test(b.id))
          .map((b) => ({ id: b.id, name: str(b.name, 32), icon: image(b.icon, "image/png", 16 * 1024, PNG) }));
        S.deckVer++;
        break;
      case "games": {
        const seen = new Set();
        S.games = arr(m.games).slice(0, 300).map(obj).filter((g) => typeof g.id === "string" && g.id && g.id.length <= 140
          && !/[\u0000-\u001f\u007f]/.test(g.id) && !seen.has(g.id) && seen.add(g.id))
          .map((g) => ({ id: g.id, name: str(g.name, 120), launcher: str(g.launcher, 24), profile: str(g.profile, 64) }));
        break;
      }
      case "cover": {
        const id = typeof m.id === "string" ? m.id : null;
        const src = image(m.image, "image/jpeg", 48 * 1024, JPEG);
        if (id !== null && id === cq.inFlight) { S.covers.set(id, src); showCover(id); }
        coverAnswered(id === cq.inFlight ? id : null);
        return; // only the tile changes
      }
      case "audio": {
        const a = obj(m);
        const hex = (o) => typeof o.id === "string" && /^[0-9A-Fa-f]{12}$/.test(o.id);
        S.audio = {
          volume: Math.min(100, Math.max(0, num(a.volume, 0))), muted: flag(a.muted),
          outputs: arr(a.outputs).slice(0, 32).map(obj).filter(hex).map((o) => ({ id: o.id, name: str(o.name, 80), def: flag(o.default) })),
          apps: arr(a.apps).slice(0, 24).map(obj).filter(hex)
            .map((o) => ({ id: o.id, name: str(o.name, 60), volume: Math.min(100, Math.max(0, num(o.volume, 0))), muted: flag(o.muted) })),
        };
        S.audioVer++;
        break;
      }
      case "session":
        S.summary = {
          game: str(m.game, 80), minutes: Math.max(0, num(m.minutes, 0)), fps: num(m.fps), low1: num(m.low1),
          cpuTemp: num(m.cpuTemp), gpuTemp: num(m.gpuTemp), summary: str(m.summary, 300),
        };
        break;
      case "shot": {
        S.shotPending = false;
        const src = image(m.image, "image/jpeg", 700 * 1024, JPEG);
        if (src) { S.shot = src; S.shotVer++; } else S.message = reply("shot-failed");
        break;
      }
      case "devices":
      case "device": {
        const list = arr(m.devices).slice(0, 32).map(obj).filter((d) => typeof d.id === "string" && /^[0-9A-F]{12}$/.test(d.id)).map(device);
        if (m.t === "devices") S.devices = list;
        else if (S.devices) S.devices = S.devices.map((d) => list.find((x) => x.id === d.id) || d); // the one just changed, read back
        break;
      }
      case "ok":
        if (what === "mute") send("audio"); // the PC answers volume and output with "audio" itself, not mute
        break;
      case "error": {
        const code = str(m.error, 64) || "?";
        if (!signedIn || code === "auth" || code === "expired") { refused(code); break; }
        if (what === "type") { if (code === "type-closed") typingOff(); break; } // type-busy: that one is just dropped
        if (what === "cover") { coverAnswered(null); return; } // cover-none: the name shows instead
        if (what === "gamemode") S.pending = null;
        if (what === "shot") S.shotPending = false;
        S.message = reply(code);
        break;
      }
      default:
        return; // pong, and anything this page doesn't show
    }
    render();
  }

  /** The library and the sound are read each time their tab is shown; the devices when their tab first shows (then by Refresh). */
  function askForTab() {
    if (!signedIn || S.v < 2) return;
    if (S.tab === 3) { if (S.devices === null) send("devices"); }
    else if (S.tab === 2) { if (S.deckTab === 1) send("games"); else if (S.deckTab === 2) send("audio"); }
  }

  // ---- Covers: asked one at a time, only for tiles on screen, each once per visit ----
  const cq = { wanted: new Set(), inFlight: null };
  const coverDone = new Set();
  const coverImgs = new Map(); // id -> the tile's cover box
  function want(id) { if (!coverDone.has(id) && cq.inFlight !== id) cq.wanted.add(id); nextCover(); }
  function nextCover() {
    if (cq.inFlight !== null || !signedIn) return;
    const id = cq.wanted.values().next().value;
    if (id === undefined) return;
    cq.wanted.delete(id);
    cq.inFlight = id;
    if (send("cover", { id }) < 0) cq.inFlight = null;
  }
  function coverAnswered(id) {
    const k = id ?? cq.inFlight;
    if (k !== null) { coverDone.add(k); if (!S.covers.has(k)) S.covers.set(k, null); }
    cq.inFlight = null;
    nextCover();
  }
  function coverReset() { cq.inFlight = null; cq.wanted.clear(); }
  function showCover(id) {
    const box = coverImgs.get(id), src = S.covers.get(id);
    if (!box || !src) return;
    const img = document.createElement("img");
    img.alt = "";
    img.src = src;
    box.replaceChildren(img);
  }

  // ---- Actions ----
  function gamemode(on) {
    if (send("gamemode", { on }) < 0) return;
    S.pending = on;
    clearTimeout(pendingTimer);
    pendingTimer = setTimeout(() => { if (S.pending === on) { S.pending = null; render(); } }, 15000); // the switch comes back even if the PC never confirms
    render();
  }

  // ---- Typing: one field for the page's whole visit, emptied each time the PC's field closes ----
  const pacer = typePacer();
  let typeTimer = 0, typingShown = false;
  /** The PC's field closed (or a new one opened, [keep] true): the next one starts empty. */
  function typingOff(keep = false) {
    if (!keep) { S.st.typing = false; S.st.typingLabel = ""; }
    clearTimeout(typeTimer);
    pacer.reset();
    typeField.value = "";
  }
  function sendType(text, enter) { if (S.v >= 3) send("type", { text: cleanTyped(text), enter }); }
  function flushType() {
    const now = Date.now(), s = pacer.due(now);
    if (s !== null) sendType(s, false);
    else if (pacer.pending !== null) typeTimer = setTimeout(flushType, pacer.waitMs(now)); // a timer that fired early
  }
  function typed() {
    const v = cleanTyped(typeField.value);
    if (v !== typeField.value) typeField.value = v;
    const now = Date.now(), s = pacer.change(v, now);
    if (s !== null) sendType(s, false);
    else if (pacer.pending !== null) { clearTimeout(typeTimer); typeTimer = setTimeout(flushType, pacer.waitMs(now)); }
  }
  function typeEnter() {
    if (!online()) return;
    clearTimeout(typeTimer);
    sendType(pacer.enter(cleanTyped(typeField.value), Date.now()), true);
  }

  // ---- DOM helpers (text only: never markup) ----
  function h(tag, cls, ...kids) {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    for (const k of kids) if (k !== null && k !== undefined && k !== false) e.append(k instanceof Node ? k : String(k));
    return e;
  }
  function button(text, cls, onClick, enabled = true) {
    const b = h("button", cls, text);
    b.type = "button";
    b.disabled = !enabled;
    b.addEventListener("click", onClick);
    return b;
  }
  const card = (...kids) => h("section", "card", ...kids);
  const muted = (text) => h("p", "muted", text);
  const section = (text) => h("h2", "section", text);

  /** Shows [nodes] in [box], keeping each part whose signature didn't change (so a slider or a held button isn't rebuilt under a finger). */
  function patch(box, parts) {
    const cache = box._parts || new Map(), next = new Map(), nodes = [];
    for (const [key, sig, build] of parts) {
      let e = cache.get(key);
      if (!e || e.sig !== sig) e = { sig, node: build() };
      next.set(key, e);
      nodes.push(e.node);
    }
    box._parts = next;
    nodes.forEach((n, i) => { if (box.children[i] !== n) box.insertBefore(n, box.children[i] || null); });
    while (box.children.length > nodes.length) box.lastElementChild.remove();
  }
  const sig = (...v) => JSON.stringify(v);

  function seg(options, selected, enabled, perRow, onSelect) {
    const box = h("div", "seg cols-" + perRow);
    box.setAttribute("role", "tablist");
    options.forEach((o, i) => {
      const b = button(o, i === selected ? "on" : "", () => onSelect(i), enabled && i !== selected);
      b.setAttribute("role", "tab");
      b.setAttribute("aria-selected", String(i === selected));
      box.append(b);
    });
    return box;
  }

  function toggle(on, enabled, onChange, label) {
    const b = button(h("span", "knob"), "switch" + (on ? " on" : ""), () => onChange(!on), enabled);
    b.setAttribute("role", "switch");
    b.setAttribute("aria-checked", String(on));
    if (label) b.setAttribute("aria-label", label);
    return b;
  }

  function meter(label, fraction, value) {
    const p = h("progress");
    p.max = 1;
    p.value = fraction === null ? 0 : Math.min(1, Math.max(0, fraction));
    p.setAttribute("aria-label", label);
    return h("div", "meter", h("span", "muted", label), p, h("b", null, value));
  }

  /** A button that acts only after it is held for a second; it fills while held and empties if let go early. */
  function holdButton(text, enabled, done) {
    const b = h("button", "hold", h("span", "fill"), h("span", "label", text));
    b.type = "button";
    b.disabled = !enabled;
    b.setAttribute("aria-label", t("hold_description", text));
    let timer = 0, x = 0, y = 0;
    const start = (e) => {
      if (b.disabled || timer) return;
      e.preventDefault();
      x = e.clientX || 0; y = e.clientY || 0;
      b.classList.add("holding");
      timer = setTimeout(() => { timer = 0; b.classList.remove("holding"); done(); }, 1000);
    };
    const stop = () => { if (timer) { clearTimeout(timer); timer = 0; } b.classList.remove("holding"); };
    b.addEventListener("pointerdown", start);
    // a finger that moves is scrolling or sliding off, not holding (touch pointers are captured: no pointerleave until it lifts)
    b.addEventListener("pointermove", (e) => { if (timer && Math.hypot(e.clientX - x, e.clientY - y) > 10) stop(); });
    for (const ev of ["pointerup", "pointerleave", "pointercancel", "keyup", "blur"]) b.addEventListener(ev, stop);
    b.addEventListener("keydown", (e) => { if ((e.key === " " || e.key === "Enter") && !e.repeat) start(e); });
    b.addEventListener("contextmenu", (e) => e.preventDefault());
    return b;
  }

  /** Tap presses, a long press (half a second) holds: the Stream Deck's two actions. */
  function pressable(node, id) {
    let timer = 0, held = false, x = 0, y = 0;
    const cancel = () => { if (timer) { clearTimeout(timer); timer = 0; } };
    node.addEventListener("pointerdown", (e) => {
      if (node.disabled) return;
      held = false; x = e.clientX; y = e.clientY;
      timer = setTimeout(() => { timer = 0; held = true; send("deck", { id, hold: true }); }, 500);
    });
    node.addEventListener("pointermove", (e) => { if (timer && Math.hypot(e.clientX - x, e.clientY - y) > 10) cancel(); });
    node.addEventListener("pointercancel", cancel);
    node.addEventListener("pointerleave", cancel);
    node.addEventListener("click", () => {
      if (held) { held = false; return; }
      cancel();
      send("deck", { id, hold: false });
    });
    node.addEventListener("contextmenu", (e) => e.preventDefault());
  }

  function deckIcon(b, cls) {
    const box = h("span", "icon " + cls);
    if (b.icon) {
      const img = document.createElement("img");
      img.alt = "";
      img.src = b.icon;
      box.append(img);
    } else box.append(h("b", null, b.name.slice(0, 1).toUpperCase()));
    return box;
  }

  const dash = "–";
  const gb = (mb) => mb < 0 ? dash : (mb / 1024).toFixed(1) + " GB";
  const ratio = (used, total) => used < 0 || total <= 0 ? null : used / total;
  const pct = (v) => v < 0 ? null : v / 100;

  // ---- Screens ----
  function pcParts() {
    const s = S.st, on = online(), parts = [];
    const alerts = [];
    if (num(s.gpuTemp) >= 85) alerts.push(t("alert_gpu_hot", num(s.gpuTemp)));
    if (num(s.cpuTemp) >= 90) alerts.push(t("alert_cpu_hot", num(s.cpuTemp)));
    if (s.hung) alerts.push(t("alert_game_hung", str(s.game, 80) || t("alert_the_game")));
    alerts.forEach((a, i) => parts.push(["alert" + i, a, () => h("p", "notice", a)]));
    const fps = num(s.fps), ft = num(s.frameTimeUs);
    parts.push(["head", sig(s.game, fps, ft), () => card(h("div", "readout",
      h("div", "grow", h("p", "muted ellipsis", str(s.game, 80) || t("pc_no_game")), h("p", "big", fps < 0 ? dash : String(fps)), muted(t("label_fps"))),
      h("div", "end", h("b", null, ft < 0 ? dash : (ft / 1000).toFixed(1) + " ms"), muted(t("pc_frame_time")))))]);
    parts.push(...gamemodeParts());
    parts.push(["meters", sig(s.cpu, s.gpu, s.ramUsedMb, s.ramTotalMb, s.vramUsedMb, s.vramTotalMb), () => card(
      meter(t("label_cpu"), pct(num(s.cpu)), num(s.cpu) < 0 ? dash : num(s.cpu) + " %"),
      meter(t("label_gpu"), pct(num(s.gpu)), num(s.gpu) < 0 ? dash : num(s.gpu) + " %"),
      meter(t("label_ram"), ratio(num(s.ramUsedMb), num(s.ramTotalMb)), gb(num(s.ramUsedMb))),
      meter(t("label_vram"), ratio(num(s.vramUsedMb), num(s.vramTotalMb)), gb(num(s.vramUsedMb))))]);
    const small = (label, value) => h("div", "tile", h("p", "muted ellipsis", label), h("b", "ellipsis", value));
    parts.push(["temps", sig(s.cpuTemp, s.gpuTemp, s.gpuClockMhz), () => h("div", "tiles",
      small(t("label_cpu"), num(s.cpuTemp) < 0 ? dash : num(s.cpuTemp) + " °C"),
      small(t("label_gpu"), num(s.gpuTemp) < 0 ? dash : num(s.gpuTemp) + " °C"),
      small(t("pc_gpu_clock"), num(s.gpuClockMhz) < 0 ? dash : num(s.gpuClockMhz) + " MHz"))]);
    if (on && S.power) parts.push(["power", sig(on), () => {
      const labels = [["shutdown", "power_shutdown"], ["restart", "power_restart"], ["sleep", "power_sleep"], ["lock", "power_lock"]];
      return card(section(t("power_title")), muted(t("power_help")),
        h("div", "grid2", ...labels.map(([action, key]) => holdButton(t(key), on, () => send("power", { action })))));
    }]);
    if (S.v >= 2 && s.replay && S.clipOn) parts.push(["clip", sig(on), () => card(
      button(t("clip_button"), "btn primary", () => { if (send("clip") >= 0) { S.message = t("msg_saving_clip"); render(); } }, on),
      muted(t("clip_help")))]);
    if (S.v >= 2 && S.shotOn) parts.push(["shot", sig(on, S.shotPending, S.shotVer), () => {
      const c = card(button(t(S.shotPending ? "shot_pending" : "shot_button"), "btn", () => {
        if (send("shot") >= 0) { S.shotPending = true; render(); }
      }, on && !S.shotPending));
      if (S.shot) {
        const img = h("img", "shot");
        img.alt = t("shot_description");
        img.src = S.shot;
        c.append(img);
      }
      return c;
    }]);
    return parts;
  }

  /** Gamemode with its profile and switch, then the profiles: on the PC tab and on top of the Gamemode tab. */
  function gamemodeParts() {
    const s = S.st, on = online(), gm = !!s.gamemode, profiles = arr(s.profiles).slice(0, 32).map((p) => str(p, 64)), profile = num(s.profile);
    const parts = [];
    parts.push(["gamemode", sig(gm, S.pending, on, profiles[profile], s.gameProfile), () => {
      const label = t(S.pending === true ? "gamemode_turning_on" : S.pending === false ? "gamemode_turning_off" : gm ? "gamemode_on" : "gamemode_off");
      const sub = gm && str(s.gameProfile, 64) ? t("gamemode_game_profile", str(s.gameProfile, 64)) : profiles[profile];
      const enabled = on && S.pending === null;
      const row = h("div", "gm" + (gm ? " on" : ""), h("div", "grow", h("b", "ellipsis", label), sub ? h("p", "sub ellipsis", sub) : null),
        toggle(gm, enabled, (v) => gamemode(v), label));
      return row;
    }]);
    if (profiles.length) parts.push(["profiles", sig(profiles, profile, on), () =>
      seg(profiles, profile, on, Math.min(3, Math.max(1, profiles.length)), (i) => send("profile", { index: i }))]);
    return parts;
  }

  function gamemodeTabParts() {
    const parts = gamemodeParts();
    parts.push(["gmseg", sig(S.gmTab), () => seg([t("gamemode_tab_director"), t("gamemode_tab_options")], S.gmTab, true, 2, (i) => { S.gmTab = i; render(); })]);
    if (S.gmTab === 0) parts.push(...directorParts()); else parts.push(...optionParts());
    return parts;
  }

  function directorParts() {
    const s = S.st, d = obj(s.director), parts = [];
    if (!flag(d.active)) return [["dir-off", sig(s.gamemode), () => card(muted(t(s.gamemode ? "director_idle" : "director_off")))]];
    const grid = arr(d.grid).slice(0, 128).map(obj), threads = arr(d.threads).slice(0, 16).map(obj);
    const own = grid.filter((c) => c.role === "Own").length, load = num(d.load, 0), widenAt = Math.min(100, Math.max(0, num(d.widenAt, 0)));
    parts.push(["dir", sig(d.game, d.cores, own, load, widenAt, d.widenSeconds, d.widened), () => {
      const p = h("progress");
      p.max = 1;
      p.value = widenAt > 0 ? Math.min(1, load / widenAt) : 0;
      return card(h("b", null, t("director_directing", str(d.game, 80))),
        muted(t(own === 1 ? "director_summary_one" : "director_summary_other", str(d.cores, 40), own, load)), p,
        muted(flag(d.widened) ? t("director_widened") : t("director_widens_at", widenAt, num(d.widenSeconds, 0))));
    }]);
    if (grid.length) parts.push(["grid", sig(grid), () => h("div", "cores", ...grid.map((c) => {
      const role = str(c.role, 16);
      const names = { Game: "core_game", Avoided: "core_avoided", Free: "core_free", Compositor: "core_compositor" };
      return h("div", "core " + (role === "Own" ? "own" : role === "Avoided" ? "avoided" : ""),
        h("div", "row", h("span", "muted grow", t("label_cpu_number", num(c.cpu, 0))), role === "Own" ? h("span", "muted", num(c.busy, 0) + " %") : null),
        role === "Own" ? h("b", "ellipsis", str(c.thread, 40) || t("core_thread"))
          : h("span", "ellipsis" + (role === "Game" ? "" : " muted"), t(names[role] || "core_other")));
    }))]);
    if (threads.length) parts.push(["threads", sig(threads), () => card(section(t("director_threads")), ...threads.map((th) =>
      h("div", "row", h("b", "w52", num(th.busy, 0) + " %"), h("span", "grow ellipsis", str(th.name, 40) || t("director_thread_id", num(th.tid, 0))),
        h("span", "muted ellipsis right w120", num(th.cpu) >= 0 ? t("label_cpu_number", num(th.cpu)) : str(th.decision, 80)))))]);
    const moved = arr(d.moved).slice(0, 16).map((x) => str(x, 80)), lowered = arr(d.lowered).slice(0, 16).map((x) => str(x, 80));
    if (moved.length || lowered.length) parts.push(["other", sig(moved, lowered), () => card(section(t("director_other_programs")),
      moved.length ? muted(t("director_moved", moved.join(", "))) : null, lowered.length ? muted(t("director_lowered", lowered.join(", "))) : null)]);
    const history = arr(d.history).slice(0, 8).map((x) => str(x, 80));
    if (history.length) parts.push(["history", sig(history), () => card(section(t("director_history")), ...history.slice().reverse().map((line) => {
      const time = /^\d\d:\d\d:\d\d /.test(line) ? line.slice(0, 5) : ""; // "HH:mm:ss text" from the PC
      return h("div", "row", h("span", "muted w52", time), h("span", "grow", time ? line.slice(9) : line));
    }))]);
    return parts;
  }

  /** The options, grouped as the PC's page groups them, "Turn on when a game starts" first; each "i" opens its explanation. */
  function optionParts() {
    const s = S.st, on = online(), values = obj(s.options), held = arr(s.held);
    if (!Object.keys(values).length) return [["opt-none", sig(on), () => card(muted(t(on ? "options_waiting" : "options_offline")))]];
    const director = values.threadDirector === 1;
    const sub = ["heavyThreads", "moveBackground", "normalizePriorities", "avoidInterrupts"]; // the director's own: only while it is on
    const set = (key, value) => send("option", { key, value });
    const line = (o, bold) => {
      const value = num(values[o.key], 0), enabled = on && (!sub.includes(o.key) || director);
      const info = button("i", "info", () => { S.infoSheet = o; render(); });
      info.setAttribute("aria-label", t("option_about", o.name));
      const control = o.key === "heavyThreads"
        ? seg([t("heavy_auto"), "1", "2", "3", "4"], value, enabled, 3, (i) => set(o.key, i)) // 0 = Automatic
        : toggle(value === 1, enabled, (v) => set(o.key, v ? 1 : 0), o.name);
      return h("div", "option" + (o.key === "heavyThreads" ? " wide" : ""),
        h("div", "grow", h("div", "row", h(bold ? "b" : "span", enabled ? "" : "muted", o.name), info),
          held.includes(o.key) ? h("p", "note", t("options_held")) : null),
        control);
    };
    const parts = [], texts = S.texts.filter((o) => has(values, o.key));
    const auto = texts.find((o) => o.key === "autoGamemode");
    const key = sig(values, held, on, texts);
    if (auto) parts.push(["opt-auto", key, () => h("div", "plain", line(auto, true))]);
    const groups = new Map();
    for (const o of texts) if (o.key !== "autoGamemode") { if (!groups.has(o.group)) groups.set(o.group, []); groups.get(o.group).push(o); }
    for (const [group, items] of groups) parts.push(["opt-" + group, key, () => card(section(group), ...items.map((o) => line(o, false)))]);
    parts.push(["opt-footer", "", () => muted(t("options_footer"))]);
    return parts;
  }

  function deckParts() {
    const parts = [];
    if (S.v >= 2) parts.push(["deckseg", sig(S.deckTab), () => seg([t("tab_deck"), t("deck_tab_games"), t("deck_tab_sound")], S.deckTab, true, 3, (i) => {
      S.deckTab = i;
      render();
      askForTab();
    })]);
    const tab = S.v >= 2 ? S.deckTab : 0;
    if (tab === 1) parts.push(...gamesParts());
    else if (tab === 2) parts.push(...soundParts());
    else parts.push(...buttonsParts());
    return parts;
  }

  /** The Stream Deck: what runs now (a tap closes it), then every button; holding any of them ends the program. */
  function buttonsParts() {
    const on = online(), running = arr(S.st.running).filter((x) => typeof x === "string");
    if (!S.deck.length) return [["deck-empty", "", () => card(muted(t("deck_empty")))]];
    return [["deck", sig(S.deckVer, running, on), () => {
      const box = h("div", "deck");
      const open = S.deck.filter((b) => running.includes(b.id));
      if (open.length) {
        box.append(section(t("deck_running")));
        box.append(h("div", "grid2", ...open.map((b) => {
          const n = h("button", "runcard", deckIcon(b, "small"), h("span", "grow", h("b", "ellipsis", b.name), h("span", "muted ellipsis", t("deck_tap_to_close"))));
          n.type = "button";
          n.disabled = !on;
          n.setAttribute("aria-label", t("deck_running_description", b.name));
          pressable(n, b.id);
          return n;
        })));
      }
      box.append(section(t("deck_all")));
      box.append(h("div", "apps", ...S.deck.map((b) => {
        const lit = running.includes(b.id);
        const n = h("button", "app" + (lit ? " lit" : ""), deckIcon(b, ""), h("span", "ellipsis", b.name));
        n.type = "button";
        n.disabled = !on;
        n.setAttribute("aria-label", lit ? t("deck_item_running", b.name) : b.name);
        pressable(n, b.id);
        return n;
      })));
      box.append(h("p", "muted center", t("deck_footer")));
      return box;
    }]];
  }

  let observer = null;
  /** The library as cover tiles, newest played first (the PC's order); a tap starts the game. Covers come only for tiles on screen. */
  function gamesParts() {
    const on = online();
    if (S.games === null) return [["games-wait", sig(on), () => card(muted(t(on ? "games_reading" : "games_offline")))]];
    if (!S.games.length) return [["games-none", "", () => card(muted(t("games_none")))]];
    const openId = S.st.gamemode ? str(S.st.gameId, 1024) : "", openProfile = str(S.st.gameProfile, 64);
    const parts = [];
    parts.push(["search", sig(S.games.length), () => {
      const input = h("input", "search");
      input.type = "search";
      input.maxLength = 60;
      input.autocomplete = "off";
      input.spellcheck = false;
      input.placeholder = t("games_search", S.games.length);
      input.setAttribute("aria-label", t("games_search_description"));
      input.value = S.search;
      input.addEventListener("input", () => { S.search = input.value; filterGames(); });
      return input;
    }]);
    parts.push(["games", sig(S.games, openId, openProfile, on), () => {
      if (observer) observer.disconnect();
      coverImgs.clear();
      observer = new IntersectionObserver((entries) => {
        for (const e of entries) { const id = e.target._id; if (e.isIntersecting) { if (on && !S.covers.has(id)) want(id); } else cq.wanted.delete(id); }
      }, { root: main, rootMargin: "200px 0px" });
      const grid = h("div", "games");
      for (const g of S.games) {
        const open = g.id === openId, profile = openProfile || g.profile;
        const cover = h("span", "cover", h("b", null, g.name));
        coverImgs.set(g.id, cover);
        const tile = h("button", "game" + (open ? " lit" : ""), cover, h(open ? "b" : "span", "ellipsis", g.name),
          h("span", "muted ellipsis", open ? t("game_open_profile", profile || t("game_active_profile")) : g.launcher + (g.profile ? " · " + g.profile : "")));
        tile.type = "button";
        tile.disabled = !on;
        tile.setAttribute("aria-label", t(open ? "game_open_description" : "game_play_description", g.name));
        tile.addEventListener("click", () => send("play", { id: g.id }));
        tile._id = g.id;
        tile._name = g.name.toLowerCase();
        grid.append(tile);
        observer.observe(tile);
        showCover(g.id);
      }
      return grid;
    }]);
    return parts;
  }
  function filterGames() {
    const q = S.search.trim().toLowerCase();
    for (const tile of main.querySelectorAll(".game")) tile.hidden = !!q && !tile._name.includes(q);
  }

  /** The PC's sound: the default output's volume and mute, the media keys, the outputs, and each program playing sound. */
  function soundParts() {
    const on = online(), a = S.audio;
    if (!a) return [["sound-wait", sig(on), () => card(muted(t(on ? "sound_reading" : "sound_offline")))]];
    const volumeRow = (app, volume, isMuted) => {
      const range = h("input", "range");
      range.type = "range";
      range.min = "0";
      range.max = "100";
      range.step = "1";
      range.value = String(volume);
      range.disabled = !on;
      range.setAttribute("aria-label", t("sound_volume"));
      if (isMuted) range.classList.add("dim");
      const value = h("b", "w32 right", String(volume));
      range.addEventListener("input", () => { value.textContent = range.value; });
      range.addEventListener("change", () => { // sent once, when let go
        const v = Number(range.value);
        if (Number.isInteger(v) && v >= 0 && v <= 100 && v !== volume) send("volume", app ? { app, value: v } : { value: v });
      });
      const mute = button(t(isMuted ? "sound_muted" : "sound_mute"), "chip" + (isMuted ? " on" : ""), () => send("mute", app ? { app, value: isMuted ? 0 : 1 } : { value: isMuted ? 0 : 1 }), on);
      mute.setAttribute("role", "switch");
      mute.setAttribute("aria-checked", String(isMuted));
      mute.setAttribute("aria-label", t(isMuted ? "sound_muted_description" : "sound_mute"));
      return h("div", "row", range, value, mute);
    };
    const key = sig(S.audioVer, on), parts = [];
    parts.push(["volume", key, () => card(section(t("sound_volume")), volumeRow(null, a.volume, a.muted),
      h("div", "grid3", ...[["previous", "media_previous"], ["playpause", "media_play_pause"], ["next", "media_next"]]
        .map(([k, label]) => button(t(label), "btn", () => send("media", { key: k }), on))))]);
    if (a.outputs.length) parts.push(["outputs", key, () => card(section(t("sound_output")), ...a.outputs.map((o) => {
      const b = button(h("span", "dot" + (o.def ? " on" : "")), "output" + (o.def ? " on" : ""), () => send("output", { id: o.id }), on && !o.def);
      b.append(h(o.def ? "b" : "span", "ellipsis", o.name));
      b.setAttribute("role", "radio");
      b.setAttribute("aria-checked", String(o.def));
      return b;
    }))]);
    parts.push(["apps", key, () => card(section(t("sound_programs")), a.apps.length ? null : muted(t("sound_no_programs")),
      ...a.apps.map((p) => h("div", "app-volume", h("p", "ellipsis", p.name), volumeRow(p.id, p.volume, p.muted))))]);
    return parts;
  }

  /** One card per device KOS supports; a tap on its name opens DPI, polling rate, onboard profile and the light, as the PC allows for each. */
  function devicesParts() {
    const on = online();
    if (S.devices === null) return [["dev-wait", sig(on), () => card(muted(t(on ? "devices_reading" : "devices_offline")))]];
    const parts = [];
    if (!S.devices.length) parts.push(["dev-none", "", () => card(muted(t("devices_none")))]);
    S.devices.forEach((d, i) => {
      const open = S.devOpen.has(d.id) ? S.devOpen.get(d.id) : i === 0;
      parts.push(["dev-" + d.id, sig(d, open, on), () => deviceCard(d, open, on)]);
    });
    parts.push(["dev-refresh", sig(on), () => button(t("devices_refresh"), "btn", () => send("devices"), on)]);
    return parts;
  }

  function deviceCard(d, open, on) {
    const set = (key, value, color) => send("device", color === null || color === undefined ? { id: d.id, key, value } : { id: d.id, key, value, color });
    const state = d.battery !== null ? (d.charging ? t("device_charging", d.battery) : d.battery + " %") : d.asleep ? t("device_asleep") : d.kind;
    const head = button(h("b", "grow ellipsis", d.name), "devhead", () => { S.devOpen.set(d.id, !open); render(); });
    head.append(h("span", "muted", state));
    head.setAttribute("aria-expanded", String(open));
    const c = card(head);
    // before "asleep": the battery colours are the PC's option, not a write to the dock, so they work with the dock asleep too
    if (d.dockBattery) {
      c.append(h("p", "notice", t("dock_battery_shown")));
      c.append(d.settings.includes("dockBattery") ? button(t("dock_battery_off"), "btn", () => set("dockBattery", 0), on) : muted(t("dock_battery_off_toolbox")));
    } else if (d.settings.includes("dockBattery")) c.append(button(t("dock_battery_on"), "btn", () => set("dockBattery", 1), on));
    if (d.asleep) { c.append(muted(t("device_no_answer"))); return c; }
    if (!open) return c;
    if (d.settings.includes("dpi") && d.dpi !== null) c.append(section(t("device_dpi")), h("div", "chips", ...dpiStages(d).map((v) => {
      const b = button(String(v), "chip" + (v === d.dpi ? " on" : ""), () => set("dpi", v), on && v !== d.dpi);
      b.setAttribute("aria-pressed", String(v === d.dpi));
      return b;
    })));
    if (d.settings.includes("polling") && d.pollingRates.length) c.append(section(t("device_polling")),
      seg(d.pollingRates.map(String), d.pollingRates.indexOf(d.pollingHz), on, Math.min(4, d.pollingRates.length), (i) => set("polling", d.pollingRates[i])));
    if (d.settings.includes("profile") && d.profiles) c.append(section(t("device_profile")),
      seg(Array.from({ length: d.profiles }, (_, i) => String(i + 1)), (d.profile ?? 0) - 1, on, Math.min(5, d.profiles), (i) => set("profile", i + 1)));
    if (d.settings.includes("lighting")) {
      c.append(section(t("device_lighting")), seg(EFFECTS.map((e) => t("effect_" + e)), EFFECTS.indexOf(d.effect), on, 4, (i) => set("lighting", i, d.color)));
      if (d.effect === "static" || d.effect === "breathing") c.append(h("div", "swatches", ...SWATCHES.map((rgb) => {
        const hex = rgb.toString(16).toUpperCase().padStart(6, "0");
        const b = button("", "swatch" + (rgb === d.color ? " on" : ""), () => set("lighting", EFFECTS.indexOf(d.effect), rgb), on && rgb !== d.color);
        b.style.backgroundColor = "#" + hex; // through the style object: the policy allows no inline style attribute
        b.setAttribute("aria-label", t("device_colour", hex));
        b.setAttribute("aria-pressed", String(rgb === d.color));
        return b;
      })));
    }
    if (d.settings.includes("brightness") && d.brightness !== null) {
      const range = h("input", "range");
      range.type = "range";
      range.min = "0";
      range.max = "100";
      range.step = "1";
      range.value = String(d.brightness);
      range.disabled = !on;
      range.setAttribute("aria-label", t("device_brightness_label"));
      const label = muted(t("device_brightness", d.brightness));
      range.addEventListener("input", () => { label.textContent = t("device_brightness", range.value); });
      range.addEventListener("change", () => { // sent once, when let go
        const v = Number(range.value);
        if (Number.isInteger(v) && v >= 0 && v <= 100 && v !== d.brightness) set("brightness", v);
      });
      c.append(h("div", "row", range), label);
    }
    return c;
  }

  // ---- Pairing ----
  const pairCode = h("input", "field");
  pairCode.type = "text";
  pairCode.maxLength = 16;
  pairCode.autocomplete = "off";
  pairCode.spellcheck = false;
  pairCode.setAttribute("autocapitalize", "characters");
  pairCode.setAttribute("autocorrect", "off");
  pairCode.placeholder = "ABCDE-FGHJK";
  pairCode.setAttribute("aria-label", t("pair_code"));
  const pairName = h("input", "field");
  pairName.type = "text";
  pairName.maxLength = 40;
  pairName.value = "iPhone";
  pairName.autocomplete = "off";
  pairName.setAttribute("aria-label", t("pair_name"));
  const pairButton = button(t("pair_button"), "btn primary", () => pair());
  const pairForm = h("form", "pair", h("h2", "title", t("pair_title")), h("p", "muted body", t("pair_help")),
    h("label", null, h("span", "muted", t("pair_code")), pairCode), h("label", null, h("span", "muted", t("pair_name")), pairName), pairButton);
  pairButton.type = "submit";
  pairForm.addEventListener("submit", (e) => { e.preventDefault(); pair(); });
  function pair() {
    const code = normalizeCode(pairCode.value);
    if (!CODE.test(code)) { S.message = t("msg_not_a_code"); render(); return; }
    S.message = null;
    connect(code, pairName.value.trim().slice(0, 40) || "iPhone");
  }

  const typeField = h("input", "field");
  typeField.type = "text";
  typeField.maxLength = TYPE_MAX;
  typeField.autocomplete = "off";
  typeField.enterKeyHint = "done";
  typeField.addEventListener("input", typed);
  const typeSend = button(t("typing_send"), "btn primary", () => {});
  typeSend.type = "submit";
  const typeForm = h("form", "type", typeField, typeSend); // Return on the keyboard submits it, as Send does
  typeForm.addEventListener("submit", (e) => { e.preventDefault(); typeEnter(); });

  // ---- The frame: title bar, content, tabs, sheets ----
  const root = document.getElementById("app");
  const top = h("header", "top"), main = h("main", "main"), nav = h("nav", "nav"), sheets = h("div", "sheets");
  root.append(top, main, nav, sheets);
  const TABS = ["tab_pc", "tab_gamemode", "tab_deck", "tab_devices"];

  function linkLabel() {
    return h("span", "link", h("span", "dot" + (S.link === "online" ? " on" : "")), h("span", "muted", t("link_" + S.link)));
  }

  function sheet(onClose, ...kids) {
    const bg = h("div", "sheet-bg");
    bg.addEventListener("click", (e) => { if (e.target === bg) onClose(); });
    const panel = h("div", "sheet", ...kids, button(t("close"), "btn", onClose));
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-modal", "true");
    bg.append(panel);
    return bg;
  }

  function render() {
    const paired = !!S.saved;
    // title bar
    const title = !paired ? t("app_name") : S.tab === 0 ? (S.pc || t("tab_pc")) : t(TABS[S.tab]);
    const profiles = arr(S.st.profiles);
    const right = !paired || S.tab === 0 ? "link" : S.tab === 1 ? str(profiles[num(S.st.profile)], 64)
      : S.tab === 3 ? (S.devices ? t("devices_connected", S.devices.filter((d) => !d.asleep).length) : "")
      : (S.v >= 2 ? S.deckTab : 0) === 0 ? t("deck_hold_hint") : S.deckTab === 1 && S.games ? t("deck_games_count", S.games.length) : "";
    patch(top, [["title", sig(title, right, S.link, paired, S.tab), () => {
      const bar = h("div", "bar", h("h1", null, title));
      if (right === "link") {
        bar.append(linkLabel());
        if (paired) {
          const more = button(h("span", "dots"), "more", () => { S.settings = true; render(); });
          more.setAttribute("aria-label", t("settings"));
          bar.append(more);
        }
      } else bar.append(h("span", "muted ellipsis", right));
      return bar;
    }]]);
    // content
    const parts = [];
    if (S.message) parts.push(["message", S.message, () => {
      const n = button(S.message, "notice", () => { S.message = null; render(); });
      return n;
    }]);
    // on every tab while the PC's couch field waits for text (a version 2 PC never says typing)
    const typing = paired && online() && S.v >= 3 && !!S.st.typing;
    if (typing) {
      const label = str(S.st.typingLabel, 60);
      typeField.setAttribute("aria-label", label || t("typing_title"));
      parts.push(["typing", sig(label), () => card(section(t("typing_title")), label ? muted(label) : null, typeForm)]);
    }
    if (!paired) {
      pairButton.disabled = S.link !== "off";
      parts.push(["pair", "", () => pairForm]);
    } else if (S.tab === 0) parts.push(...pcParts());
    else if (S.tab === 1) parts.push(...gamemodeTabParts());
    else if (S.tab === 3) parts.push(...devicesParts());
    else parts.push(...deckParts());
    patch(main, parts);
    if (typing && !typingShown) typeField.focus(); // iOS opens the keyboard only for a focus from a tap: there the field is tapped
    typingShown = typing;
    if (S.tab === 2 && S.deckTab === 1) filterGames();
    // tabs
    nav.hidden = !paired;
    patch(nav, [["tabs", sig(S.tab, paired), () => {
      const row = h("div", "tabs");
      row.setAttribute("role", "tablist");
      TABS.forEach((key, i) => {
        const b = button(t(key), "", () => { if (S.tab !== i) { S.tab = i; main.scrollTop = 0; render(); askForTab(); } });
        b.setAttribute("role", "tab");
        b.setAttribute("aria-selected", String(i === S.tab));
        row.append(b);
      });
      return row;
    }]]);
    // sheets: settings, an option's explanation, the session summary
    const list = [];
    if (paired && S.settings) list.push(["settings", sig(S.pc), () => sheet(() => { S.settings = false; render(); },
      h("h2", "title", S.pc || t("tab_pc")), muted(t("settings_forget_help")),
      button(t("settings_forget"), "btn warn", () => { forget(); render(); }))]);
    if (S.infoSheet) list.push(["info", sig(S.infoSheet), () => sheet(() => { S.infoSheet = null; render(); },
      h("h2", "title", S.infoSheet.name), h("p", "body", S.infoSheet.help))]);
    if (S.summary) list.push(["session", sig(S.summary), () => {
      const s = S.summary, lines = [[t("session_played"), t("session_minutes", s.minutes)]];
      if (s.fps >= 0) lines.push([t("session_fps"), String(s.fps)]);
      if (s.low1 >= 0) lines.push([t("session_low1"), String(s.low1)]);
      if (s.cpuTemp >= 0) lines.push([t("session_cpu"), s.cpuTemp + " °C"]);
      if (s.gpuTemp >= 0) lines.push([t("session_gpu"), s.gpuTemp + " °C"]);
      return sheet(() => { S.summary = null; render(); }, muted(t("session_ended")), h("h2", "title", s.game || t("tab_gamemode")),
        ...lines.map(([label, value]) => h("div", "row", h("span", "muted grow", label), h("b", null, value))),
        s.summary ? h("p", "body", s.summary) : null);
    }]);
    patch(sheets, list);
  }

  // Back in front: reconnect at once if the connection is gone (a phone drops it while the page sleeps).
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState !== "visible") return;
    checkSilence();
    if (!ws && S.saved) { clearTimeout(retryTimer); connect(); }
  });

  render();
  if (S.saved) connect();
})();
