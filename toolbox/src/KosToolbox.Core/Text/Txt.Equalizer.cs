using System.Globalization;
using KosToolbox.Core.Audio;

namespace KosToolbox.Core.Text;

/// <summary>Texts for KOS Equalizer, the Audio page's Equalizer tab (the per-device audio settings are the Audio page's).</summary>
public static partial class Txt
{
    const string OtherEq = EqRegistration.OtherEqualizerName;

    public static string PageEqualizer => L("Equalizer", "Equalizador");
    public static string PageEqualizerSubtitle => L("A parametric or graphic equalizer for each playback device and microphone, with a profile for gamemode.", "Um equalizador paramétrico ou gráfico para cada dispositivo de reprodução e microfone, com um perfil para o Gamemode.");
    public static string EqNone => L("No audio device found. Connect one, or turn one on in Windows' sound settings.", "Nenhum dispositivo de áudio encontrado. Conecte um, ou ative um nas configurações de som do Windows.");
    public static string EqNotConnected => L("Not connected", "Desconectado");
    // Hearing the microphone through the equalizer.
    public static string EqMonitorTitle => L("Hear this microphone", "Ouvir este microfone");
    public static string EqListen => L("Listen to myself", "Ouvir minha voz");
    public static string EqListenStop => L("Stop listening", "Parar de ouvir");
    public static string EqRecord => L("Record 5 s and play back", "Gravar 5 s e reproduzir");
    public static string EqRecordStop => L("Stop", "Parar");
    public static string EqMonitoringLive => L("Listening: what the microphone hears plays on the default playback device. Change the equalizer and the sound changes with it.", "Ouvindo: o que o microfone capta toca no dispositivo de reprodução padrão. Mude o equalizador e o som muda junto.");
    public static string EqMonitorNote => L("Use headphones: through speakers the microphone picks the sound up again and it howls. Plays on the default playback device; nothing is saved.", "Use fones de ouvido: pelos alto-falantes o microfone capta o som de novo e dá microfonia. Toca no dispositivo de reprodução padrão; nada é salvo.");
    public static string EqRecordingNow => L("Recording... speak now", "Gravando... fale agora");
    public static string EqPlayingBack => L("Playing your recording", "Tocando a sua gravação");
    public static string EqMonitorFailed(string why) => L($"Couldn't open the microphone: {why}", $"Não foi possível abrir o microfone: {why}");

    // ---------- KOS Equalizer on this device ----------
    public static string EqStateOn => L("On", "Ligado");
    public static string EqStateOff => L("Off", "Desligado");
    public static string EqStateOther => L("Off · " + OtherEq + " is on this device", "Desligado · " + OtherEq + " está neste dispositivo");
    public static string EqStateChanged => L("Changed since it was turned on", "Mudou desde que foi ligado");
    public static string EqStateUnsupported => L("Not available on this device", "Indisponível neste dispositivo");
    public static string EqTurnOn => L("Turn on", "Ligar");
    public static string EqTurnOff => L("Turn off", "Desligar");
    public static string EqBusy => L("Working… Windows Audio restarts, so sound stops for a moment.", "Trabalhando… o Áudio do Windows reinicia, então o som para por um instante.");
    public static string EqRestartNote => L("Turning it on or off restarts Windows Audio: sound stops for a moment.", "Ligar ou desligar reinicia o Áudio do Windows: o som para por um instante.");
    public static string EqOtherNote => L(OtherEq + " is on this device. Turning KOS Equalizer on replaces it; turning KOS Equalizer off puts it back.", "O " + OtherEq + " está neste dispositivo. Ligar o KOS Equalizer o substitui; desligar o KOS Equalizer o traz de volta.");
    public static string EqReplacedNote => L("Replaced " + OtherEq + " on this device; turning KOS Equalizer off puts it back.", "Substituiu o " + OtherEq + " neste dispositivo; desligar o KOS Equalizer o traz de volta.");
    public static string EqEffectNone => L("The effect hasn't reported yet: it starts with the next sound on this device.", "O efeito ainda não deu sinal: ele começa com o próximo som neste dispositivo.");
    public static string EqNotConnectedNote => L("This device isn't connected, but KOS Equalizer is still on for it: turn it off here, so its registration goes away.", "Este dispositivo não está conectado, mas o KOS Equalizer continua ligado nele: desligue aqui, para o registro dele sumir.");
    public static string EqOffHint => L("KOS Equalizer is off for this device: its profiles are saved and play once it's on.", "O KOS Equalizer está desligado neste dispositivo: os perfis dele estão salvos e tocam quando ele for ligado.");
    public static string EqNeedsAdmin => L("KOS Equalizer's profiles and its audio effect on each device are for administrators: restart KOS Toolbox as administrator to see or change them (KOS Engine's tray opens it that way).", "Os perfis do KOS Equalizer e o efeito de áudio dele em cada dispositivo são para administradores: reinicie o KOS Toolbox como administrador para ver ou mudar (a bandeja da KOS Engine já abre assim).");
    public static string EqClosingAfterChange => L("KOS Toolbox closes once the equalizer's change in progress finishes.", "O KOS Toolbox fecha quando a mudança em andamento no equalizador terminar.");
    public static string EqEffect(string line, DateTime? time) => time is { } t ? L($"Effect: {line} ({t:g})", $"Efeito: {line} ({t:g})") : L($"Effect: {line}", $"Efeito: {line}");
    public static string EqStatusFailed(string error) => L($"The state couldn't be read: {error}", $"Não foi possível ler o estado: {error}");
    public static string EqJournalFailed(string error) => L($"KOS Equalizer's registration record couldn't be read: {error}", $"Não foi possível ler o histórico de registro do KOS Equalizer: {error}");

    public static string EqTurnedOn(string device) => L($"KOS Equalizer is on for {device}.", $"KOS Equalizer ligado em {device}.");
    public static string EqReplacedToast(string device) => L($"{device}: KOS Equalizer replaced {OtherEq}; turning KOS Equalizer off puts it back.", $"{device}: o KOS Equalizer substituiu o {OtherEq}; desligar o KOS Equalizer o traz de volta.");
    public static string EqOnWithError(string device, string error) => L($"KOS Equalizer is on for {device}, but: {error}", $"KOS Equalizer ligado em {device}, mas: {error}");
    public static string EqTurnOnFailed(string device, string error) => L($"Turning KOS Equalizer on for {device} failed: {error}", $"Falha ao ligar o KOS Equalizer em {device}: {error}");
    public static string EqTurnedOff(string device, bool otherBack) =>
        L($"KOS Equalizer is off for {device}.", $"KOS Equalizer desligado em {device}.") + (otherBack ? L($" {OtherEq} is on it again.", $" O {OtherEq} está ligado nele de novo.") : "");
    public static string EqTurnedOffLeft(string device, IEnumerable<string> left) => L($"KOS Equalizer is off for {device}. Changed since it was turned on, so left as found: {string.Join(", ", left)}.", $"KOS Equalizer desligado em {device}. Mudou desde que foi ligado, então ficou como estava: {string.Join(", ", left)}.");
    public static string EqOffWithError(string device, string error) => L($"KOS Equalizer is off for {device}, but: {error}", $"KOS Equalizer desligado em {device}, mas: {error}");
    public static string EqTurnOffFailed(string device, string error) => L($"Turning KOS Equalizer off for {device} failed: {error}", $"Falha ao desligar o KOS Equalizer em {device}: {error}");
    public static string EqNotConfirmed(string device, string state) => L($"{device}: the change didn't take; it reads back {state}.", $"{device}: a mudança não pegou; a releitura mostra {state}.");

    // ---------- profiles ----------
    public static string EqActiveLabel => L("Active profile", "Perfil ativo");
    public static string EqFlat => L("Flat (no profile)", "Plano (sem perfil)");
    public static string EqNew => L("New", "Novo");
    public static string EqDuplicate => L("Duplicate", "Duplicar");
    public static string EqDelete => L("Delete", "Excluir");
    public static string EqRename => L("Rename", "Renomear");
    public static string EqNameLabel => L("Name", "Nome");
    public static string EqGamemodeNone => L("None (the active profile stays)", "Nenhum (o perfil ativo continua)");
    public static string EqGamemodeHint => L("KOS Engine switches this device to the gamemode profile while gamemode is on, and back afterwards.", "O KOS Engine troca este dispositivo para o perfil do Gamemode enquanto o Gamemode está ligado, e volta depois.");
    public static string EqGamemodeNowOn => L("Gamemode is on now: the device plays its gamemode profile.", "O Gamemode está ligado agora: o dispositivo toca o perfil do Gamemode dele.");
    public static string EqMasterOn => L("KOS Equalizer on", "KOS Equalizer ligado");
    public static string EqMasterOff => L("KOS Equalizer off", "KOS Equalizer desligado");
    public static string EqMasterTip => L("Off: every device plays flat at once (no audio restart); the profiles stay. On: each plays its profile again.", "Desligado: todos os dispositivos tocam plano na hora (sem reiniciar o áudio); os perfis ficam. Ligado: cada um volta a tocar o seu perfil.");
    public static string EqBypassedNote => L("KOS Equalizer is off (the switch at the top): every device plays flat; the profiles stay as they are.", "O KOS Equalizer está desligado (a chave no topo): todos os dispositivos tocam plano; os perfis ficam como estão.");
    public static string EqMasterTurnedOff => L("KOS Equalizer is off: every device plays flat.", "KOS Equalizer desligado: todos os dispositivos tocam plano.");
    public static string EqMasterTurnedOn => L("KOS Equalizer is on: each device plays its profile again.", "KOS Equalizer ligado: cada dispositivo volta a tocar o seu perfil.");
    public static string EqNewName => L("Profile", "Perfil");
    public static string EqImportedName => L("Imported", "Importado");
    public static string EqPresetFootsteps => L("Footsteps (FPS)", "Passos (FPS)");
    public static string EqNameLength => L("A name has 1 to 64 characters.", "Um nome tem de 1 a 64 caracteres.");
    public static string EqNameTaken => L("Another profile has this name.", "Outro perfil já tem este nome.");
    // ---------- volume leveler ----------
    public static string EqLevelerTitle => L("Volume leveler", "Nivelador de volume");
    public static string EqLevelerToggle => L("Level the volume", "Nivelar o volume");
    public static string EqLevelerTargetLabel => L("Target level", "Nível alvo");
    public static string EqLevelerQuiet => L("Quieter (-24 dB)", "Mais baixo (-24 dB)");
    public static string EqLevelerNormal => "Normal (-20 dB)";
    public static string EqLevelerLoud => L("Louder (-16 dB)", "Mais alto (-16 dB)");
    public static string EqLevelerHint => L("Evens out quiet and loud sound after the equalizer: raises quiet parts by up to 12 dB, lowers loud ones, and never lets a peak past -1 dB. Silence and background hiss aren't raised. Applies whatever profile plays; off when KOS Equalizer is switched off.", "Iguala sons baixos e altos depois do equalizador: aumenta as partes baixas em até 12 dB, abaixa as altas e nunca deixa um pico passar de -1 dB. Silêncio e chiado de fundo não são aumentados. Vale para qualquer perfil que esteja tocando; desliga quando o KOS Equalizer é desligado.");
    public static string EqLevelerSet(bool on, string target) => on ? L($"Volume leveler on: {target}.", $"Nivelador de volume ligado: {target}.") : L("Volume leveler off.", "Nivelador de volume desligado.");
    // ---------- KOS Mic (recording devices) ----------
    public static string MicDenoiseTitle => L("Noise suppression", "Supressão de ruído");
    public static string MicDenoiseToggle => L("Remove background noise", "Remover o ruído de fundo");
    public static string MicDenoiseStrength => L("Strength", "Intensidade");
    public static string MicDenoiseHint => L("KOS Mic removes fans, keyboards and hum from this microphone, for every program that records from it (calls and games included). It adds about 20 ms of delay. Lower strength keeps some of the original sound. Off when KOS Equalizer is switched off.", "O KOS Mic tira ventoinhas, teclado e zumbido deste microfone, para todo programa que grava dele (chamadas e jogos também). Acrescenta cerca de 20 ms de atraso. Uma intensidade menor mantém parte do som original. Desliga quando o KOS Equalizer é desligado.");
    public static string MicDenoiseSet(bool on) => on ? L("Noise suppression on.", "Supressão de ruído ligada.") : L("Noise suppression off.", "Supressão de ruído desligada.");
    public static string MicGateTitle => L("Noise gate", "Noise gate");
    public static string MicGateToggle => L("Silence the microphone below a level", "Silenciar o microfone abaixo de um nível");
    public static string MicGateHint => L("Mutes the microphone while the sound stays below the threshold and opens it when you speak: attack is how fast it opens, hold how long it stays open after you stop, release how fast it closes. Runs after noise suppression. Off when KOS Equalizer is switched off.", "Deixa o microfone mudo enquanto o som fica abaixo do limiar e abre quando você fala: ataque é a rapidez com que abre, retenção quanto tempo fica aberto depois que você para, liberação a rapidez com que fecha. Roda depois da supressão de ruído. Desliga quando o KOS Equalizer é desligado.");
    public static string MicGateThreshold => L("Threshold", "Limiar");
    public static string MicGateAttack => L("Attack", "Ataque");
    public static string MicGateHold => L("Hold", "Retenção");
    public static string MicGateRelease => L("Release", "Liberação");
    public static string MicGateMeter => L("Level now", "Nível agora");
    public static string MicGateSet(bool on) => on ? L("Noise gate on.", "Noise gate ligado.") : L("Noise gate off.", "Noise gate desligado.");
    public static string MicGateLevel(string level, bool open) => open ? L($"{level}: open", $"{level}: aberto") : L($"{level}: closed", $"{level}: fechado");
    public static string MicGateNoLevel => L("No level from the microphone yet: a program has to be recording from it.", "Nenhum nível do microfone ainda: algum programa precisa estar gravando dele.");
    public static string EqCopyName(string name) => L($"{name} copy", $"Cópia de {name}");
    public static string EqConfigFailed(string error) => L($"The profiles couldn't be read, so nothing is saved over them: {error}", $"Não foi possível ler os perfis, então nada é salvo por cima deles: {error}");
    public static string EqActiveSet(string? profile) => L($"Active profile: {profile ?? "flat"}.", $"Perfil ativo: {profile ?? "plano"}.");
    public static string EqCreated(string profile) => L($"Created {profile}.", $"{profile} criado.");
    public static string EqDeleted(string profile) => L($"Deleted {profile}.", $"{profile} excluído.");
    public static string EqRenamed(string from, string to) => L($"Renamed {from} to {to}.", $"{from} renomeado para {to}.");
    /// <summary>After a save: what the device plays now (the settings file was written and read back), or that it plays once on.</summary>
    public static string EqPlays(string device, bool on, string? profile) =>
        on ? L($"{device} plays {profile ?? "flat"}.", $"{device} toca {profile ?? "plano"}.") : L($"Saved; it plays once KOS Equalizer is on for {device}.", $"Salvo; toca quando o KOS Equalizer for ligado em {device}.");
    public static string EqApplyFailed(string device, string error) => L($"{device}: saving or playing the profile failed: {error}", $"{device}: falha ao salvar ou tocar o perfil: {error}");
    public static string EqMasterFailed(string error) => L($"The switch didn't take: {error}", $"A chave não pegou: {error}");
    public static string EqMasterNotAll(bool off, IEnumerable<string> devices) => L($"KOS Equalizer is {(off ? "off" : "on")}, but these devices don't play {(off ? "flat" : "their profile")} (details in the log): {string.Join(", ", devices)}", $"KOS Equalizer {(off ? "desligado" : "ligado")}, mas estes dispositivos não tocam {(off ? "plano" : "o seu perfil")} (detalhes no log): {string.Join(", ", devices)}");

    // ---------- editor ----------
    public static string EqEditorTitle => "Editor";
    public static string EqParametric => L("Parametric", "Paramétrico");
    public static string EqPreamp => L("Preamp", "Pré-amp");
    public static string EqSuggestedTip => L("A preamp that keeps the curve at or below 0 dB, so loud passages don't clip.", "Um pré-amp que mantém a curva em 0 dB ou abaixo, para trechos altos não distorcerem.");
    public static string EqFlatEditor => L("Flat: the device plays unchanged. Choose a profile above or create one.", "Plano: o dispositivo toca sem alteração. Escolha um perfil acima ou crie um.");
    public static string EqAddBand => L("Add band", "Adicionar banda");
    public static string EqRemoveBand => L("Remove band", "Remover banda");
    public static string EqBandOn => L("On", "Ligada");
    public static string EqType => L("Type", "Tipo");
    public static string EqFrequencyHeader => L("Frequency (Hz)", "Frequência (Hz)");
    public static string EqGainHeader => L("Gain (dB)", "Ganho (dB)");
    public static string EqFrequency => L("frequency", "frequência");
    public static string EqGain => L("gain", "ganho");
    public static string EqQ => "Q";
    public static string EqNoBands => L("No bands yet: Add band puts a peak filter at 1 kHz.", "Nenhuma banda ainda: Adicionar banda põe um filtro de pico em 1 kHz.");
    public static string EqResponse => L("Frequency response", "Resposta de frequência");
    public static string EqGraphicBands(int bands) => L($"{bands} bands", $"{bands} bandas");
    public static string EqSuggested(double preamp) => L($"Suggested ({EqDb(preamp)})", $"Sugerido ({EqDb(preamp)})");
    public static string EqNotANumber(int band, string field) => L($"Band {band}: the {field} isn't a number.", $"Banda {band}: o valor de {field} não é um número.");
    public static string EqFilterName(EqFilterType type) => type switch
    {
        EqFilterType.LowShelf => L("Low shelf", "Shelf de graves"), EqFilterType.HighShelf => L("High shelf", "Shelf de agudos"), EqFilterType.LowPass => L("Low pass", "Passa-baixa"),
        EqFilterType.HighPass => L("High pass", "Passa-alta"), EqFilterType.Notch => "Notch", EqFilterType.BandPass => L("Band pass", "Passa-banda"), _ => L("Peak", "Pico"),
    };
    public static string EqDb(double db) => $"{EqDbShort(db)} dB";
    public static string EqDbShort(double db) => db.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture);
    /// <summary>"31.5", "1k", "1.25k", "12.5k".</summary>
    public static string EqHz(double hz) => hz >= 1000 ? (hz / 1000).ToString("0.##", CultureInfo.InvariantCulture) + "k" : hz.ToString("0.#", CultureInfo.InvariantCulture);
    /// <summary>A band's number as the editor shows it (a dot for decimals, like the import format).</summary>
    public static string EqNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    public static string EqGraphicTip(double hz, double db) => $"{EqHz(hz)} Hz: {EqDb(db)}";

    // ---------- import and export ----------
    public static string EqImportTitle => L("Import and export", "Importar e exportar");
    public static string EqImportFile => L("Import a file…", "Importar um arquivo…");
    public static string EqExport => L("Export…", "Exportar…");
    public static string EqPasteLabel => L("Or paste Equalizer APO or AutoEQ text (Preamp, Filter and GraphicEQ lines):", "Ou cole texto do Equalizer APO ou do AutoEQ (linhas Preamp, Filter e GraphicEQ):");
    public static string EqImportPaste => L("Import text", "Importar texto");
    public static string EqExportHint => L("Export writes the active profile as Equalizer APO text.", "Exportar grava o perfil ativo como texto do Equalizer APO.");
    public static string EqFileFilter => L("Equalizer text (*.txt)|*.txt|All files (*.*)|*.*", "Texto de equalizador (*.txt)|*.txt|Todos os arquivos (*.*)|*.*");
    public static string EqImportDialogTitle => L("Import an equalizer profile", "Importar um perfil de equalizador");
    public static string EqExportDialogTitle => L("Export the profile", "Exportar o perfil");
    public static string EqImportTooBigKb(int kb) => L($"The file is larger than {kb} KB: not an equalizer profile.", $"O arquivo tem mais de {kb} KB: não é um perfil de equalizador.");
    public static string EqImportNotText => L("Not a text file: nothing was imported.", "Não é um arquivo de texto: nada foi importado.");
    public static string EqImportOutOfRange(string problem) => L($"Not imported: {problem}", $"Não importado: {problem}");
    public static string EqImportCorrection => L("Import a correction file…", "Importar um arquivo de correção…");
    public static string EqImportCorrectionTip => L("A model's ParametricEQ.txt from the AutoEq project's site, or any Equalizer APO text: it becomes a profile.",
        "O ParametricEQ.txt de um modelo, do site do projeto AutoEq, ou qualquer texto do Equalizer APO: vira um perfil.");
    public static string EqFindTitle => L("Headphones", "Fones de ouvido");
    public static string EqFind => L("Find my headphones", "Encontrar meus fones");
    public static string EqFindNote => L("A ready-made correction for your model, from the AutoEq project, saved as a profile you can edit and delete. Only when you click: the list of models (about 0.5 MB), then the chosen model's file, from raw.githubusercontent.com over HTTPS. The second address names the chosen model, and GitHub sees this PC's IP address as any site does; nothing else is sent, and the search runs on this PC.",
        "Uma correção pronta para o seu modelo, do projeto AutoEq, salva como um perfil que dá para editar e apagar. Só ao clicar: a lista de modelos (cerca de 0,5 MB) e depois o arquivo do modelo escolhido, de raw.githubusercontent.com por HTTPS. O segundo endereço traz o nome do modelo escolhido, e o GitHub vê o IP deste PC como qualquer site; nada mais é enviado, e a busca roda neste PC.");
    public static string EqFindSearch => L("Model", "Modelo");
    public static string EqFindTimedOut(int seconds) => L($"no complete answer in {seconds} s", $"sem resposta completa em {seconds} s");
    public static string EqFindListChanged => L("Refused: the list of models isn't the one this Toolbox knows (its content changed). Use Import a correction file.",
        "Recusado: a lista de modelos não é a que este Toolbox conhece (o conteúdo mudou). Use Importar um arquivo de correção.");
    public static string EqFindOddBand => L("Not added: this correction has a band outside 20 Hz to 20 kHz, or one switched off, which a downloaded correction may not have.",
        "Não adicionado: esta correção tem uma banda fora de 20 Hz a 20 kHz, ou uma desligada, o que uma correção baixada não pode ter.");
    public static string EqFindTooLoud(string peak) => L($"Not added: this correction would make the sound louder (up to +{peak} dB with its preamp). A downloaded correction may only lower it.",
        $"Não adicionado: esta correção deixaria o som mais alto (até +{peak} dB com o preamp). Uma correção baixada só pode baixá-lo.");
    public static string EqFindResults => L("Models found", "Modelos encontrados");
    public static string EqFindAdd => L("Add this correction", "Adicionar esta correção");
    public static string EqFindLoading => L("Downloading the list of models…", "Baixando a lista de modelos…");
    public static string EqFindTypeModel(int count) => L($"{count:N0} models. Type your headphones' brand and model.", $"{count:N0} modelos. Digite a marca e o modelo dos fones.");
    public static string EqFindNone => L("No model has every word of the search. Try fewer words, or Import a correction file.", "Nenhum modelo tem todas as palavras da busca. Tente menos palavras, ou Importar um arquivo de correção.");
    public static string EqFindAdding(string model) => L($"Downloading the correction for {model}…", $"Baixando a correção de {model}…");
    public static string EqFindAdded(string profile, string source) => L($"Added {profile}: an AutoEq result, measured by {source}.", $"{profile} adicionado: um resultado do AutoEq, medido por {source}.");
    public static string EqFindWrongHost(string host) => L($"Refused: only raw.githubusercontent.com is asked, not {host}.", $"Recusado: só raw.githubusercontent.com é consultado, não {host}.");
    public static string EqFindNoAnswer(string host, string error) => L($"{host} didn't answer ({error}). Check the connection, or use Import a correction file.", $"{host} não respondeu ({error}). Verifique a conexão, ou use Importar um arquivo de correção.");
    public static string EqFindRedirect(string host) => L($"Refused: the answer sent the request elsewhere ({host}); KOS doesn't follow it.", $"Recusado: a resposta mandou o pedido para outro lugar ({host}); o KOS não segue.");
    public static string EqFindGone => L("That file isn't there any more (the project may have moved it). Search the list again in a new run of KOS Toolbox, or use Import a correction file.",
        "Esse arquivo não está mais lá (o projeto pode ter mudado de lugar). Busque de novo numa nova execução do KOS Toolbox, ou use Importar um arquivo de correção.");
    public static string EqFindStatus(int code) => L($"The server answered {code}: nothing was downloaded.", $"O servidor respondeu {code}: nada foi baixado.");
    public static string EqFindNotText(string type) => L($"Refused: the answer isn't text ({type}).", $"Recusado: a resposta não é texto ({type}).");
    public static string EqFindTooBig(int kb) => L($"Refused: the answer is larger than {kb} KB.", $"Recusado: a resposta tem mais de {kb} KB.");
    public static string EqFindListEmpty => L("The list has no model KOS can read (its format may have changed). Use Import a correction file.", "A lista não tem nenhum modelo que o KOS consiga ler (o formato pode ter mudado). Use Importar um arquivo de correção.");
    public static string AboutHeadphones => L("Find my headphones (Audio › Equalizer) uses the AutoEq project's results (github.com/jaakkopasanen/AutoEq, its code under the MIT license); each correction comes from the measurements of the source the Toolbox names when it adds it.",
        "Encontrar meus fones (Áudio › Equalizador) usa os resultados do projeto AutoEq (github.com/jaakkopasanen/AutoEq, código sob a licença MIT); cada correção vem das medições da fonte que o Toolbox informa ao adicioná-la.");
    public static string EqImportNothing => L("Nothing to import: no Preamp, Filter or GraphicEQ line was understood.", "Nada para importar: nenhuma linha Preamp, Filter ou GraphicEQ foi entendida.");
    public static string EqImported(string profile) => L($"Imported {profile}.", $"{profile} importado.");
    public static string EqImportFailed(string error) => L($"Importing failed: {error}", $"Falha ao importar: {error}");
    public static string EqImportIgnored(IReadOnlyList<string> lines) =>
        L("Left out of the import: ", "Ficou fora da importação: ") + string.Join("; ", lines.Take(5)) + (lines.Count > 5 ? L($"; and {lines.Count - 5} more.", $"; e mais {lines.Count - 5}.") : ".");
    public static string EqExported(string profile, string path) => L($"Exported {profile} to {path}.", $"{profile} exportado para {path}.");
    public static string EqExportFailed(string error) => L($"Exporting failed: {error}", $"Falha ao exportar: {error}");

    // ---------- device settings and the list ----------
    public static string EqDeviceSettings => L("Windows audio settings", "Configurações de áudio do Windows");
    public static string EqRowOn => L("KOS Equalizer on", "KOS Equalizer ligado");
    public static string EqRowOff => L("Off", "Desligado");
    public static string EqRowOther => OtherEq;
    public static string EqRowChanged => L("Changed since", "Mudou desde então");
    public static string EqRowUnsupported => L("Not available", "Indisponível");
    /// <summary>The list's second line: default, not connected, KOS Equalizer's state and the active profile.</summary>
    public static string EqRowText(bool isDefault, bool connected, string? state, string? profile) => string.Join(" · ", new[]
    {
        isDefault ? AudioDefaultBadge : null, connected ? null : EqNotConnected, state, profile,
    }.Where(s => !string.IsNullOrEmpty(s)));
}
