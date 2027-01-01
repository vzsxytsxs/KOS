#pragma once
#include <atomic>
// Every text KOS Video shows, in English and Portuguese (Brazil), in one place: the app's texts live with the app's code.
// Each one is a Pair { L"English", L"Portugu\u00EAs" } (non-ASCII as \u escapes) with the same printf specifiers in both;
// KosToolbox.Core.Tests' KosVideoTextTests reads this file and holds that. Call sites read Text::Name() (the current language's).
namespace KosVideo::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, as the other KOS apps read it; never Windows' language).
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    // ---- The window ----
    /// The name is the same in both languages.
    inline const Pair App{ L"KOS Video", L"KOS Video" };
    inline const Pair Empty{ L"Drop a video here, or press Ctrl+O to open one", L"Solte um v\u00EDdeo aqui, ou aperte Ctrl+O para abrir um" };
    inline const Pair OpenTitle{ L"Open a video", L"Abrir um v\u00EDdeo" };
    inline const Pair OpenFilter{ L"Videos", L"V\u00EDdeos" };
    inline const Pair AllFiles{ L"All files", L"Todos os arquivos" };

    // ---- The buttons (their tips say the key) ----
    inline const Pair Open{ L"Open (Ctrl+O)", L"Abrir (Ctrl+O)" };
    inline const Pair Play{ L"Play (Space)", L"Reproduzir (Espa\u00E7o)" };
    inline const Pair Pause{ L"Pause (Space)", L"Pausar (Espa\u00E7o)" };
    inline const Pair Previous{ L"Previous video in the folder (Page Up)", L"V\u00EDdeo anterior da pasta (Page Up)" };
    inline const Pair Next{ L"Next video in the folder (Page Down)", L"Pr\u00F3ximo v\u00EDdeo da pasta (Page Down)" };
    inline const Pair Mute{ L"Mute (M)", L"Sem som (M)" };
    inline const Pair Unmute{ L"Sound on (M)", L"Ligar o som (M)" };
    inline const Pair FullScreen{ L"Full screen (F11)", L"Tela cheia (F11)" };
    inline const Pair LeaveFullScreen{ L"Leave full screen (F11 or Esc)", L"Sair da tela cheia (F11 ou Esc)" };
    inline const Pair Info{ L"Information and metadata (Ctrl+I)", L"Informa\u00E7\u00F5es e metadados (Ctrl+I)" };
    inline const Pair Edit{ L"Cut and remove sound (Ctrl+E)", L"Cortar e remover o som (Ctrl+E)" };

    // ---- Cutting ----
    inline const Pair MarkStart{ L"Start", L"In\u00EDcio" };
    inline const Pair MarkStartTip{ L"The marked part starts at the frame on screen (I)", L"A parte marcada come\u00E7a no quadro que est\u00E1 na tela (I)" };
    inline const Pair MarkEnd{ L"End", L"Fim" };
    inline const Pair MarkEndTip{ L"The marked part ends at the frame on screen (O)", L"A parte marcada termina no quadro que est\u00E1 na tela (O)" };
    inline const Pair Keep{ L"Keep", L"Manter" };
    inline const Pair KeepTip{ L"Keep the marked part and remove the rest", L"Manter a parte marcada e remover o resto" };
    inline const Pair Remove{ L"Remove", L"Remover" };
    inline const Pair RemoveTip{ L"Remove the marked part and join what is left", L"Remover a parte marcada e juntar o que sobra" };
    inline const Pair Fast{ L"Fast", L"R\u00E1pido" };
    inline const Pair FastTip{ L"Nothing is encoded again: no quality is lost, and the cut falls on the nearest key frame", L"Nada \u00E9 recodificado: n\u00E3o perde qualidade, e o corte cai no quadro-chave mais pr\u00F3ximo" };
    inline const Pair Exact{ L"Exact", L"Exato" };
    inline const Pair ExactTip{ L"The cut falls on the frame you marked. The video is encoded again: slower, with a small quality loss", L"O corte cai no quadro que voc\u00EA marcou. O v\u00EDdeo \u00E9 recodificado: mais lento, com pequena perda de qualidade" };
    inline const Pair NoSound{ L"Remove the sound", L"Remover o som" };
    inline const Pair SaveCopy{ L"Save a copy", L"Salvar uma c\u00F3pia" };
    inline const Pair SaveCopyTip{ L"Writes a new MP4 file beside the original, never over a file that exists (Ctrl+S)", L"Grava um arquivo MP4 novo ao lado do original, nunca por cima de um arquivo que existe (Ctrl+S)" };
    inline const Pair Replace{ L"Replace the original", L"Substituir o original" };
    inline const Pair ReplaceTip{ L"The new file is written beside the original and checked; only then it takes the original's place", L"O arquivo novo \u00E9 gravado ao lado do original e verificado; s\u00F3 ent\u00E3o toma o lugar do original" };
    inline const Pair ReplaceOffFormat{ L"The result is an MP4 file: it can't take the place of a file of another type. Save a copy", L"O resultado \u00E9 um arquivo MP4: n\u00E3o pode tomar o lugar de um arquivo de outro tipo. Salve uma c\u00F3pia" };
    inline const Pair Cancel{ L"Cancel", L"Cancelar" };
    inline const Pair Busy{ L"Wait for the file being written, or cancel it (Esc)", L"Espere o arquivo que est\u00E1 sendo gravado, ou cancele (Esc)" };
    inline const Pair MarksNeeded{ L"Mark where the part starts and where it ends", L"Marque onde a parte come\u00E7a e onde termina" };
    /// Where the cut really falls, under the bar: from, to, length.
    inline const Pair CutFalls{ L"The cut will be %s to %s (%s)", L"O corte ser\u00E1 de %s a %s (%s)" };
    inline const Pair RemovalFalls{ L"%s to %s will be removed; %s is left", L"De %s a %s ser\u00E1 removido; sobra %s" };
    inline const Pair WholeVideo{ L"The whole video, without its sound", L"O v\u00EDdeo inteiro, sem o som" };
    inline const Pair NothingToSave{ L"Mark a part or choose to remove the sound first", L"Marque uma parte ou escolha remover o som primeiro" };
    inline const Pair Writing{ L"Writing... %d%%", L"Gravando... %d%%" };
    inline const Pair Encoding{ L"Encoding... %d%%", L"Recodificando... %d%%" };
    /// What goes between parentheses in a copy's name: "clip (cut).mp4".
    inline const Pair SuffixCut{ L"cut", L"corte" };
    inline const Pair SuffixNoSound{ L"no sound", L"sem som" };
    inline const Pair SuffixClean{ L"no metadata", L"sem metadados" };

    // ---- The notice after saving ----
    inline const Pair SavedAs{ L"Saved as %s", L"Salvo como %s" };
    inline const Pair Replaced{ L"%s was replaced", L"%s foi substitu\u00EDdo" };
    inline const Pair Canceled{ L"Canceled. Nothing was written", L"Cancelado. Nada foi gravado" };
    inline const Pair CantWrite{ L"The file couldn't be written (error %lu). Nothing changed", L"N\u00E3o foi poss\u00EDvel gravar o arquivo (erro %lu). Nada mudou" };
    inline const Pair CantEncode{ L"Windows couldn't write this video (error 0x%08lX). Nothing changed", L"O Windows n\u00E3o conseguiu gravar este v\u00EDdeo (erro 0x%08lX). Nada mudou" };
    inline const Pair NotAsPlanned{ L"The video didn't read as expected, so nothing was written. Try the exact cut", L"O v\u00EDdeo n\u00E3o foi lido como esperado, ent\u00E3o nada foi gravado. Tente o corte exato" };
    inline const Pair CheckFailed{ L"The new file didn't pass the check and was deleted. Nothing changed", L"O arquivo novo n\u00E3o passou na verifica\u00E7\u00E3o e foi apagado. Nada mudou" };
    inline const Pair CantReplace{ L"The original couldn't be replaced (error %lu). It is untouched", L"N\u00E3o foi poss\u00EDvel substituir o original (erro %lu). Ele est\u00E1 intacto" };
    inline const Pair SubtitlesDropped{ L"The cut doesn't keep the subtitle track", L"O corte n\u00E3o mant\u00E9m a faixa de legenda" };

    // ---- Why a video can't be edited (the buttons are off and their tip says this) ----
    inline const Pair OnlyMp4{ L"Cutting and cleaning work on MP4, M4V, MOV and 3GP files. This format only plays", L"Cortar e limpar funcionam em arquivos MP4, M4V, MOV e 3GP. Este formato s\u00F3 reproduz" };
    inline const Pair Fragmented{ L"This MP4 is fragmented (made for streaming): it plays, but can't be edited", L"Este MP4 \u00E9 fragmentado (feito para streaming): reproduz, mas n\u00E3o pode ser editado" };
    inline const Pair Protected{ L"This file is protected or compressed: it can't be edited", L"Este arquivo \u00E9 protegido ou comprimido: n\u00E3o pode ser editado" };
    inline const Pair Damaged{ L"This file is damaged or cut short (%hs): it can't be edited", L"Este arquivo est\u00E1 danificado ou incompleto (%hs): n\u00E3o pode ser editado" };
    inline const Pair TooBig{ L"This file has more frames or tracks than KOS Video edits", L"Este arquivo tem mais quadros ou faixas do que o KOS Video edita" };
    inline const Pair Unreadable{ L"The file can't be read", L"O arquivo n\u00E3o pode ser lido" };
    inline const Pair NoVideoTrack{ L"There is no video in this file: nothing to cut", L"N\u00E3o h\u00E1 v\u00EDdeo neste arquivo: nada a cortar" };
    inline const Pair ManyVideos{ L"This file has more than one video track: it can't be cut", L"Este arquivo tem mais de uma faixa de v\u00EDdeo: n\u00E3o pode ser cortado" };
    inline const Pair SoundFormat{ L"The sound's format can't be copied to a new MP4: it can't be cut", L"O formato do som n\u00E3o pode ser copiado para um MP4 novo: n\u00E3o pode ser cortado" };
    inline const Pair NothingLeft{ L"Nothing would be left", L"N\u00E3o sobraria nada" };
    inline const Pair TooShort{ L"The marked part is shorter than the distance between key frames. Use the exact cut", L"A parte marcada \u00E9 menor que a dist\u00E2ncia entre quadros-chave. Use o corte exato" };
    inline const Pair Overlap{ L"This file stores video or sound where its metadata is: removing it would damage the video, so nothing is removed", L"Este arquivo guarda v\u00EDdeo ou som onde ficam os metadados: remover danificaria o v\u00EDdeo, ent\u00E3o nada \u00E9 removido" };

    // ---- Why a video doesn't play ----
    inline const Pair CantOpen{ L"This video can't be opened (error 0x%08lX)", L"Este v\u00EDdeo n\u00E3o pode ser aberto (erro 0x%08lX)" };
    inline const Pair NotFound{ L"The file isn't there anymore", L"O arquivo n\u00E3o est\u00E1 mais l\u00E1" };
    inline const Pair NoAccess{ L"Windows doesn't let this file be read", L"O Windows n\u00E3o permite ler este arquivo" };
    inline const Pair NotAFile{ L"KOS Video opens files on this PC, not web addresses, devices or a file's hidden streams", L"O KOS Video abre arquivos deste PC, n\u00E3o endere\u00E7os da web, dispositivos ou fluxos ocultos de um arquivo" };
    inline const Pair NotAVideoName{ L"The file's name doesn't end like a video's, so its metadata isn't removed", L"O nome do arquivo n\u00E3o termina como o de um v\u00EDdeo; os metadados n\u00E3o s\u00E3o removidos" };
    inline const Pair NoMediaFeatures{ L"This Windows has no media features (the Media Feature Pack is missing), so no video can be played", L"Este Windows n\u00E3o tem os recursos de m\u00EDdia (falta o Media Feature Pack), ent\u00E3o nenhum v\u00EDdeo pode ser reproduzido" };
    inline const Pair UnknownFormat{ L"KOS Video doesn't play this format. It plays what Windows plays: MP4, MOV, MKV, WebM, AVI, WMV, TS, MPG; not FLV", L"O KOS Video n\u00E3o reproduz este formato. Ele reproduz o que o Windows reproduz: MP4, MOV, MKV, WebM, AVI, WMV, TS, MPG; n\u00E3o FLV" };
    inline const Pair NoVideoDecoder{ L"This Windows has no decoder for this video (%s)", L"Este Windows n\u00E3o tem decodificador para este v\u00EDdeo (%s)" };
    inline const Pair NoSoundDecoder{ L"Playing without sound: Windows has no decoder for it (%s). AC-3 and DTS are not supported", L"Reproduzindo sem som: o Windows n\u00E3o tem decodificador para ele (%s). AC-3 e DTS n\u00E3o s\u00E3o suportados" };

    // ---- Subtitles ----
    inline const Pair Subtitles{ L"Subtitles (V turns them on or off)", L"Legendas (V liga ou desliga)" };
    inline const Pair SubtitlesOff{ L"Off", L"Desligado" };
    inline const Pair SubtitlesOpen{ L"Open file...", L"Abrir arquivo..." };
    inline const Pair SubtitleSize{ L"Text size", L"Tamanho do texto" };
    inline const Pair SizeSmall{ L"Small", L"Pequeno" };
    inline const Pair SizeMedium{ L"Medium", L"M\u00E9dio" };
    inline const Pair SizeLarge{ L"Large", L"Grande" };
    inline const Pair SubtitleFilter{ L"Subtitles (.srt, .vtt)", L"Legendas (.srt, .vtt)" };
    inline const Pair SubtitleOpenTitle{ L"Open a subtitle file", L"Abrir um arquivo de legenda" };
    inline const Pair SubtitleUnreadable{ L"No subtitles could be read from %s", L"N\u00E3o foi poss\u00EDvel ler legendas de %s" };
    inline const Pair SubtitleNoVideo{ L"Open the video first, then its subtitle file", L"Abra o v\u00EDdeo primeiro, depois o arquivo de legenda" };
    /// A track the file carries that isn't shown, after its name in the list.
    inline const Pair SubtitlePicture{ L"picture subtitles, not shown", L"legenda em imagem, n\u00E3o \u00E9 mostrada" };
    inline const Pair SubtitleFormat{ L"format not read", L"formato n\u00E3o lido" };
    inline const Pair SubtitleCompressed{ L"compressed, not read", L"comprimida, n\u00E3o \u00E9 lida" };
    inline const Pair SubtitleTrack{ L"Track %u", L"Faixa %u" };
    /// The delay, with its sign: "+0.2".
    inline const Pair SubtitleDelay{ L"Subtitle delay: %s s", L"Atraso da legenda: %s s" };

    // ---- The information panel ----
    inline const Pair InfoTitle{ L"Information", L"Informa\u00E7\u00F5es" };
    inline const Pair InfoFile{ L"File", L"Arquivo" };
    inline const Pair InfoSize{ L"Size", L"Tamanho" };
    inline const Pair InfoLength{ L"Length", L"Dura\u00E7\u00E3o" };
    inline const Pair InfoVideo{ L"Video", L"V\u00EDdeo" };
    inline const Pair InfoSound{ L"Sound", L"Som" };
    inline const Pair InfoNoSound{ L"No sound", L"Sem som" };
    inline const Pair VideoFormat{ L"%s, %u x %u, %.2f frames a second", L"%s, %u x %u, %.2f quadros por segundo" };
    inline const Pair SoundFormatLine{ L"%s, %u Hz, %u channels", L"%s, %u Hz, %u canais" };
    inline const Pair MetadataTitle{ L"Metadata found", L"Metadados encontrados" };
    inline const Pair MetadataNone{ L"None found", L"Nenhum encontrado" };
    inline const Pair MetadataUnknown{ L"KOS Video only reads the metadata of MP4, M4V, MOV and 3GP files", L"O KOS Video s\u00F3 l\u00EA os metadados de arquivos MP4, M4V, MOV e 3GP" };
    inline const Pair StillReading{ L"Reading the file...", L"Lendo o arquivo..." };
    inline const Pair RemoveMetadata{ L"Remove all metadata", L"Remover todos os metadados" };
    inline const Pair RemoveMetadataTip{ L"Writes a copy without the metadata; the video and the sound are not touched", L"Grava uma c\u00F3pia sem os metadados; o v\u00EDdeo e o som n\u00E3o s\u00E3o tocados" };
    inline const Pair NothingToRemove{ L"There is nothing to remove", L"N\u00E3o h\u00E1 nada a remover" };
    inline const Pair StaysInVideo{ L"found, not removable without re-encoding", L"encontrado, n\u00E3o remov\u00EDvel sem recodificar" };
    inline const Pair Stays{ L"found, not removable", L"encontrado, n\u00E3o remov\u00EDvel" };
    inline const Pair CleanedAs{ L"Metadata removed. Saved as %s", L"Metadados removidos. Salvo como %s" };
    inline const Pair CleanedButLeft{ L"Metadata removed, except what is inside the video itself. Saved as %s", L"Metadados removidos, exceto o que est\u00E1 dentro do pr\u00F3prio v\u00EDdeo. Salvo como %s" };
    inline const Pair CleanLeftSomething{ L"Something was still in the copy, so it was deleted. Nothing changed", L"Ainda havia algo na c\u00F3pia, ent\u00E3o ela foi apagada. Nada mudou" };

    // What each piece of metadata is (VideoCore's Mark, in its order).
    inline const Pair WithoutAdminOff{ L"Open without administrator rights: off", L"Abrir sem direitos de administrador: desligado" };
    inline const Pair WithoutAdminOn{ L"Open without administrator rights: on", L"Abrir sem direitos de administrador: ligado" };
    inline const Pair WithoutAdminNote{ L"Adds security when opening files from the internet, in exchange for a slower open. It counts from the next time KOS Video opens.", L"Aumenta a seguran\u00E7a ao abrir arquivos da internet, em troca de uma abertura mais lenta. Vale a partir da pr\u00F3xima vez que o KOS Video abrir." };
    inline const Pair MarkTitle{ L"Title", L"T\u00EDtulo" };
    inline const Pair MarkAuthor{ L"Author", L"Autor" };
    inline const Pair MarkComment{ L"Comment", L"Coment\u00E1rio" };
    inline const Pair MarkLocation{ L"Location", L"Localiza\u00E7\u00E3o" };
    inline const Pair MarkMake{ L"Camera make", L"Marca da c\u00E2mera" };
    inline const Pair MarkModel{ L"Camera model", L"Modelo da c\u00E2mera" };
    inline const Pair MarkSoftware{ L"Program", L"Programa" };
    inline const Pair MarkDate{ L"Date", L"Data" };
    inline const Pair MarkCover{ L"Cover picture", L"Imagem de capa" };
    inline const Pair MarkChapters{ L"Chapters", L"Cap\u00EDtulos" };
    inline const Pair MarkXmp{ L"XMP block", L"Bloco XMP" };
    inline const Pair MarkDates{ L"Dates the file was made and changed", L"Datas de cria\u00E7\u00E3o e altera\u00E7\u00E3o do arquivo" };
    inline const Pair MarkNames{ L"Track names", L"Nomes das faixas" };
    inline const Pair MarkEncoder{ L"Encoder name", L"Nome do codificador" };
    inline const Pair MarkDataTrack{ L"Data track (GPS, time code)", L"Faixa de dados (GPS, c\u00F3digo de tempo)" };
    inline const Pair MarkLeftover{ L"Bytes in unused space", L"Bytes em espa\u00E7o n\u00E3o usado" };
    inline const Pair MarkOther{ L"Other", L"Outro" };
    inline const Pair MarkInVideo{ L"Encoder's mark inside the video", L"Marca do codificador dentro do v\u00EDdeo" };
}
