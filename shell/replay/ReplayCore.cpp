#include "ReplayCore.h"
#include <algorithm>
#include <cstring>
#include <cwchar>
#include <regex>

namespace KosReplay
{
    namespace
    {
        bool Number(const std::wstring& text, int64_t min, int64_t max, int64_t& value)
        {
            if (text.empty() || text.size() > 12) return false;
            int64_t v = 0;
            for (auto c : text)
            {
                if (c < L'0' || c > L'9') return false;
                v = v * 10 + (c - L'0');
            }
            if (v < min || v > max) return false;
            value = v;
            return true;
        }

        bool Chars(const std::wstring& text, size_t min, size_t max, bool (*ok)(wchar_t))
        {
            return text.size() >= min && text.size() <= max && std::all_of(text.begin(), text.end(), ok);
        }

        /// A full local folder on a drive letter: no share, device path, relative part or "..".
        bool LocalFolder(const std::wstring& f)
        {
            if (f.size() < 3 || f.size() > 240) return false;
            if (!((f[0] >= L'A' && f[0] <= L'Z') || (f[0] >= L'a' && f[0] <= L'z')) || f[1] != L':' || f[2] != L'\\') return false;
            for (size_t i = 2; i < f.size(); i++)
                if (f[i] < 32 || wcschr(L":*?\"<>|/", f[i])) return false;
            size_t at = 3;
            while (at <= f.size())
            {
                auto end = f.find(L'\\', at);
                if (end == std::wstring::npos) end = f.size();
                auto part = f.substr(at, end - at);
                if (part == L"." || part == L"..") return false;
                at = end + 1;
            }
            return true;
        }

        bool ExeName(const std::wstring& n)
        {
            if (n.size() < 5 || n.size() > 64) return false;
            for (auto c : n) if (c < 32 || wcschr(L"\\/:*?\"<>|", c)) return false;
            auto lower = n.substr(n.size() - 4);
            std::transform(lower.begin(), lower.end(), lower.begin(), [](wchar_t c) { return static_cast<wchar_t>(towlower(c)); });
            return lower == L".exe";
        }

        bool PipeChar(wchar_t c) { return (c >= L'A' && c <= L'Z') || (c >= L'a' && c <= L'z') || (c >= L'0' && c <= L'9') || c == L'-'; }
        bool EndpointChar(wchar_t c) { return (c >= L'A' && c <= L'Z') || (c >= L'a' && c <= L'z') || (c >= L'0' && c <= L'9') || wcschr(L"{}.-#&_", c); }
    }

    std::vector<std::wstring> SplitCommandLine(const std::wstring& line)
    {
        // CommandLineToArgvW's rules: backslashes before a quote escape it in pairs; a quote toggles quoting; "" inside quotes is a quote.
        std::vector<std::wstring> args;
        std::wstring cur;
        bool inQuotes = false, any = false;
        for (size_t i = 0; i < line.size();)
        {
            auto c = line[i];
            if (!inQuotes && (c == L' ' || c == L'\t'))
            {
                if (any) { args.push_back(cur); cur.clear(); any = false; }
                i++;
                continue;
            }
            any = true;
            if (c == L'\\')
            {
                size_t n = 0;
                while (i < line.size() && line[i] == L'\\') { n++; i++; }
                if (i < line.size() && line[i] == L'"') { cur.append(n / 2, L'\\'); if (n % 2) { cur += L'"'; i++; } }
                else cur.append(n, L'\\');
                continue;
            }
            if (c == L'"')
            {
                if (inQuotes && i + 1 < line.size() && line[i + 1] == L'"') { cur += L'"'; i += 2; continue; }
                inQuotes = !inQuotes;
                i++;
                continue;
            }
            cur += c;
            i++;
        }
        if (any) args.push_back(cur);
        return args;
    }

    const wchar_t* CodecName(Codec codec) { return codec == Codec::H264 ? L"h264" : codec == Codec::Hevc ? L"hevc" : L"av1"; }

    std::wstring Parse(const std::vector<std::wstring>& args, Options& o)
    {
        o = Options{};
        bool monitor = false, window = false;
        for (size_t i = 0; i < args.size(); i++)
        {
            const auto& a = args[i];
            auto value = [&](std::wstring& v) { if (i + 1 >= args.size()) return false; v = args[++i]; return true; };
            std::wstring v;
            int64_t n = 0;
            if (a == L"--probe") o.Probe = true;
            else if (a == L"--monitor") monitor = true;
            else if (a == L"--window") { if (!value(v) || !Number(v, 1, 0xFFFFFFFFLL, n)) return L"--window needs a window handle."; o.Window = static_cast<uint64_t>(n); window = true; }
            else if (a == L"--fps") { if (!value(v) || !Number(v, 30, 120, n) || (n != 30 && n != 60 && n != 120)) return L"--fps is 30, 60 or 120."; o.Fps = static_cast<int>(n); }
            else if (a == L"--height") { if (!value(v) || !Number(v, 0, 1080, n) || (n != 0 && n != 720 && n != 1080)) return L"--height is 0 (native), 720 or 1080."; o.Height = static_cast<int>(n); }
            else if (a == L"--codec")
            {
                if (!value(v)) return L"--codec needs a codec.";
                if (v == L"h264") o.Video = Codec::H264; else if (v == L"hevc") o.Video = Codec::Hevc; else if (v == L"av1") o.Video = Codec::Av1;
                else return L"--codec is h264, hevc or av1.";
            }
            else if (a == L"--kbps") { if (!value(v) || !Number(v, MinKbps, MaxKbps, n)) return L"--kbps is 1000 to 150000."; o.Kbps = static_cast<int>(n); }
            else if (a == L"--seconds") { if (!value(v) || !Number(v, MinSeconds, MaxSeconds, n)) return L"--seconds is 15 to 300."; o.Seconds = static_cast<int>(n); }
            else if (a == L"--audio")
            {
                if (!value(v)) return L"--audio needs a source.";
                if (v == L"none") o.Sound = Audio::None; else if (v == L"system") o.Sound = Audio::System; else if (v == L"apps") o.Sound = Audio::Apps;
                else return L"--audio is none, system or apps.";
            }
            else if (a == L"--apps")
            {
                if (!value(v)) return L"--apps needs program names.";
                size_t at = 0;
                while (at <= v.size())
                {
                    auto end = v.find(L'|', at);
                    if (end == std::wstring::npos) end = v.size();
                    auto name = v.substr(at, end - at);
                    if (!ExeName(name)) return L"--apps takes program names like game.exe, separated by |.";
                    o.Apps.push_back(name);
                    at = end + 1;
                }
                if (o.Apps.size() > 16) return L"--apps takes at most 16 programs.";
            }
            else if (a == L"--mic") { if (!value(v) || !(v == L"default" || Chars(v, 1, 160, EndpointChar))) return L"--mic is default or a device id."; o.Mic = v; }
            else if (a == L"--out-volume") { if (!value(v) || !Number(v, 0, MaxVolume, n)) return L"--out-volume is 0 to 200."; o.OutVolume = static_cast<int>(n); }
            else if (a == L"--mic-volume") { if (!value(v) || !Number(v, 0, MaxVolume, n)) return L"--mic-volume is 0 to 200."; o.MicVolume = static_cast<int>(n); }
            else if (a == L"--split") o.Split = true;
            else if (a == L"--folder") { if (!value(v) || !LocalFolder(v)) return L"--folder must be a full local folder, like D:\\Clips."; o.Folder = v; }
            else if (a == L"--max-mb") { if (!value(v) || !Number(v, 0, 16LL * 1024 * 1024, n)) return L"--max-mb is 0 (no limit) to 16777216."; o.MaxMb = n; }
            else if (a == L"--pipe-in") { if (!value(v) || !Chars(v, 8, 80, PipeChar)) return L"--pipe-in needs a pipe name."; o.PipeIn = v; }
            else if (a == L"--pipe-out") { if (!value(v) || !Chars(v, 8, 80, PipeChar)) return L"--pipe-out needs a pipe name."; o.PipeOut = v; }
            else return L"Unknown argument: " + a.substr(0, 40);
        }
        if (o.Probe) return L"";
        if (monitor == window) return L"Choose --monitor or --window.";
        o.OnlyWindow = window;
        if (o.Sound == Audio::Apps && o.Apps.empty()) return L"--audio apps needs --apps.";
        if (o.Sound != Audio::Apps && !o.Apps.empty()) return L"--apps goes with --audio apps.";
        if (static_cast<int64_t>(o.Kbps) * 1000 / 8 * o.Seconds > MaxVideoBytes) return L"The bitrate is too high for that clip length (the memory it would take).";
        if (o.Folder.empty()) return L"--folder is missing.";
        if (o.PipeIn.empty() || o.PipeOut.empty()) return L"--pipe-in and --pipe-out are missing.";
        return L"";
    }

    std::wstring Describe(const Options& o)
    {
        std::wstring apps;
        for (auto& a : o.Apps) apps += (apps.empty() ? L"" : L"|") + a;
        return std::wstring(o.OnlyWindow ? L"window=" + std::to_wstring(o.Window) : L"monitor") + L";fps=" + std::to_wstring(o.Fps) + L";height=" + std::to_wstring(o.Height)
            + L";codec=" + CodecName(o.Video) + L";kbps=" + std::to_wstring(o.Kbps) + L";seconds=" + std::to_wstring(o.Seconds)
            + L";audio=" + (o.Sound == Audio::None ? L"none" : o.Sound == Audio::System ? L"system" : L"apps") + L";apps=" + apps + L";mic=" + o.Mic
            + L";out=" + std::to_wstring(o.OutVolume) + L";micvol=" + std::to_wstring(o.MicVolume) + L";split=" + (o.Split ? L"1" : L"0")
            + L";folder=" + o.Folder + L";maxmb=" + std::to_wstring(o.MaxMb);
    }

    void VideoRing::Push(std::shared_ptr<const Frame> frame)
    {
        _bytes += static_cast<int64_t>(frame->Data.size());
        _frames.push_back(std::move(frame));
        Trim();
    }

    void VideoRing::Trim()
    {
        // Frames before the first key frame can't start a clip: they go at once.
        while (!_frames.empty() && !_frames.front()->Key) { _bytes -= static_cast<int64_t>(_frames.front()->Data.size()); _frames.pop_front(); }
        while (_frames.size() > 1)
        {
            size_t next = 1;
            while (next < _frames.size() && !_frames[next]->Key) next++;
            if (next == _frames.size()) return; // a single group of pictures: nothing can go
            const auto end = _frames.back()->Pts + _frames.back()->Duration;
            if (end - _frames[next]->Pts < _window && _bytes <= _max) return; // the next group alone wouldn't cover the window yet
            for (size_t i = 0; i < next; i++) { _bytes -= static_cast<int64_t>(_frames.front()->Data.size()); _frames.pop_front(); }
        }
    }

    std::vector<std::shared_ptr<const Frame>> VideoRing::Snapshot() const
    {
        return { _frames.begin(), _frames.end() }; // Trim keeps a key frame first
    }

    void AudioRing::Append(const int16_t* samples, int64_t frames)
    {
        for (int64_t i = 0; i < frames; i++)
        {
            const auto at = static_cast<size_t>((_end + i) % _capacity) * Channels;
            for (int c = 0; c < Channels; c++) _data[at + c] = samples[i * Channels + c];
        }
        _end += frames;
    }

    void AudioRing::Copy(int64_t from, int64_t to, int16_t* out) const
    {
        const auto begin = Begin();
        for (int64_t f = from; f < to; f++)
        {
            const auto o = static_cast<size_t>(f - from) * Channels;
            if (f < begin || f >= _end) { for (int c = 0; c < Channels; c++) out[o + c] = 0; continue; }
            const auto at = static_cast<size_t>(f % _capacity) * Channels;
            for (int c = 0; c < Channels; c++) out[o + c] = _data[at + c];
        }
    }

    Placement Place(int64_t expected, int64_t at, int64_t count, int64_t tolerance)
    {
        const auto d = at - expected;
        if (d > tolerance) return { d, 0 };
        if (d < -tolerance) return { 0, std::min(-d, count) };
        return {};
    }

    int64_t FrameAt(int64_t hns)
    {
        if (hns <= 0) return 0;
        // hns × 48000 / 10^7 = hns × 3 / 625, without overflow for any recording length
        return hns / 625 * 3 + (hns % 625) * 3 / 625;
    }

    int64_t HnsSince(int64_t counter, int64_t start, int64_t frequency)
    {
        const auto t = counter - start;
        if (t <= 0 || frequency <= 0) return 0;
        return t / frequency * Hns + (t % frequency) * Hns / frequency;
    }

    void ToPcm16(const float* in, int16_t* out, size_t count)
    {
        for (size_t i = 0; i < count; i++)
        {
            const auto v = std::clamp(in[i], -1.0f, 1.0f) * 32767.0f;
            out[i] = static_cast<int16_t>(v >= 0 ? v + 0.5f : v - 0.5f);
        }
    }

    std::vector<uint8_t> ParameterSets(const uint8_t* data, size_t size, Codec codec)
    {
        std::vector<uint8_t> sets;
        size_t i = 0;
        auto startCode = [&](size_t at, size_t& length) {
            if (at + 3 <= size && data[at] == 0 && data[at + 1] == 0 && data[at + 2] == 1) { length = 3; return true; }
            if (at + 4 <= size && data[at] == 0 && data[at + 1] == 0 && data[at + 2] == 0 && data[at + 3] == 1) { length = 4; return true; }
            return false;
        };
        size_t length = 0;
        while (i < size && !startCode(i, length)) i++;
        while (i < size)
        {
            const auto unitStart = i + length;
            size_t next = unitStart, nextLength = 0;
            while (next < size && !startCode(next, nextLength)) next++;
            if (unitStart < size)
            {
                const auto header = data[unitStart];
                const int type = codec == Codec::Hevc ? (header >> 1) & 0x3F : header & 0x1F;
                const bool wanted = codec == Codec::Hevc ? (type == 32 || type == 33 || type == 34) : (type == 7 || type == 8);
                if (wanted)
                {
                    static const uint8_t code[] = { 0, 0, 0, 1 };
                    sets.insert(sets.end(), code, code + 4);
                    auto end = next;
                    while (end > unitStart && data[end - 1] == 0) end--; // trailing zeros belong to the next start code
                    sets.insert(sets.end(), data + unitStart, data + end);
                }
            }
            i = next;
            length = nextLength;
        }
        return sets;
    }

    std::wstring ClipName(int year, int month, int day, int hour, int minute, int second, const std::wstring& label)
    {
        wchar_t name[64];
        swprintf_s(name, L"KOS Replay %04d-%02d-%02d %02d-%02d-%02d", year, month, day, hour, minute, second);
        const auto labeled = std::wstring(name) + L" " + label + L".mp4";
        return !label.empty() && IsClipName(labeled) ? labeled : std::wstring(name) + L".mp4";
    }

    bool IsClipName(const std::wstring& name)
    {
        // "KOS Replay " + yyyy-MM-dd HH-mm-ss + an automatic clip's optional " CS2 3 kills win" + optional " (n)" + ".mp4"
        const std::wstring prefix = L"KOS Replay ";
        if (name.size() < prefix.size() + 19 + 4 || name.compare(0, prefix.size(), prefix) != 0) return false;
        const auto stamp = name.substr(prefix.size(), 19);
        for (size_t i = 0; i < stamp.size(); i++)
        {
            const bool digit = stamp[i] >= L'0' && stamp[i] <= L'9';
            if (i == 4 || i == 7 || i == 13 || i == 16) { if (stamp[i] != L'-') return false; }
            else if (i == 10) { if (stamp[i] != L' ') return false; }
            else if (!digit) return false;
        }
        auto rest = name.substr(prefix.size() + 19);
        if (rest.size() < 4 || rest.compare(rest.size() - 4, 4, L".mp4") != 0) return false;
        rest = rest.substr(0, rest.size() - 4);
        // Exactly what the engine writes (AutoClipName.Pattern): a name the user gave a clip to keep it is never one to delete.
        static const std::wregex label(L"^ (?:CS2|LoL)(?: [0-9]{1,2} (?:kills|abates)(?: (?:win|vit\u00F3ria))?| (?:win|vit\u00F3ria))(?= \\(|$)");
        rest = std::regex_replace(rest, label, L"");
        if (rest.empty()) return true;
        if (rest.size() < 4 || rest.compare(0, 2, L" (") != 0 || rest.back() != L')') return false;
        const auto n = rest.substr(2, rest.size() - 3);
        return !n.empty() && n.size() <= 4 && std::all_of(n.begin(), n.end(), [](wchar_t c) { return c >= L'0' && c <= L'9'; });
    }

    std::vector<std::wstring> ToDelete(std::vector<ClipFile> files, uint64_t limitBytes, const std::wstring& keep)
    {
        std::vector<std::wstring> gone;
        uint64_t total = 0;
        for (auto& f : files) if (IsClipName(f.Name)) total += f.Bytes; // the limit is for the clips, not the user's other files
        // The automatic clips go first (a clip's name has the game right after the time): they never push out one the user asked for.
        auto asked = [](const std::wstring& n) { return n.compare(30, 4, L" CS2") != 0 && n.compare(30, 4, L" LoL") != 0; };
        const bool savedByItself = IsClipName(keep) && !asked(keep);
        files.erase(std::remove_if(files.begin(), files.end(), [](const ClipFile& f) { return !IsClipName(f.Name); }), files.end());
        std::sort(files.begin(), files.end(), [&](const ClipFile& a, const ClipFile& b) { return asked(a.Name) != asked(b.Name) ? asked(b.Name) : a.Time != b.Time ? a.Time < b.Time : a.Name < b.Name; });
        for (auto& f : files)
        {
            if (total <= limitBytes) break;
            if (f.Name == keep) continue;
            if (savedByItself && asked(f.Name)) break; // over the limit by this one clip, until the next one takes its place
            gone.push_back(f.Name);
            total -= f.Bytes;
        }
        return gone;
    }
}

namespace
{
    int Out(const std::wstring& text, wchar_t* out, int outLength)
    {
        if (static_cast<int>(text.size()) >= outLength) return -1;
        std::copy(text.begin(), text.end(), out);
        out[text.size()] = 0;
        return static_cast<int>(text.size());
    }
}

using namespace KosReplay;

extern "C" int KosReplayParse(const wchar_t* commandLine, wchar_t* out, int outLength)
{
    Options o;
    const auto problem = Parse(SplitCommandLine(commandLine ? commandLine : L""), o);
    return Out(problem.empty() ? L"ok;" + Describe(o) : L"error;" + problem, out, outLength);
}

extern "C" void* KosReplayRingNew(int64_t windowHns, int64_t maxBytes) { return new VideoRing(windowHns, maxBytes); }
extern "C" void KosReplayRingPush(void* ring, int64_t pts, int64_t duration, int key, int bytes)
{
    auto f = std::make_shared<Frame>();
    f->Pts = pts;
    f->Duration = duration;
    f->Key = key != 0;
    f->Data.resize(static_cast<size_t>(bytes));
    static_cast<VideoRing*>(ring)->Push(std::move(f));
}
extern "C" int KosReplayRingSnapshot(void* ring, int64_t* firstPts, int64_t* end, int* firstKey)
{
    const auto frames = static_cast<VideoRing*>(ring)->Snapshot();
    *firstPts = frames.empty() ? -1 : frames.front()->Pts;
    *end = frames.empty() ? -1 : frames.back()->Pts + frames.back()->Duration;
    *firstKey = frames.empty() ? 0 : frames.front()->Key ? 1 : 0;
    return static_cast<int>(frames.size());
}
extern "C" int64_t KosReplayRingBytes(void* ring) { return static_cast<VideoRing*>(ring)->Bytes(); }
extern "C" void KosReplayRingFree(void* ring) { delete static_cast<VideoRing*>(ring); }
extern "C" void* KosReplayAudioNew(int64_t capacityFrames) { return new AudioRing(capacityFrames); }
extern "C" void KosReplayAudioAppend(void* ring, const int16_t* samples, int64_t frames) { static_cast<AudioRing*>(ring)->Append(samples, frames); }
extern "C" void KosReplayAudioCopy(void* ring, int64_t from, int64_t to, int16_t* out) { static_cast<AudioRing*>(ring)->Copy(from, to, out); }
extern "C" int64_t KosReplayAudioBegin(void* ring) { return static_cast<AudioRing*>(ring)->Begin(); }
extern "C" void KosReplayAudioFree(void* ring) { delete static_cast<AudioRing*>(ring); }
extern "C" void KosReplayPlace(int64_t expected, int64_t at, int64_t count, int64_t tolerance, int64_t* silence, int64_t* skip)
{
    const auto p = Place(expected, at, count, tolerance);
    *silence = p.Silence;
    *skip = p.Skip;
}
extern "C" int64_t KosReplayFrameAt(int64_t hns) { return FrameAt(hns); }
extern "C" int64_t KosReplayHnsSince(int64_t counter, int64_t start, int64_t frequency) { return HnsSince(counter, start, frequency); }
extern "C" void KosReplayToPcm16(const float* in, int16_t* out, int count) { ToPcm16(in, out, static_cast<size_t>(count)); }
extern "C" int KosReplayParameterSets(const uint8_t* data, int size, int hevc, uint8_t* out, int outLength)
{
    const auto sets = ParameterSets(data, static_cast<size_t>(size), hevc ? Codec::Hevc : Codec::H264);
    if (static_cast<int>(sets.size()) > outLength) return -1;
    std::copy(sets.begin(), sets.end(), out);
    return static_cast<int>(sets.size());
}
extern "C" int KosReplayClipName(int year, int month, int day, int hour, int minute, int second, const wchar_t* label, wchar_t* out, int outLength)
{
    return Out(ClipName(year, month, day, hour, minute, second, label ? label : L""), out, outLength);
}
extern "C" int KosReplayIsClipName(const wchar_t* name) { return IsClipName(name ? name : L"") ? 1 : 0; }
extern "C" int KosReplayToDelete(const wchar_t* names, const uint64_t* bytes, const uint64_t* times, uint64_t limitBytes, const wchar_t* keep, wchar_t* out, int outLength)
{
    std::vector<ClipFile> files;
    std::wstring all = names ? names : L"";
    size_t at = 0, i = 0;
    while (!all.empty() && at <= all.size())
    {
        auto end = all.find(L'|', at);
        if (end == std::wstring::npos) end = all.size();
        files.push_back({ all.substr(at, end - at), bytes[i], times[i] });
        i++;
        at = end + 1;
    }
    std::wstring joined;
    for (auto& n : ToDelete(files, limitBytes, keep ? keep : L"")) joined += (joined.empty() ? L"" : L"|") + n;
    return Out(joined, out, outLength);
}
