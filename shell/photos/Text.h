#pragma once
#include <atomic>
// Every text KOS Photos shows, in English and Portuguese (Brazil), in one place: the app's texts live with the app's code.
// Each one is a Pair { L"English", L"Portuguese" } (non-ASCII as \u escapes: the compiler doesn't read these files as UTF-8) with the
// same printf specifiers in both;
// KosToolbox.Core.Tests' KosPhotosTextTests reads this file and holds that. Call sites read Text::Name() (the current language's).
namespace KosPhotos::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, as UiLanguage reads it; never Windows' language). Read once
    /// when the app starts (KosPhotos.cpp's ReadLanguage).
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    inline const Pair AppName{ L"KOS Photos", L"KOS Photos" };
    inline const Pair TitleWithFile{ L"%s \u2013 KOS Photos", L"%s \u2013 KOS Photos" };
    inline const Pair Empty{ L"Drop a picture here, or press Ctrl+O", L"Solte uma imagem aqui ou pressione Ctrl+O" };
    inline const Pair OpenFilter{ L"Pictures", L"Imagens" };
    inline const Pair AllFiles{ L"All files", L"Todos os arquivos" };
    inline const Pair Position{ L"%d of %d", L"%d de %d" };

    // the bar's buttons (each tip names its key)
    inline const Pair Open{ L"Open (Ctrl+O)", L"Abrir (Ctrl+O)" };
    inline const Pair Previous{ L"Previous (Left)", L"Anterior (Esquerda)" };
    inline const Pair Next{ L"Next (Right)", L"Pr\u00F3xima (Direita)" };
    inline const Pair Fit{ L"Fit to window (0)", L"Ajustar \u00E0 janela (0)" };
    inline const Pair RealSize{ L"Real size (1)", L"Tamanho real (1)" };
    inline const Pair Rotate{ L"Rotate (R)", L"Girar (R)" };
    inline const Pair RotateOff{ L"Save or undo the drawing to rotate", L"Salve ou desfa\u00E7a o desenho para girar" };
    inline const Pair DrawMode{ L"Draw (D)", L"Desenhar (D)" };
    inline const Pair Info{ L"Info (I)", L"Informa\u00E7\u00F5es (I)" };
    inline const Pair Copy{ L"Copy the picture (Ctrl+C)", L"Copiar a imagem (Ctrl+C)" };
    inline const Pair ShowInFolder{ L"Show in folder", L"Mostrar na pasta" };
    inline const Pair Delete{ L"Move to the Recycle Bin (Del)", L"Mover para a Lixeira (Del)" };
    inline const Pair FullScreen{ L"Full screen (F11)", L"Tela cheia (F11)" };

    // the drawing mode's bar
    inline const Pair Pen{ L"Pen (P)", L"Caneta (P)" };
    inline const Pair Line{ L"Line (L)", L"Linha (L)" };
    inline const Pair Arrow{ L"Arrow (A)", L"Seta (A)" };
    inline const Pair Rectangle{ L"Rectangle (R)", L"Ret\u00E2ngulo (R)" };
    inline const Pair Marker{ L"Marker (M)", L"Marca-texto (M)" };
    inline const Pair TextTool{ L"Text (T): click, type, Enter", L"Texto (T): clique, digite, Enter" };
    inline const Pair Eraser{ L"Eraser (E): paints white", L"Borracha (E): pinta de branco" };
    inline const Pair Color{ L"Color (C: the next one)", L"Cor (C: a pr\u00F3xima)" };
    inline const Pair Undo{ L"Undo (Ctrl+Z)", L"Desfazer (Ctrl+Z)" };
    inline const Pair SaveCopy{ L"Save a copy", L"Salvar uma c\u00F3pia" };
    inline const Pair SaveCopyTip{ L"Save a copy beside the original (Ctrl+S)", L"Salvar uma c\u00F3pia ao lado do original (Ctrl+S)" };
    inline const Pair Replace{ L"Replace the original", L"Substituir o original" };
    inline const Pair ReplaceOffFormat{ L"The drawing is saved as PNG here: replacing would change the file's format. Save a copy.", L"Aqui o desenho \u00E9 salvo em PNG: substituir mudaria o formato do arquivo. Salve uma c\u00F3pia." };
    inline const Pair Done{ L"Done", L"Concluir" };
    inline const Pair DoneTip{ L"Leave the drawing mode (Esc)", L"Sair do modo de desenho (Esc)" };

    // the names of the copies: "photo (edited).jpg", "photo (no metadata).jpg"
    inline const Pair SuffixEdited{ L"edited", L"editada" };
    inline const Pair SuffixNoMetadata{ L"no metadata", L"sem metadados" };

    // the info panel
    inline const Pair InfoTitle{ L"Info", L"Informa\u00E7\u00F5es" };
    inline const Pair InfoName{ L"Name", L"Nome" };
    inline const Pair InfoFolder{ L"Folder", L"Pasta" };
    inline const Pair InfoSize{ L"Dimensions", L"Dimens\u00F5es" };
    inline const Pair InfoPixels{ L"%d \u00D7 %d pixels", L"%d \u00D7 %d pixels" };
    inline const Pair InfoFormat{ L"Format", L"Formato" };
    inline const Pair InfoFrames{ L"%s, %u frames", L"%s, %u quadros" };
    inline const Pair InfoFile{ L"File size", L"Tamanho do arquivo" };
    inline const Pair InfoBytes{ L"%s bytes", L"%s bytes" };
    inline const Pair InfoKB{ L"%.1f KB", L"%.1f KB" };
    inline const Pair InfoMB{ L"%.1f MB", L"%.1f MB" };
    inline const Pair Metadata{ L"Metadata", L"Metadados" };
    inline const Pair MetaNone{ L"None found", L"Nenhum encontrado" };
    inline const Pair MetaMore{ L"and %u more", L"e mais %u" };
    inline const Pair MetaStays{ L"%s (stays)", L"%s (fica)" };
    inline const Pair MetaExif{ L"EXIF block", L"Bloco EXIF" };
    inline const Pair MetaExifFields{ L"%s fields", L"%s campos" };
    inline const Pair MetaCamera{ L"Camera", L"C\u00E2mera" };
    inline const Pair MetaDate{ L"Date", L"Data" };
    inline const Pair MetaGps{ L"Location (GPS)", L"Localiza\u00E7\u00E3o (GPS)" };
    inline const Pair MetaGpsPresent{ L"present", L"presente" };
    inline const Pair MetaSoftware{ L"Software", L"Software" };
    inline const Pair MetaAuthor{ L"Author", L"Autor" };
    inline const Pair MetaThumbnail{ L"Embedded thumbnail", L"Miniatura embutida" };
    inline const Pair MetaOrientation{ L"Orientation", L"Orienta\u00E7\u00E3o" };
    inline const Pair MetaProfile{ L"Color profile", L"Perfil de cor" };
    inline const Pair MetaXmp{ L"XMP", L"XMP" };
    inline const Pair MetaIptc{ L"IPTC", L"IPTC" };
    inline const Pair MetaComment{ L"Comment", L"Coment\u00E1rio" };
    inline const Pair MetaText{ L"Text", L"Texto" };
    inline const Pair MetaTime{ L"Last changed", L"\u00DAltima altera\u00E7\u00E3o" };
    inline const Pair MetaTrailing{ L"Data after the picture", L"Dados depois da imagem" };
    inline const Pair MetaOther{ L"Other block", L"Outro bloco" };
    inline const Pair StripCopy{ L"Save a copy without metadata", L"Salvar uma c\u00F3pia sem metadados" };
    inline const Pair StripReplace{ L"Remove from this file", L"Remover deste arquivo" };
    inline const Pair StripKeeps{ L"The picture itself is not touched. The color profile and the orientation stay, so it looks the same.", L"A imagem em si n\u00E3o \u00E9 tocada. O perfil de cor e a orienta\u00E7\u00E3o ficam, ent\u00E3o ela continua igual." };
    inline const Pair StripNothing{ L"Nothing to remove", L"Nada para remover" };
    inline const Pair StripNoMetadata{ L"%s files hold no metadata", L"Arquivos %s n\u00E3o guardam metadados" };
    inline const Pair StripNotAPictureName{ L"The file's name doesn't end like a picture's, so nothing was written", L"O nome do arquivo n\u00E3o termina como o de uma imagem; nada foi gravado" };
    inline const Pair StripUnsupported{ L"KOS Photos can't remove metadata from %s files: nothing is changed", L"O KOS Photos n\u00E3o remove metadados de arquivos %s: nada \u00E9 alterado" };
    inline const Pair StripOddFile{ L"This file has a structure KOS Photos doesn't take apart: nothing is changed", L"Este arquivo tem uma estrutura que o KOS Photos n\u00E3o desmonta: nada \u00E9 alterado" };
    inline const Pair StripDamaged{ L"The file's structure is damaged: nothing is changed", L"A estrutura do arquivo est\u00E1 danificada: nada \u00E9 alterado" };

    // the option (shell\media\Token.h)
    inline const Pair Options{ L"Options", L"Op\u00E7\u00F5es" };
    inline const Pair WithoutAdminOff{ L"Open without administrator rights: off", L"Abrir sem direitos de administrador: desligado" };
    inline const Pair WithoutAdminOn{ L"Open without administrator rights: on", L"Abrir sem direitos de administrador: ligado" };
    inline const Pair WithoutAdminNote{ L"Adds security when opening files from the internet, in exchange for a slower open. It counts from the next time KOS Photos opens.", L"Aumenta a seguran\u00E7a ao abrir arquivos da internet, em troca de uma abertura mais lenta. Vale a partir da pr\u00F3xima vez que o KOS Photos abrir." };

    // notices
    inline const Pair SavedAs{ L"Saved as %s", L"Salvo como %s" };
    inline const Pair Replaced{ L"%s was replaced", L"%s foi substitu\u00EDdo" };
    inline const Pair StrippedClean{ L"%s: read again, no metadata left", L"%s: lido de novo, nenhum metadado restou" };
    inline const Pair StrippedLeft{ L"%s was written, but reading it again still finds: %s", L"%s foi gravado, mas ao ler de novo ainda h\u00E1: %s" };
    inline const Pair StrippedStream{ L"%s was written, but it has an alternate data stream", L"%s foi gravado, mas tem um fluxo de dados alternativo" };
    inline const Pair SaveFailedWrite{ L"Couldn't write the file (error %lu). The original is untouched.", L"N\u00E3o foi poss\u00EDvel gravar o arquivo (erro %lu). O original est\u00E1 intacto." };
    inline const Pair SaveFailedVerify{ L"The file written didn't open again, so it was thrown away. The original is untouched.", L"O arquivo gravado n\u00E3o abriu de novo e foi descartado. O original est\u00E1 intacto." };
    inline const Pair SaveFailedMove{ L"Couldn't put the new file in place (error %lu). The original is untouched.", L"N\u00E3o foi poss\u00EDvel colocar o novo arquivo no lugar (erro %lu). O original est\u00E1 intacto." };
    inline const Pair SaveFailedEncode{ L"Couldn't encode the picture. Nothing was written.", L"N\u00E3o foi poss\u00EDvel codificar a imagem. Nada foi gravado." };
    inline const Pair Discarded{ L"The drawing on %s wasn't saved and was discarded", L"O desenho em %s n\u00E3o foi salvo e foi descartado" };
    inline const Pair Recycled{ L"%s is in the Recycle Bin", L"%s est\u00E1 na Lixeira" };
    inline const Pair RecycleFailed{ L"%s couldn't be moved to the Recycle Bin, so it wasn't deleted", L"%s n\u00E3o p\u00F4de ir para a Lixeira, ent\u00E3o n\u00E3o foi exclu\u00EDdo" };
    inline const Pair Copied{ L"Picture copied", L"Imagem copiada" };
    inline const Pair CopyFailed{ L"Couldn't copy the picture", L"N\u00E3o foi poss\u00EDvel copiar a imagem" };
    inline const Pair DrawTooBig{ L"This picture is too big to draw on (over 100 million pixels)", L"Esta imagem \u00E9 grande demais para desenhar (mais de 100 milh\u00F5es de pixels)" };
    inline const Pair DrawNoMemory{ L"Not enough memory to draw on this picture", L"Mem\u00F3ria insuficiente para desenhar nesta imagem" };
    inline const Pair SavedDrawingAsPng{ L"Saved as %s (PNG: Windows can't write this format with the drawing)", L"Salvo como %s (PNG: o Windows n\u00E3o grava este formato com o desenho)" };

    // a file that doesn't open says why
    inline const Pair ErrNotFound{ L"The file isn't there anymore", L"O arquivo n\u00E3o est\u00E1 mais l\u00E1" };
    inline const Pair ErrDenied{ L"Windows denied access to the file", L"O Windows negou acesso ao arquivo" };
    inline const Pair ErrEmpty{ L"The file is empty", L"O arquivo est\u00E1 vazio" };
    inline const Pair ErrTooBigFile{ L"The file is over 1 GB: KOS Photos doesn't open it", L"O arquivo tem mais de 1 GB: o KOS Photos n\u00E3o o abre" };
    inline const Pair ErrNoCodec{ L"This isn't a picture, or Windows on this PC has no decoder for it", L"Isto n\u00E3o \u00E9 uma imagem, ou o Windows deste PC n\u00E3o tem decodificador para ela" };
    inline const Pair ErrNoCodecFormat{ L"Windows on this PC has no decoder for %s files", L"O Windows deste PC n\u00E3o tem decodificador para arquivos %s" };
    inline const Pair ErrDamaged{ L"The file is damaged or isn't a picture (Windows error 0x%08lX)", L"O arquivo est\u00E1 danificado ou n\u00E3o \u00E9 uma imagem (erro do Windows 0x%08lX)" };
    inline const Pair ErrTooManyPixels{ L"The picture is %d \u00D7 %d: over the limit of 256 million pixels", L"A imagem tem %d \u00D7 %d: acima do limite de 256 milh\u00F5es de pixels" };
    inline const Pair ErrNoMemory{ L"Not enough memory to open this picture", L"Mem\u00F3ria insuficiente para abrir esta imagem" };
    inline const Pair ErrFailed{ L"The file couldn't be read", L"N\u00E3o foi poss\u00EDvel ler o arquivo" };
}
