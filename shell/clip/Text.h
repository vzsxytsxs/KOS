#pragma once
#include <atomic>
// Every text KOS Clip shows, in English and Portuguese (Brazil), in one place: the app's texts live with the app's code.
// Each one is a Pair { L"English", L"Portuguese" } (non-ASCII as \u escapes: the compiler doesn't read these files as UTF-8) with the
// same printf specifiers in both; KosToolbox.Core.Tests' KosClipTextTests reads this file and holds that.
namespace KosClip::Text
{
    /// HKCU\Software\TheKOS, value Language, is "pt-BR" (KOS's choice, never Windows' language). Read each time the window opens.
    inline std::atomic<bool> Portuguese;

    struct Pair
    {
        const wchar_t* En;
        const wchar_t* Pt;
        constexpr Pair(const wchar_t* en, const wchar_t* pt) : En(en), Pt(pt) {} // both, always: a missing Portuguese doesn't build
        const wchar_t* operator()() const { return Portuguese ? Pt : En; }
    };

    inline const Pair Title{ L"Clipboard history", L"Hist\u00F3rico de copiar" };
    inline const Pair Search{ L"Search what you copied", L"Pesquisar no que voc\u00EA copiou" };
    inline const Pair All{ L"All", L"Tudo" };
    inline const Pair Texts{ L"Text", L"Texto" };
    inline const Pair Images{ L"Images", L"Imagens" };
    inline const Pair Links{ L"Links", L"Endere\u00E7os" };
    inline const Pair Files{ L"Files", L"Arquivos" };
    inline const Pair Empty{ L"Nothing copied yet", L"Nada copiado ainda" };
    inline const Pair NoResults{ L"No results", L"Nenhum resultado" };
    inline const Pair Now{ L"now", L"agora" };
    inline const Pair Minutes{ L"%d min", L"h\u00E1 %d min" };
    inline const Pair Hours{ L"%d h", L"h\u00E1 %d h" };
    inline const Pair Days{ L"%d d", L"h\u00E1 %d d" };
    inline const Pair Image{ L"Image", L"Imagem" };
    inline const Pair MoreFiles{ L"%s and %d more", L"%s e mais %d" };
    inline const Pair Clear{ L"Clear all", L"Limpar tudo" };
    inline const Pair Count{ L"%d items", L"%d itens" };
    inline const Pair One{ L"1 item", L"1 item" };
    inline const Pair Paused{ L"Paused: nothing is kept", L"Pausado: nada \u00E9 guardado" };
    inline const Pair PauseFive{ L"Pause for 5 minutes", L"Pausar por 5 minutos" };
    inline const Pair PauseOpen{ L"Pause until I turn it back on", L"Pausar at\u00E9 eu religar" };
    inline const Pair Resume{ L"Resume", L"Voltar a guardar" };
    inline const Pair Ignored{ L"Programs never kept", L"Programas nunca guardados" };
    inline const Pair IgnoreThis{ L"Never keep what comes from %s", L"Nunca guardar o que vem de %s" };
    inline const Pair AdminTarget{ L"Copied. That program runs as administrator: press Ctrl+V there", L"Copiado. Esse programa roda como administrador: aperte Ctrl+V nele" };
    inline const Pair Busy{ L"Another program is holding the clipboard. Try again", L"Outro programa est\u00E1 segurando a \u00E1rea de transfer\u00EAncia. Tente de novo" };
    inline const Pair PinFull{ L"No room for more pinned items", L"N\u00E3o cabem mais itens fixados" };
    inline const Pair NotSaved{ L"The pinned items couldn't be saved", L"N\u00E3o deu para salvar os itens fixados" };
}
