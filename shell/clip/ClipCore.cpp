// See ClipCore.h.
#include "ClipCore.h"
#include <wincrypt.h>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <cwctype>
#pragma comment(lib, "crypt32.lib")
namespace KosClip
{
    namespace
    {
        template <class T> void Wipe(T& s) { if (!s.empty()) SecureZeroMemory(s.data(), s.size() * sizeof(s[0])); }
        std::wstring Lower(std::wstring s) { if (!s.empty()) CharLowerBuffW(s.data(), static_cast<DWORD>(s.size())); return s; }

        // ---------- the pinned items' file ----------
        const char Magic[8] = { 'K', 'O', 'S', 'C', 'L', 'I', 'P', '1' };
        void Put(Bytes& to, const void* data, size_t size) { const auto p = static_cast<const uint8_t*>(data); to.insert(to.end(), p, p + size); }
        template <class T> void PutValue(Bytes& to, T v) { Put(to, &v, sizeof v); }
        template <class T> void PutBlock(Bytes& to, const T& s) { PutValue(to, static_cast<uint32_t>(s.size())); Put(to, s.data(), s.size() * sizeof(s[0])); }
        struct Reader
        {
            const uint8_t* At; size_t Left; bool Ok = true;
            bool Take(void* to, size_t size) { if (!Ok || size > Left) return Ok = false; if (size) memcpy(to, At, size); At += size; Left -= size; return true; }
            template <class T> T Value() { T v{}; Take(&v, sizeof v); return v; }
            template <class T> void Block(T& s, size_t max)
            {
                const size_t n = Value<uint32_t>(), size = n * sizeof(s[0]);
                if (!Ok || size > max || size > Left) { Ok = false; return; }
                s.resize(n);
                Take(s.data(), size);
            }
        };
        bool Dpapi(bool protect, const Bytes& in, Bytes& out)
        {
            DATA_BLOB from{ static_cast<DWORD>(in.size()), const_cast<BYTE*>(in.data()) }, to{};
            const BOOL ok = protect ? CryptProtectData(&from, nullptr, nullptr, nullptr, nullptr, CRYPTPROTECT_UI_FORBIDDEN, &to)
                : CryptUnprotectData(&from, nullptr, nullptr, nullptr, nullptr, CRYPTPROTECT_UI_FORBIDDEN, &to);
            if (!ok) return false;
            out.assign(to.pbData, to.pbData + to.cbData);
            SecureZeroMemory(to.pbData, to.cbData);
            LocalFree(to.pbData);
            return true;
        }

        // ---------- colors ----------
        double Channel(unsigned c) { const double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : std::pow((v + 0.055) / 1.055, 2.4); }
        double Luminance(unsigned c) { return 0.2126 * Channel(c >> 16 & 255) + 0.7152 * Channel(c >> 8 & 255) + 0.0722 * Channel(c & 255); }
        unsigned Mix(unsigned a, unsigned b, double t)
        {
            unsigned r = 0;
            for (int s = 0; s <= 16; s += 8) r |= static_cast<unsigned>(std::lround((a >> s & 255) * (1 - t) + (b >> s & 255) * t)) << s;
            return r;
        }
        bool Hex(const wchar_t* s, size_t n, unsigned& rgb)
        {
            if (n != 4 && n != 7) return false;
            if (s[0] != L'#') return false;
            unsigned v = 0;
            for (size_t i = 1; i < n; i++)
            {
                const wchar_t c = s[i];
                const int d = c >= L'0' && c <= L'9' ? c - L'0' : c >= L'a' && c <= L'f' ? c - L'a' + 10 : c >= L'A' && c <= L'F' ? c - L'A' + 10 : -1;
                if (d < 0) return false;
                v = v << 4 | static_cast<unsigned>(d);
                if (n == 4) v = v << 4 | static_cast<unsigned>(d);
            }
            rgb = v;
            return true;
        }
        bool ThemeColor(const wchar_t* s, unsigned accent, unsigned& rgb)
        {
            if (!s) return false;
            if (_wcsicmp(s, L"accent") == 0) { rgb = accent & 0xFFFFFF; return true; }
            return wcslen(s) == 7 && Hex(s, 7, rgb);
        }
        /// The color itself when it can be read on back, else the nearest one towards white or black that can.
        unsigned Readable(unsigned color, unsigned back, double least)
        {
            const unsigned end = Contrast(0xFFFFFF, back) >= Contrast(0, back) ? 0xFFFFFF : 0;
            for (double t = 0; t < 1; t += 0.05) if (const auto c = Mix(color, end, t); Contrast(c, back) >= least) return c;
            return end;
        }
    }

    Item::~Item() { Wipe(Text); Wipe(Html); Wipe(Rtf); Wipe(Png); Wipe(Thumb); Wipe(Line); }

    bool Private(bool excluded, bool viewerIgnore, bool hasCanInclude, const DWORD* canInclude)
    {
        return excluded || viewerIgnore || (hasCanInclude && (!canInclude || *canInclude == 0));
    }

    bool FilesOf(const void* block, size_t size, std::wstring& names)
    {
        struct { DWORD Files; POINT At; BOOL NonClient, Wide; } head; // DROPFILES
        names.clear();
        if (size < sizeof head) return false;
        memcpy(&head, block, sizeof head);
        if (head.Files < sizeof head || head.Files >= size) return false;
        const auto from = static_cast<const char*>(block) + head.Files;
        const size_t unit = head.Wide ? sizeof(wchar_t) : 1, count = (size - head.Files) / unit;
        const auto zero = [&](size_t i) { wchar_t c = 0; memcpy(&c, from + i * unit, unit); return c == 0; };
        std::wstring out;
        for (size_t at = 0; at < count;)
        {
            size_t end = at;
            while (end < count && !zero(end)) end++;
            if (end == count) return false; // no end: cut short, or not a list
            if (end == at) { names = std::move(out); return !names.empty(); }
            std::wstring name;
            if (end - at > MaxText / sizeof(wchar_t)) return false;
            if (head.Wide) { name.resize(end - at); memcpy(name.data(), from + at * unit, name.size() * unit); }
            else
            {
                name.resize(static_cast<size_t>(MultiByteToWideChar(CP_ACP, 0, from + at, static_cast<int>(end - at), nullptr, 0)));
                MultiByteToWideChar(CP_ACP, 0, from + at, static_cast<int>(end - at), name.data(), static_cast<int>(name.size()));
            }
            if ((out.size() + name.size() + 1) * sizeof(wchar_t) > MaxText) return false; // never a part of what was copied
            if (!out.empty()) out += L'\n';
            out += name;
            at = end + 1;
        }
        return false;
    }
    Kind KindOf(const std::wstring& text)
    {
        size_t from = 0, to = text.size();
        while (from < to && iswspace(text[from])) from++;
        while (to > from && iswspace(text[to - 1])) to--;
        if (to - from > 4096) return Kind::Text;
        const auto s = Lower(text.substr(from, to - from));
        const size_t scheme = s.rfind(L"https://", 0) == 0 ? 8 : s.rfind(L"http://", 0) == 0 ? 7 : 0;
        return scheme && s.size() > scheme && std::none_of(s.begin(), s.end(), [](wchar_t c) { return iswspace(c) != 0; }) ? Kind::Link : Kind::Text;
    }

    std::wstring LineOf(const std::wstring& text)
    {
        size_t from = 0;
        while (from < text.size() && (iswspace(text[from]) || text[from] < 32)) from++;
        std::wstring line;
        for (size_t i = from; i < text.size() && line.size() < 200 && text[i] != L'\n' && text[i] != L'\r'; i++) line += text[i] < 32 ? L' ' : text[i];
        if (!line.empty() && IS_HIGH_SURROGATE(line.back())) line.pop_back();
        return line;
    }

    bool ColorOf(const std::wstring& text, unsigned& rgb)
    {
        size_t from = 0, to = text.size();
        while (from < to && iswspace(text[from])) from++;
        while (to > from && iswspace(text[to - 1])) to--;
        return Hex(text.data() + from, to - from, rgb);
    }

    uint64_t HashOf(const void* data, size_t size)
    {
        auto p = static_cast<const uint8_t*>(data);
        uint64_t h = 0xCBF29CE484222325ull ^ size, v;
        for (; size >= 8; p += 8, size -= 8) { memcpy(&v, p, 8); h = (h ^ v) * 0x9E3779B97F4A7C15ull; h ^= h >> 32; }
        for (; size; p++, size--) h = (h ^ *p) * 0x100000001B3ull;
        return h;
    }

    std::vector<std::wstring> KnownManagers()
    {
        return { L"1Password.exe", L"Bitwarden.exe", L"KeePass.exe", L"KeePassXC.exe", L"LastPass.exe", L"LastPassApp.exe", L"Dashlane.exe", L"NordPass.exe", L"Proton Pass.exe",
            L"ProtonPass.exe", L"Enpass.exe", L"keeperpasswordmanager.exe", L"robotaskbaricon.exe", L"identities.exe", L"stpass.exe", L"pwsafe.exe", L"Buttercup.exe", L"Padloc.exe" };
    }
    bool Listed(const std::vector<std::wstring>& list, const std::wstring& exe)
    {
        return std::any_of(list.begin(), list.end(), [&](const std::wstring& l) { return _wcsicmp(l.c_str(), exe.c_str()) == 0; });
    }

    // ---------- the history ----------
    static bool Same(const Item& a, const Item& b)
    {
        if ((a.What == Kind::Image) != (b.What == Kind::Image) || (a.What == Kind::Files) != (b.What == Kind::Files)) return false;
        return a.What == Kind::Image ? a.Hash == b.Hash && a.Hash != 0 : a.Text == b.Text;
    }

    ItemPtr History::Add(ItemPtr item)
    {
        // Each form on its own, as Load reads them back: one too large there would lose the whole file.
        if (!item || item->Text.size() * sizeof(wchar_t) > MaxText || item->Html.size() > MaxText || item->Rtf.size() > MaxText || item->ImageBytes() > MaxImages) return nullptr;
        if (item->What != Kind::Image && item->Text.empty()) return nullptr;
        if (const auto at = std::find_if(m_items.begin(), m_items.end(), [&](const ItemPtr& i) { return Same(*i, *item); }); at != m_items.end())
        {
            auto old = *at;
            old->Time = item->Time; old->App = item->App; old->Exe = item->Exe;
            if (old->What != Kind::Image) { std::swap(old->Html, item->Html); std::swap(old->Rtf, item->Rtf); } // the newest formatting
            std::rotate(m_items.begin(), at, at + 1);
            Trim(old.get());
            return old;
        }
        item->Id = m_next++;
        if (item->Line.empty()) item->Line = LineOf(item->Text);
        m_items.insert(m_items.begin(), item);
        Trim(item.get());
        return item;
    }

    /// The oldest leave until every limit holds; a pinned one and the newest never do.
    void History::Trim(const Item* newest)
    {
        size_t texts = 0, images = 0, raw = 0;
        for (const auto& i : m_items) { texts += i->TextBytes(); images += i->ImageBytes(); raw += i->RawBytes(); }
        for (size_t k = m_items.size(); k-- > 0;)
        {
            const auto& i = m_items[k];
            const bool over = m_items.size() > MaxItems || (texts > MaxTexts && i->TextBytes()) || (images > MaxImages && i->ImageBytes()) || (raw > MaxRaw && i->RawBytes());
            if (!over || i->Pinned || i.get() == newest) continue;
            texts -= i->TextBytes(); images -= i->ImageBytes(); raw -= i->RawBytes();
            m_items.erase(m_items.begin() + static_cast<ptrdiff_t>(k));
        }
    }

    bool History::SetImage(uint64_t id, Bytes png, Bytes thumb, int width, int height, int thumbW, int thumbH)
    {
        const auto item = Find(id);
        if (!item || item->What != Kind::Image) return false;
        const size_t own = png.size() + thumb.size();
        size_t others = 0; // what can't leave for it
        for (const auto& i : m_items) if (i->Pinned && i != item) others += i->ImageBytes();
        if (own > MaxImages || (others + own > MaxImages && !item->Pinned)) { Remove(id); return false; } // pinned while it was being made: it stays, over the limit
        item->Png = std::move(png); item->Thumb = std::move(thumb);
        item->Width = width; item->Height = height; item->ThumbW = thumbW; item->ThumbH = thumbH;
        item->Raw = nullptr;
        Trim(item.get());
        return true;
    }

    bool History::Remove(uint64_t id) { return std::erase_if(m_items, [&](const ItemPtr& i) { return i->Id == id; }) > 0; }
    bool History::Pin(uint64_t id, bool pinned)
    {
        const auto item = Find(id);
        if (!item || (pinned && !item->Pinned && std::count_if(m_items.begin(), m_items.end(), [](const ItemPtr& i) { return i->Pinned; }) >= static_cast<ptrdiff_t>(MaxPinned))) return false;
        item->Pinned = pinned;
        return true;
    }
    void History::Clear() { std::erase_if(m_items, [](const ItemPtr& i) { return !i->Pinned; }); }
    ItemPtr History::Find(uint64_t id) const
    {
        const auto at = std::find_if(m_items.begin(), m_items.end(), [&](const ItemPtr& i) { return i->Id == id; });
        return at == m_items.end() ? nullptr : *at;
    }

    static bool Contains(const std::wstring& text, const std::wstring& word)
    {
        return FindStringOrdinal(FIND_FROMSTART, text.c_str(), static_cast<int>(text.size()), word.c_str(), static_cast<int>(word.size()), TRUE) >= 0;
    }

    std::vector<ItemPtr> History::View(const std::wstring& query, Filter filter) const
    {
        std::vector<std::wstring> words;
        for (size_t at = 0; at < query.size();)
        {
            const size_t end = std::min(query.find(L' ', at), query.size());
            if (end > at) words.push_back(query.substr(at, end - at));
            at = end + 1;
        }
        std::vector<ItemPtr> list;
        for (const bool pinned : { true, false })
            for (const auto& i : m_items)
            {
                if (i->Pinned != pinned) continue;
                if ((filter == Filter::Text && i->What != Kind::Text) || (filter == Filter::Images && i->What != Kind::Image)
                    || (filter == Filter::Links && i->What != Kind::Link) || (filter == Filter::Files && i->What != Kind::Files)) continue;
                if (std::all_of(words.begin(), words.end(), [&](const std::wstring& w) { return Contains(i->Text, w) || Contains(i->App, w); })) list.push_back(i);
            }
        return list;
    }

    Bytes History::Save() const
    {
        Bytes plain, file;
        size_t size = 64;
        for (const auto& i : m_items) if (i->Pinned) size += 128 + i->TextBytes() + i->ImageBytes() + (i->App.size() + i->Exe.size()) * sizeof(wchar_t);
        plain.reserve(size); // never moved while it grows: no copy of it is left behind
        Put(plain, Magic, sizeof Magic);
        for (const auto& i : m_items)
        {
            if (!i->Pinned || (i->What == Kind::Image && i->Png.empty())) continue; // a picture still being made is saved once it is ready
            PutValue(plain, static_cast<uint8_t>(i->What));
            PutValue(plain, i->Time);
            PutValue(plain, i->Hash);
            for (const int v : { i->Width, i->Height, i->ThumbW, i->ThumbH }) PutValue(plain, static_cast<int32_t>(v));
            PutBlock(plain, i->App); PutBlock(plain, i->Exe); PutBlock(plain, i->Text);
            PutBlock(plain, i->Html); PutBlock(plain, i->Rtf); PutBlock(plain, i->Png); PutBlock(plain, i->Thumb);
        }
        if (!Dpapi(true, plain, file)) file.clear();
        Wipe(plain);
        return file;
    }

    bool History::Load(const Bytes& file)
    {
        Bytes plain;
        if (!Dpapi(false, file, plain)) return false;
        Reader r{ plain.data(), plain.size() };
        char magic[sizeof Magic]{};
        r.Take(magic, sizeof magic);
        std::vector<ItemPtr> list;
        bool ok = r.Ok && memcmp(magic, Magic, sizeof Magic) == 0;
        while (ok && r.Left)
        {
            auto i = std::make_shared<Item>();
            const auto what = r.Value<uint8_t>();
            i->What = static_cast<Kind>(what);
            i->Time = r.Value<uint64_t>();
            i->Hash = r.Value<uint64_t>();
            for (int* v : { &i->Width, &i->Height, &i->ThumbW, &i->ThumbH }) *v = r.Value<int32_t>();
            r.Block(i->App, 4096); r.Block(i->Exe, 4096); r.Block(i->Text, MaxText);
            r.Block(i->Html, MaxText); r.Block(i->Rtf, MaxText); r.Block(i->Png, MaxImages); r.Block(i->Thumb, MaxImages);
            ok = r.Ok && what <= static_cast<uint8_t>(Kind::Files) && list.size() < MaxPinned && i->ThumbW >= 0 && i->ThumbH >= 0 && i->ThumbW <= 1024 && i->ThumbH <= 1024
                && i->Thumb.size() == static_cast<size_t>(i->ThumbW) * i->ThumbH * 4 && (i->What == Kind::Image ? !i->Png.empty() : !i->Text.empty());
            if (!ok) break;
            i->Pinned = true;
            i->Line = LineOf(i->Text);
            i->Id = m_next++;
            list.push_back(i);
        }
        Wipe(plain);
        if (ok) m_items.insert(m_items.end(), list.begin(), list.end());
        return ok;
    }

    const Hotkey& HotkeyOf(DWORD choice)
    {
        static const Hotkey keys[] = { { MOD_WIN, 'V', L"Win+V" }, { MOD_WIN | MOD_ALT, 'V', L"Win+Alt+V" }, { MOD_CONTROL | MOD_ALT, 'V', L"Ctrl+Alt+V" }, { MOD_WIN, 'Y', L"Win+Y" } };
        return keys[choice < std::size(keys) ? choice : 0];
    }

    POINT Place(const RECT& anchor, SIZE size, const RECT& work, int gap)
    {
        LONG y = anchor.bottom + gap;
        if (y + size.cy > work.bottom && anchor.top - gap - size.cy >= work.top) y = anchor.top - gap - size.cy;
        return { std::max(work.left, std::min(anchor.left, work.right - size.cx)), std::max(work.top, std::min(y, work.bottom - size.cy)) };
    }

    double Contrast(unsigned a, unsigned b)
    {
        const double x = Luminance(a), y = Luminance(b);
        return (std::max(x, y) + 0.05) / (std::min(x, y) + 0.05);
    }

    Colors ColorsOf(const wchar_t* background, const wchar_t* selection, unsigned accent)
    {
        Colors c{ 0x0A0A0B, 0x151517, 0x222226, 0xF2F2F2, 0x8C8C93, 0xF2F2F2, 0x8C8C93, 0x222226 }; // KOS's own (media\Theme.h)
        unsigned back, chosen;
        if (ThemeColor(background, accent, back))
        {
            const unsigned text = Readable(Contrast(0xF2F2F2, back) >= Contrast(0x0A0A0B, back) ? 0xF2F2F2 : 0x0A0A0B, back, 4.5);
            c = { back, Mix(back, text, 0.05), Mix(back, text, 0.11), text, 0, 0, 0, Mix(back, text, 0.11) };
            c.Faint = Readable(Mix(back, text, 0.55), c.Raised, 3.2);
            c.SelectedText = Readable(text, c.Selected, 4.5);
            c.SelectedFaint = Readable(c.Faint, c.Selected, 3);
        }
        if (ThemeColor(selection, accent, chosen))
        {
            c.Selected = chosen;
            c.SelectedText = Readable(Contrast(0xF2F2F2, chosen) >= Contrast(0x0A0A0B, chosen) ? 0xF2F2F2 : 0x0A0A0B, chosen, 4.5);
            c.SelectedFaint = Readable(Mix(chosen, c.SelectedText, 0.65), chosen, 3);
        }
        return c;
    }
}

#ifdef KOS_CLIP_EXPORTS // KosClipCore.dll, for the xUnit tests (governor's ClipTests)
#include "../start/RowMotion.h"
using namespace KosClip;
#define EXPORT extern "C" __declspec(dllexport)
EXPORT int KosClipPrivate(int excluded, int ignore, int has, int readable, DWORD value) { return Private(excluded != 0, ignore != 0, has != 0, readable ? &value : nullptr); }
EXPORT int KosClipFiles(const uint8_t* block, int size, wchar_t* out, int max) { std::wstring s; if (!FilesOf(block, static_cast<size_t>(size), s)) return -1; wcsncpy_s(out, static_cast<size_t>(max), s.c_str(), _TRUNCATE); return static_cast<int>(s.size()); }
EXPORT int KosClipKind(const wchar_t* text) { return static_cast<int>(KindOf(text)); }
EXPORT int KosClipColor(const wchar_t* text) { unsigned c; return ColorOf(text, c) ? static_cast<int>(c) : -1; }
EXPORT int KosClipManager(const wchar_t* exe) { return Listed(KnownManagers(), exe); }
EXPORT void KosClipPlace(const RECT* anchor, int w, int h, const RECT* work, int gap, POINT* at) { *at = Place(*anchor, { w, h }, *work, gap); }
EXPORT void KosClipColors(const wchar_t* back, const wchar_t* selection, unsigned accent, Colors* out) { *out = ColorsOf(back, selection, accent); }
EXPORT double KosClipContrast(unsigned a, unsigned b) { return Contrast(a, b); }
EXPORT int KosClipHotkey(DWORD choice, UINT* modifiers) { const auto& k = HotkeyOf(choice); *modifiers = k.Modifiers; return static_cast<int>(k.Key); }
EXPORT History* KosClipNew() { return new History; }
EXPORT void KosClipFree(History* h) { delete h; }
EXPORT long long KosClipAdd(History* h, int kind, const wchar_t* text, const wchar_t* app, int htmlBytes)
{
    auto i = std::make_shared<Item>();
    i->What = static_cast<Kind>(kind); i->Text = text; i->App = app; i->Html.assign(static_cast<size_t>(htmlBytes), 'h');
    if (i->What == Kind::Image) i->Hash = HashOf(text, wcslen(text) * 2);
    const auto kept = h->Add(i);
    return kept ? static_cast<long long>(kept->Id) : 0;
}
/// A picture still as it was copied.
EXPORT long long KosClipAddRaw(History* h, const wchar_t* name, int rawBytes)
{
    auto i = std::make_shared<Item>();
    i->What = Kind::Image; i->Hash = HashOf(name, wcslen(name) * 2); i->Raw = std::make_shared<Bytes>(static_cast<size_t>(rawBytes));
    const auto kept = h->Add(i);
    return kept ? static_cast<long long>(kept->Id) : 0;
}
EXPORT int KosClipImage(History* h, long long id, int pngBytes) { return h->SetImage(static_cast<uint64_t>(id), Bytes(static_cast<size_t>(pngBytes), 7), Bytes(16, 1), 2, 2, 2, 2); }
EXPORT int KosClipPin(History* h, long long id, int pinned) { return h->Pin(static_cast<uint64_t>(id), pinned != 0); }
EXPORT int KosClipRemove(History* h, long long id) { return h->Remove(static_cast<uint64_t>(id)); }
EXPORT void KosClipClear(History* h) { h->Clear(); }
EXPORT int KosClipView(History* h, const wchar_t* query, int filter, long long* ids, int max)
{
    const auto list = h->View(query, static_cast<Filter>(filter));
    for (size_t i = 0; i < list.size() && i < static_cast<size_t>(max); i++) ids[i] = static_cast<long long>(list[i]->Id);
    return static_cast<int>(list.size());
}
EXPORT int KosClipText(History* h, long long id, wchar_t* out, int max) { const auto i = h->Find(static_cast<uint64_t>(id)); return i && wcsncpy_s(out, static_cast<size_t>(max), i->Text.c_str(), _TRUNCATE) == 0 ? static_cast<int>(i->Png.size() + i->Html.size()) : -1; }
EXPORT int KosClipSave(History* h, uint8_t* out, int max) { const auto b = h->Save(); if (b.size() <= static_cast<size_t>(max) && !b.empty()) memcpy(out, b.data(), b.size()); return static_cast<int>(b.size()); }
EXPORT int KosClipLoad(History* h, const uint8_t* data, int size) { return h->Load(Bytes(data, data + size)); }
/// Two lists one after the other: the rows on screen `at` ms after the second, as "id:y:alpha%" joined by spaces.
EXPORT void KosClipRows(const long long* first, int n1, const long long* second, int n2, float between, float at, float ms, wchar_t* out, int max)
{
    KosStart::RowMotion m;
    const auto list = [](const long long* ids, int n) { std::vector<std::pair<uint64_t, float>> l; for (int i = 0; i < n; i++) l.push_back({ static_cast<uint64_t>(ids[i]), i * 100.0f }); return l; };
    m.Set(list(first, n1), 0, ms);
    m.Set(list(second, n2), between, ms);
    m.Settle(between + at);
    std::wstring s = m.Busy(between + at) ? L"busy" : L"still";
    for (const auto& r : m.Rows) s += L" " + std::to_wstring(r.Id) + L":" + std::to_wstring(std::lround(KosStart::GlideAt(r.Y, between + at))) + L":" + std::to_wstring(std::lround(100 * KosStart::GlideAt(r.Alpha, between + at)));
    wcscpy_s(out, static_cast<size_t>(max), s.c_str());
}
#endif
