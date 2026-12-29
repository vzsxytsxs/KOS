#pragma once
// The phone's panel without UI or system access: what KOS Engine's lines say (docs/phone-api.md, "The phone's panel"), what is asked back
// and the placing beside the quick panel. PhoneData.h talks to the engine, PhonePanel.h draws. The parsing is in StartCore.cpp.
#include <string>
#include <vector>

namespace KosStart
{
    struct PhoneNote { std::wstring Id, App, Icon, Title, Text; long long When = 0; bool Clear = false, Reply = false; bool operator==(const PhoneNote&) const = default; };
    struct PhoneView
    {
        bool There = false; // no phone: the quick panel opens by itself
        std::wstring Name; int Battery = 0, FullMin = -1; bool Charging = false;
        int Dnd = -1; bool Ring = false; // -1: the phone doesn't let KOS change it
        bool NotesOn = false; int Held = 0; std::vector<PhoneNote> Notes; // Held: gamemode is on, only how many there are
        bool Media = false, Playing = false, Next = false; std::wstring Title, Artist;
        // What the person turned on in the app: a file to the phone, copied text, the newest pictures (their ids), a call.
        bool Files = false, Clip = false; std::vector<std::wstring> Photos;
        std::wstring CallId, Caller; bool CallDecline = false, CallSilence = false, CallSilenced = false; // CallId empty: nobody is calling
        bool operator==(const PhoneView&) const = default;
    };
    constexpr long long MaxPhoneFile = 2LL << 30, MaxPhonePicture = 100LL << 20;
    constexpr int PhonePart = 48 * 1024, PhoneWindow = 8 * PhonePart;
    constexpr size_t MaxPhoneClip = 20000, MaxPhonePhotos = 4, MaxPhoneThumb = 11 * 1024;
    constexpr size_t MaxPhoneLine = 1 << 20, MaxPhoneNotes = 50, MaxPhoneIcon = 8 * 1024, MaxPhoneReply = 500;
    /// A line of the engine: the phone (view is replaced), no phone (view is emptied), an icon (id, and its PNG in base64 in data) or what
    /// a request came to (id: which one; ok). Bad: anything else, a missing field or a wrong type; view stays as it was.
    enum class PhoneLine { Bad = 0, Phone = 1, None = 2, Icon = 3, Done = 4,
        Photo = 5, FileGo = 6, FileGot = 7, PhotoSend = 8, PhotoData = 9, Text = 10 };
    /// Photo: Id and its small JPEG in Data. FileGot: Size, the bytes the phone has. PhotoSend: Id its name, Size. PhotoData, Text: Data.
    struct PhoneExtra { std::wstring Id, Data; bool Ok = false; long long Size = 0; int Move = 0; };
    PhoneLine ParsePhoneLine(const std::wstring& json, PhoneView& view, PhoneExtra& extra);
    std::wstring PhoneFileLine(const std::wstring& name, long long size, int move = 0);
    /// The name a picture of the phone gets here: only a picture's own endings (nothing Windows would run), no path, no character or name
    /// Windows doesn't take. Empty: not a picture.
    std::wstring PictureName(const std::wstring& name);
    /// A request to the engine, one line: "ring" and "dnd" (on), "dismiss" and "reply" (id, text), "clear", "media" and "call" (key in text),
    /// "photo" (id), "stop", "clip" (text), "open" (on: the panel is on screen), "copied" (on: the
    /// phone's text is on the clipboard). move: the transfer it is about, by the number given here.
    std::wstring PhoneAskLine(const std::wstring& what, bool on, const std::wstring& id, const std::wstring& text, int move = 0);

    /// The phone's panel goes to the quick panel's left (to its right when the taskbar is at the screen's left), gap away from it. False
    /// when the screen has no room for both: x is the quick panel's left, width that of each.
    inline bool PhoneFits(bool toTheLeft, int x, int width, int gap, int left, int right)
    {
        return toTheLeft ? x - gap - width >= left : x + width + gap + width <= right;
    }
    /// The pipe's name as KOS Engine hands it: 32 upper-case hexadecimal digits and nothing else.
    inline bool PhonePipeId(const wchar_t* text, size_t length)
    {
        if (length != 32) return false;
        for (size_t i = 0; i < length; i++) if (!((text[i] >= L'0' && text[i] <= L'9') || (text[i] >= L'A' && text[i] <= L'F'))) return false;
        return true;
    }
    /// The answer's text after a key: a character typed at its end (no control character), or the last one (both halves of a pair) erased.
    inline void ReplyType(std::wstring& text, wchar_t c)
    {
        if (c == 8)
        {
            if (!text.empty()) { const wchar_t last = text.back(); text.pop_back(); if (last >= 0xDC00 && last <= 0xDFFF && !text.empty() && text.back() >= 0xD800 && text.back() <= 0xDBFF) text.pop_back(); }
        }
        else if (c >= 32 && c != 127 && text.size() < MaxPhoneReply) text += c;
    }
}
