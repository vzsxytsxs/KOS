#pragma once
// KOS Clip's logic without a window: what is kept and for how long, the search, the pinned items' file, the colors and the place of the
// window. KosClip.exe and KosClipCore.dll (the xUnit tests, its exports at the end of ClipCore.cpp) share it.
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
namespace KosClip
{
    enum class Kind : uint8_t { Text, Image, Link, Files };
    using Bytes = std::vector<uint8_t>;

    constexpr size_t MaxItems = 200, MaxPinned = 150;      // at least 50 places are always the newest copies'
    constexpr size_t MaxText = 1024 * 1024;                // bytes of one text (and of each of its formatted forms)
    constexpr size_t MaxImages = 64 * 1024 * 1024;         // all the pictures kept, as PNG with their thumbnails
    constexpr size_t MaxTexts = 32 * 1024 * 1024;          // all the texts with their formatted forms: 200 of the largest would be 600 MB
    constexpr size_t MaxRaw = 128 * 1024 * 1024;           // pictures as they were copied, until their PNG is made
    constexpr size_t MaxPending = 64 * 1024 * 1024;        // of them, what waits for a game to end

    struct Item
    {
        uint64_t Id = 0, Time = 0;    // Time: UTC, FILETIME units
        Kind What = Kind::Text;
        bool Pinned = false;
        std::wstring Text;            // the text or link; the files' paths, one per line
        std::string Html, Rtf;        // the formatted forms, as they were on the clipboard
        Bytes Png, Thumb;             // Thumb: premultiplied BGRA
        int Width = 0, Height = 0, ThumbW = 0, ThumbH = 0;
        std::shared_ptr<const Bytes> Raw; // the picture as it was copied (a .bmp or .png file), until its PNG is made
        uint64_t Hash = 0;            // of a picture's bytes as copied
        std::wstring App, Exe;        // the program it came from: its name and its file name
        std::wstring Line;            // Text's first line that says something, for the list
        Item() = default;
        Item(const Item&) = delete;
        Item& operator=(const Item&) = delete;
        ~Item();                      // wipes what it held
        size_t TextBytes() const { return Text.size() * sizeof(wchar_t) + Html.size() + Rtf.size(); }
        size_t ImageBytes() const { return Png.size() + Thumb.size(); }
        size_t RawBytes() const { return Raw ? Raw->size() : 0; }
    };
    using ItemPtr = std::shared_ptr<Item>;

    /// A clipboard whose owner asks that it isn't kept. canInclude: CanIncludeInClipboardHistory's DWORD when there is one; null with
    /// hasCanInclude when it couldn't be read, which counts as "don't".
    bool Private(bool excluded, bool viewerIgnore, bool hasCanInclude, const DWORD* canInclude);
    /// The paths of a CF_HDROP block, one per line. False: not one that is whole (any program can write it, and DragQueryFileW trusts it),
    /// or over MaxText. Read once from start to end: it is done with the clipboard open.
    bool FilesOf(const void* block, size_t size, std::wstring& names);
    /// Text or a link (one http(s) address and nothing else).
    Kind KindOf(const std::wstring& text);
    std::wstring LineOf(const std::wstring& text);
    /// A text that is only #RGB or #RRGGBB.
    bool ColorOf(const std::wstring& text, unsigned& rgb);
    uint64_t HashOf(const void* data, size_t size);
    /// The programs never kept from: the password managers KOS knows. The user's own list (HKCU, "Ignored") replaces it whole.
    std::vector<std::wstring> KnownManagers();
    bool Listed(const std::vector<std::wstring>& list, const std::wstring& exe);

    enum class Filter { All, Text, Images, Links, Files };
    class History
    {
    public:
        /// Newest first. The same content again only moves the item up (it stays pinned). Returns the item; null when it can't be kept.
        ItemPtr Add(ItemPtr item);
        /// A picture's PNG is ready; false when the item is gone or the PNG doesn't fit beside the pinned ones (then it leaves).
        bool SetImage(uint64_t id, Bytes png, Bytes thumb, int width, int height, int thumbW, int thumbH);
        bool Remove(uint64_t id);
        bool Pin(uint64_t id, bool pinned);
        void Clear(); // all but the pinned ones
        ItemPtr Find(uint64_t id) const;
        /// What the list shows: the pinned ones first, each part newest first; every word of the query is in the text or the program's name.
        std::vector<ItemPtr> View(const std::wstring& query, Filter filter) const;
        const std::vector<ItemPtr>& Items() const { return m_items; }
        /// The pinned items as the file holds them, encrypted for this Windows user. Empty when Windows refused.
        Bytes Save() const;
        /// Reads them back; false: not such a file, or another user's. Nothing is kept then.
        bool Load(const Bytes& file);
    private:
        void Trim(const Item* newest);
        std::vector<ItemPtr> m_items;
        uint64_t m_next = 1;
    };

    /// "HotkeyChoice" (0 to 3; anything else is 0, Win+V).
    struct Hotkey { UINT Modifiers, Key; const wchar_t* Name; };
    const Hotkey& HotkeyOf(DWORD choice);

    /// The window's top left corner: under the anchor (the caret, or the mouse), above it when it doesn't fit, always whole in the work area.
    POINT Place(const RECT& anchor, SIZE size, const RECT& work, int gap);

    struct Colors { unsigned Back, Raised, Selected, Text, Faint, SelectedText, SelectedFaint, Border; };
    /// HKCU\Software\TheKOS\Theme: "#RRGGBB" or "accent"; null or broken: KOS's own.
    Colors ColorsOf(const wchar_t* background, const wchar_t* selection, unsigned accent);
    double Contrast(unsigned a, unsigned b);
}
