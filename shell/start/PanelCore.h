#pragma once
// The quick panel's logic without UI or system access (Panel.h draws it and reads the system). Header only, so shell\build.cmd stays as
// it is: KosStart.exe uses it, and StartCore.cpp exports it from KosStartCore.dll for the xUnit tests (KosStartPanelTests).
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cwctype>
#include <map>
#include <string>
#include <vector>
#include "StartCore.h"

namespace KosStart
{
    // ---------- the wide bars ----------
    /// The value under the pointer: 0 at the bar's left edge, 100 at its right one.
    inline int BarValue(float x, float left, float width)
    {
        return width <= 0 ? 0 : static_cast<int>(std::lround(std::clamp((x - left) / width, 0.0f, 1.0f) * 100));
    }
    /// The wheel moves a bar 2 for each notch (120); what a fine wheel or a touchpad sends in smaller pieces is kept in rest.
    inline int WheelValue(int value, int delta, int& rest)
    {
        rest += delta;
        const int step = rest / 60;
        rest -= step * 60;
        return std::clamp(value + step, 0, 100);
    }
    /// The handle near the fill's edge shows only where it covers neither the icon nor the number.
    inline bool BarHandle(int value) { return value >= 16 && value <= 86; }
    /// The speaker's glyph (Segoe Fluent Icons) for a volume.
    inline wchar_t VolumeGlyph(int value, bool mute) { return mute ? 0xE74F : value <= 0 ? 0xE992 : value < 34 ? 0xE993 : value < 67 ? 0xE994 : 0xE995; }
    /// The battery's glyph: ten steps.
    inline wchar_t BatteryGlyph(int percent) { return static_cast<wchar_t>(0xE850 + std::clamp(percent / 10, 0, 9)); }

    // ---------- open and close ----------
    /// What a press on the taskbar (key: a shortcut instead) does to the panel's window, which shows one view at a time. shown: the view on
    /// screen (-1: none); hidden: the one shown last, and since: how long ago it closed (ms); want: the press's own. The same view closes;
    /// another one takes its place; and the click whose focus change just closed that same view isn't a reopen.
    enum class PanelStep { Open = 0, Close = 1, Switch = 2, Nothing = 3 };
    inline PanelStep PanelPress(int shown, int hidden, unsigned long long since, int want, bool key)
    {
        if (shown >= 0) return shown == want ? PanelStep::Close : PanelStep::Switch;
        return !key && hidden == want && since <= 300 ? PanelStep::Nothing : PanelStep::Open;
    }

    // ---------- motion ----------
    /// A value on its way to another in Ms milliseconds. Asked for another one midway (GlideTo), it leaves from what is on screen.
    struct Glide { float From = 0, To = 0; double Start = 0; float Ms = 0; };
    inline float GlideAt(const Glide& g, double now)
    {
        if (g.Ms <= 0) return g.To;
        const float t = static_cast<float>(std::clamp((now - g.Start) / g.Ms, 0.0, 1.0));
        if (t >= 1) return g.To;
        return g.From + (g.To - g.From) * (1 - (1 - t) * (1 - t) * (1 - t)); // the menu's EaseOut
    }
    inline bool GlideBusy(const Glide& g, double now) { return g.Ms > 0 && now < g.Start + g.Ms; }
    /// What one drawing shows of the glides: Any is true when a value it took was still on its way, so another drawing must follow.
    struct Midway { bool Any = false; float At(const Glide& g, double now) { Any |= GlideBusy(g, now); return GlideAt(g, now); } };
    /// What a frame message does. By what the last picture showed (midway), not by the clock: a drawing may outlast the movement, and its
    /// end would never be drawn. A held, still bar asks for nothing: drawn at every frame, on a 240 Hz screen by the processor, its frame
    /// messages kept the mouse's (the button going up) waiting for ever.
    enum class Frame { Nothing, Move, Draw };
    inline Frame FrameNow(bool changed, bool midway, bool opening, bool held) { return changed || midway ? Frame::Draw : opening || !held ? Frame::Move : Frame::Nothing; }
    /// ms 0 (animations off, a dragged bar): there at once.
    inline void GlideTo(Glide& g, float to, double now, float ms)
    {
        if (ms <= 0) { g = { to, to, now, 0 }; return; }
        if (to == g.To) return; // already on its way, or there
        g = { GlideAt(g, now), to, now, ms };
    }

    // ---------- brightness ----------
    /// The monitor's DDC/CI capability string lists this VCP code: its vcp(...) part, not the values in a code's own brackets
    /// (as the toolbox's Ddc.ParseVcp reads it).
    inline bool ListsVcp(const std::string& caps, unsigned code)
    {
        std::string low = caps;
        for (auto& c : low) if (c >= 'A' && c <= 'Z') c += 32;
        const auto at = low.find("vcp(");
        if (at == std::string::npos) return false;
        const auto hex = [](char c) { return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'); };
        int depth = 1;
        for (size_t i = at + 4; i < low.size() && depth > 0;)
        {
            if (low[i] == '(') { depth++; i++; continue; }
            if (low[i] == ')') { depth--; i++; continue; }
            if (!hex(low[i])) { i++; continue; }
            size_t end = i;
            while (end < low.size() && hex(low[end])) end++;
            if (depth == 1 && end - i == 2 && std::stoul(low.substr(i, 2), nullptr, 16) == code) return true;
            i = end;
        }
        return false;
    }
    /// The brightness bar shows for a screen: a laptop's own panel that said its brightness, or a monitor that lists code 10h and
    /// answered with a range.
    inline bool BrightnessShown(bool internal, bool listed, bool answered, unsigned max) { return answered && max > 0 && (internal || listed); }
    /// What the brightness bars are called: nothing with one screen; with more, each one's name, numbered when two are the same.
    inline std::vector<std::wstring> ScreenTitles(const std::vector<std::wstring>& names)
    {
        std::vector<std::wstring> r(names.size());
        if (names.size() < 2) return r;
        for (size_t i = 0; i < names.size(); i++)
        {
            const auto same = std::count(names.begin(), names.end(), names[i]);
            r[i] = same < 2 ? names[i] : names[i] + L" " + std::to_wstring(std::count(names.begin(), names.begin() + i, names[i]) + 1);
        }
        return r;
    }
    /// A percentage in the monitor's own range (its maximum isn't always 100), and back.
    inline unsigned ToMonitor(int percent, unsigned max) { return static_cast<unsigned>((static_cast<unsigned long long>(std::clamp(percent, 0, 100)) * max + 50) / 100); }
    inline int FromMonitor(unsigned value, unsigned max) { return max == 0 ? 0 : static_cast<int>((static_cast<unsigned long long>((std::min)(value, max)) * 100 + max / 2) / max); }
    /// Some monitors take a brightness but always answer the same number. asked: the last one written (-1: none yet); read: what it says
    /// now; before: what it said before that write. True when its answer means nothing: the value asked for is the one to show.
    inline bool SilentMonitor(int asked, int read, int before) { return asked >= 0 && read == before && std::abs(asked - read) > 2; }
    /// Writes to something slow, one at a time: a value asked for while one is being written replaces the one that waits, so the ones
    /// in between are skipped and the last one never is.
    struct LatestWrite
    {
        bool Waiting = false, Writing = false; int Value = 0;
        void Want(int value) { Value = value; Waiting = true; }
        /// The next value to write; false when there is none, or one is still being written.
        bool Next(int& value) { if (!Waiting || Writing) return false; value = Value; Waiting = false; Writing = true; return true; }
        /// That write ended; true when nothing waits: it was the last one (it is read back now).
        bool Done() { Writing = false; return !Waiting; }
    };

    // ---------- what the panel shows ----------
    enum class Tile { Wifi = 0, Bluetooth = 1, Game = 2, Mic = 3, Hdr = 4, Vpn = 5, Night = 6, Count = 7 };
    struct PanelHas { bool Mic = false, Hdr = false, Vpn = false, Night = false, Battery = false, Brightness = false; };
    /// The blocks, in order: Wi-Fi, Bluetooth and gamemode always (grey, or locked, when the PC hasn't them), the rest only when there.
    inline std::vector<Tile> PanelTiles(const PanelHas& has)
    {
        std::vector<Tile> r{ Tile::Wifi, Tile::Bluetooth, Tile::Game };
        if (has.Mic) r.push_back(Tile::Mic);
        if (has.Hdr) r.push_back(Tile::Hdr);
        if (has.Vpn) r.push_back(Tile::Vpn);
        if (has.Night) r.push_back(Tile::Night);
        return r;
    }
    /// A block's look and what a click on it does. Locked: a thin outline and a padlock (Bluetooth turned off by KOS: the click opens its
    /// page; gamemode without KOS Governor: nothing). Missing: grey, no click.
    enum class TileLook { Off = 0, On = 1, Locked = 2, Missing = 3 };
    inline TileLook LookOf(bool available, bool locked, bool on) { return locked ? TileLook::Locked : !available ? TileLook::Missing : on ? TileLook::On : TileLook::Off; }

    /// Where the panel goes (its top-left, pixels): at the tray's end of the taskbar (the right; the bottom of a taskbar at the side),
    /// gap away from it and from the screen's edge, inside the work area.
    inline Spot PanelSpot(unsigned edge, int left, int top, int right, int bottom, int width, int height, int gap)
    {
        const int x = edge == 0 ? left + gap : right - gap - width, y = edge == 1 ? top + gap : bottom - gap - height;
        return { (std::max)(left, (std::min)(x, right - width)), (std::max)(top, (std::min)(y, bottom - height)) };
    }

    // ---------- sound ----------
    struct SoundOut { std::wstring Id, Name, Detail; int Form = 0; bool operator==(const SoundOut&) const = default; };
    /// The name that tells an output apart, for the volume bar: the device's ("Pantera Pro V2", without the number Windows puts before a
    /// second one: "2- "), since Windows calls most outputs just "Speakers" or "Headphones". A screen's own is its first name.
    inline std::wstring OutTitle(const SoundOut& o)
    {
        if (o.Form == 9 || o.Detail.empty()) return o.Name; // 9: DigitalAudioDisplayDevice
        size_t i = 0;
        while (i < o.Detail.size() && o.Detail[i] >= L'0' && o.Detail[i] <= L'9') i++;
        return i > 0 && o.Detail.compare(i, 2, L"- ") == 0 && o.Detail.size() > i + 2 ? o.Detail.substr(i + 2) : o.Detail;
    }
    /// The output in use: the one with Windows' default id, -1 when there is none (or it isn't among the active ones).
    inline int DefaultOut(const std::vector<SoundOut>& outs, const std::wstring& id)
    {
        for (size_t i = 0; i < outs.size(); i++) if (!id.empty() && outs[i].Id == id) return static_cast<int>(i);
        return -1;
    }
    /// A sound session as Windows lists it, and an app's bar: one per program playing now, however many sessions it has.
    struct SoundSession { std::wstring Path; bool Active = false, System = false; int Volume = 0; bool Mute = false; unsigned Pid = 0; };
    struct SoundApp { std::wstring Path; int Volume = 0; bool Mute = false; unsigned Pid = 0; bool operator==(const SoundApp&) const = default; };
    constexpr size_t MaxSoundApps = 24;
    inline bool SameText(const std::wstring& a, const std::wstring& b)
    {
        return a.size() == b.size() && std::equal(a.begin(), a.end(), b.begin(), [](wchar_t x, wchar_t y) { return std::towlower(x) == std::towlower(y); });
    }
    inline std::wstring FileName(const std::wstring& path) { return path.substr(path.find_last_of(L'\\') + 1); } // npos + 1 is 0
    /// Not shown: a session that isn't playing, Windows' own sounds, one whose program can't be read, and KOS Replay (its capture of the
    /// sound is a session too, but it plays nothing). An app's volume is its loudest session's; it is mute when all of them are.
    /// By program name, so the bars don't trade places while they are used.
    inline std::vector<SoundApp> SoundApps(const std::vector<SoundSession>& sessions)
    {
        std::vector<SoundApp> r;
        for (const auto& s : sessions)
        {
            if (!s.Active || s.System || s.Path.empty() || SameText(FileName(s.Path), L"KosReplay.exe")) continue;
            const auto same = std::find_if(r.begin(), r.end(), [&](const SoundApp& a) { return SameText(a.Path, s.Path); });
            if (same == r.end()) r.push_back({ s.Path, s.Volume, s.Mute, s.Pid });
            else { same->Volume = (std::max)(same->Volume, s.Volume); same->Mute = same->Mute && s.Mute; }
        }
        std::stable_sort(r.begin(), r.end(), [](const SoundApp& a, const SoundApp& b) { return _wcsicmp(FileName(a.Path).c_str(), FileName(b.Path).c_str()) < 0; });
        if (r.size() > MaxSoundApps) r.resize(MaxSoundApps);
        return r;
    }

    /// An app's own output, as Windows' per-app setting names it: the endpoint's device interface path. Empty: Windows' default.
    constexpr const wchar_t* AppOutHead = L"\\\\?\\SWD#MMDEVAPI#", * AppOutTail = L"#{e6327cad-dcec-4949-ae8a-991e976a79d2}"; // DEVINTERFACE_AUDIO_RENDER
    inline std::wstring AppOutName(const std::wstring& id) { return id.empty() ? id : AppOutHead + id + AppOutTail; }
    /// The endpoint's id out of it; empty for the default, and for anything else.
    inline std::wstring AppOutId(const std::wstring& name)
    {
        const std::wstring head = AppOutHead, tail = AppOutTail;
        if (name.size() <= head.size() + tail.size() || !SameText(name.substr(0, head.size()), head) || !SameText(name.substr(name.size() - tail.size()), tail)) return {};
        return name.substr(head.size(), name.size() - head.size() - tail.size());
    }

    /// A picture's kind by its first 8 bytes.
    enum class Picture { Other = 0, Jpeg = 1, Png = 2, Bmp = 3 };
    inline Picture PictureKind(const uint8_t (&head)[8])
    {
        static const uint8_t png[] = { 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A };
        if (std::equal(png, png + 8, head)) return Picture::Png;
        if (head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return Picture::Jpeg;
        return head[0] == 'B' && head[1] == 'M' ? Picture::Bmp : Picture::Other;
    }

    // ---------- Bluetooth ----------
    /// A paired device. Key: its container (the same for a device paired both ways). Major, Minor: its Bluetooth class. Battery -1: it
    /// doesn't say. Audio: Windows has a sound endpoint of it, which is what connecting it from here needs.
    struct BtDevice { std::wstring Key, Name; bool On = false, Busy = false, Audio = false; int Battery = -1, Major = 0, Minor = 0; bool operator==(const BtDevice&) const = default; };
    /// Once per device (connected when either way is; what one way doesn't know comes from the other), without the nameless ones; the
    /// connected ones first, then by name.
    inline std::vector<BtDevice> BtList(const std::vector<BtDevice>& found)
    {
        std::vector<BtDevice> r;
        for (const auto& d : found)
        {
            if (d.Name.empty()) continue;
            const auto same = std::find_if(r.begin(), r.end(), [&](const BtDevice& o) { return !d.Key.empty() && o.Key == d.Key; });
            if (same == r.end()) { r.push_back(d); continue; }
            same->On |= d.On; same->Audio |= d.Audio; same->Busy |= d.Busy;
            if (same->Battery < 0) same->Battery = d.Battery;
            if (!same->Major) { same->Major = d.Major; same->Minor = d.Minor; }
        }
        std::stable_sort(r.begin(), r.end(), [](const BtDevice& a, const BtDevice& b) { return a.On != b.On ? a.On : _wcsicmp(a.Name.c_str(), b.Name.c_str()) < 0; });
        return r;
    }
    /// The device's glyph by its Bluetooth class: phone, computer, sound, game controller, keyboard, mouse, else Bluetooth's own.
    inline wchar_t BtGlyph(const BtDevice& d)
    {
        if (d.Major == 1) return 0xE7F8;
        if (d.Major == 2) return 0xE8EA;
        if (d.Major == 4) return d.Minor == 5 ? 0xE7F5 : 0xE7F6; // 5: a loudspeaker
        if (d.Major == 5) return (d.Minor & 15) == 1 || (d.Minor & 15) == 2 ? 0xE7FC : (d.Minor & 16) ? 0xE765 : (d.Minor & 32) ? 0xE962 : 0xE702;
        return d.Audio ? 0xE7F6 : 0xE702;
    }

    // ---------- night light ----------
    // Windows' own state of it, in HKCU's CloudStore: no documented API. A "CB" record: a Unix time, then an inner "CB" record of
    // Length bytes whose field 0 (10 00) is there only while it is on, then what turned it (D0 0A 02: the user) and a FILETIME of
    // when (C6 14). One never used has an empty inner record. Anything else is a format this code doesn't know: no block.
    enum class Night { Unknown = -1, Off = 0, On = 1 };
    inline bool NightVarint(const std::vector<uint8_t>& b, size_t& i, unsigned long long& value)
    {
        value = 0;
        for (int shift = 0; shift < 64 && i < b.size(); shift += 7)
        {
            const uint8_t c = b[i++];
            value |= static_cast<unsigned long long>(c & 0x7F) << shift;
            if (!(c & 0x80)) return true;
        }
        return false;
    }
    /// stamp: the record's Unix time.
    inline Night ReadNight(const std::vector<uint8_t>& b, unsigned long long& stamp)
    {
        size_t i = 0;
        const auto eat = [&](std::initializer_list<uint8_t> bytes)
        {
            if (b.size() - i < bytes.size() || !std::equal(bytes.begin(), bytes.end(), b.begin() + i)) return false;
            i += bytes.size();
            return true;
        };
        if (!eat({ 0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06 }) || !NightVarint(b, i, stamp) || !eat({ 0x2A, 0x2B, 0x0E }) || i >= b.size()) return Night::Unknown;
        const size_t length = b[i++], start = i;
        if (length > 0x7F || !eat({ 0x43, 0x42, 0x01, 0x00 })) return Night::Unknown;
        const bool on = eat({ 0x10, 0x00 });
        eat({ 0xD0, 0x0A, 0x02 });
        unsigned long long when;
        if (eat({ 0xC6, 0x14 }) && !NightVarint(b, i, when)) return Night::Unknown;
        if (!eat({ 0x00 }) || i - start != length || !eat({ 0x00, 0x00, 0x00 }) || i != b.size()) return Night::Unknown;
        return on ? Night::On : Night::Off;
    }
    /// The record Windows' own Settings writes for on or off, newer than the one there (Windows drops an older one).
    inline std::vector<uint8_t> WriteNight(bool on, unsigned long long unixNow, unsigned long long stampThere, unsigned long long fileTime)
    {
        const auto varint = [](std::vector<uint8_t>& out, unsigned long long v) { do { out.push_back(static_cast<uint8_t>((v & 0x7F) | (v > 0x7F ? 0x80 : 0))); v >>= 7; } while (v); };
        std::vector<uint8_t> inner{ 0x43, 0x42, 0x01, 0x00 };
        if (on) inner.insert(inner.end(), { 0x10, 0x00 });
        inner.insert(inner.end(), { 0xD0, 0x0A, 0x02, 0xC6, 0x14 });
        varint(inner, fileTime);
        inner.push_back(0);
        std::vector<uint8_t> r{ 0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06 };
        varint(r, (std::max)(unixNow, stampThere + 1));
        r.insert(r.end(), { 0x2A, 0x2B, 0x0E, static_cast<uint8_t>(inner.size()) });
        r.insert(r.end(), inner.begin(), inner.end());
        r.insert(r.end(), { 0x00, 0x00, 0x00 });
        return r;
    }
}
