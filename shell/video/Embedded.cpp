#include "Embedded.h"
#include "VideoCore.h"
#include <windows.h>
#include <algorithm>
#include <cstring>

namespace KosVideo::Subtitles
{
    namespace
    {
        /// The file read through a small window: a video's frames are skipped, not read through.
        struct File
        {
            HANDLE Handle = INVALID_HANDLE_VALUE;
            uint64_t Size = 0;
            uint64_t At = 0;           // of Window
            std::string Window;

            explicit File(const wchar_t* path)
            {
                Handle = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
                LARGE_INTEGER size{};
                if (Handle != INVALID_HANDLE_VALUE && GetFileType(Handle) == FILE_TYPE_DISK && GetFileSizeEx(Handle, &size)) Size = static_cast<uint64_t>(size.QuadPart);
            }
            ~File() { if (Handle != INVALID_HANDLE_VALUE) CloseHandle(Handle); }
            File(const File&) = delete;

            /// `length` bytes at `offset`, or false when they aren't all there.
            bool Read(uint64_t offset, size_t length, std::string& out)
            {
                if (offset > Size || length > Size - offset || length > MaxBlock) return false;
                if (offset < At || offset + length > At + Window.size())
                {
                    Window.resize(static_cast<size_t>((std::min<uint64_t>)((std::max<size_t>)(length, 4096), Size - offset)));
                    OVERLAPPED from{};
                    from.Offset = static_cast<DWORD>(offset);
                    from.OffsetHigh = static_cast<DWORD>(offset >> 32);
                    DWORD read = 0;
                    if (!ReadFile(Handle, Window.data(), static_cast<DWORD>(Window.size()), &read, &from)) read = 0;
                    Window.resize(read);
                    At = offset;
                    if (length > Window.size()) return false;
                }
                out.assign(Window, static_cast<size_t>(offset - At), length);
                return true;
            }
        };

        uint64_t Number(const std::string& bytes)
        {
            uint64_t value = 0;
            for (size_t i = 0; i < bytes.size() && i < 8; i++) value = (value << 8) | static_cast<unsigned char>(bytes[i]);
            return value;
        }

        std::wstring Utf8(const std::string& bytes)
        {
            std::string text = "\xEF\xBB\xBF" + bytes.substr(0, bytes.find('\0'));
            return Decode(text);
        }

        /// The line of a MKV block as this track's kind writes it.
        bool TextCue(int64_t from, int64_t to, const std::string& bytes, bool ass, Cue& cue)
        {
            std::wstring text = Utf8(bytes);
            if (ass)
            {
                // "ReadOrder,Layer,Style,Name,MarginL,MarginR,MarginV,Effect,Text"
                size_t at = 0;
                for (int comma = 0; comma < 8; comma++)
                {
                    at = text.find(L',', at);
                    if (at == std::wstring::npos) return false;
                    at++;
                }
                std::wstring plain;
                size_t end = text.find(L'}', at);
                for (size_t i = at; i < text.size() && plain.size() < 2 * MaxCueText; i++)
                {
                    if (text[i] == L'{')
                    {
                        while (end != std::wstring::npos && end < i) end = text.find(L'}', i);
                        if (end != std::wstring::npos)
                        {
                            // drawing: what follows is a shape's coordinates, not words
                            const std::wstring_view inside(text.data() + i, end - i);
                            for (size_t p = inside.find(L"\\p"); p != std::wstring_view::npos; p = inside.find(L"\\p", p + 2))
                                if (p + 2 < inside.size() && inside[p + 2] >= L'1' && inside[p + 2] <= L'9') return false;
                            i = end;
                            continue;
                        }
                    }
                    if (text[i] == L'\\' && i + 1 < text.size() && (text[i + 1] == L'N' || text[i + 1] == L'n' || text[i + 1] == L'h'))
                    {
                        plain += text[++i] == L'h' ? L' ' : L'\n';
                        continue;
                    }
                    plain += text[i];
                }
                text = std::move(plain);
            }
            else std::erase(text, L'\r');
            return MakeCue(from, to, text, cue);
        }

        // ---------- Matroska ----------

        struct Element { uint32_t Id = 0; uint64_t Data = 0, Size = 0; bool Unknown = false; };

        /// The element at `at`: its ID and size as EBML's variable length numbers.
        bool ElementAt(File& file, uint64_t at, Element& e)
        {
            std::string head;
            if (at >= file.Size || !file.Read(at, static_cast<size_t>((std::min<uint64_t>)(12, file.Size - at)), head)) return false;
            const auto length = [&](size_t i, int most) -> int
            {
                if (i >= head.size()) return 0;
                const auto first = static_cast<unsigned char>(head[i]);
                for (int n = 1; n <= most; n++) if (first & (0x80 >> (n - 1))) return i + n <= head.size() ? n : 0;
                return 0;
            };
            const int id = length(0, 4);
            const int size = id ? length(static_cast<size_t>(id), 8) : 0;
            if (!size) return false;
            e.Id = static_cast<uint32_t>(Number(head.substr(0, static_cast<size_t>(id))));
            const uint64_t mask = (uint64_t{ 1 } << (7 * size)) - 1;
            e.Size = Number(head.substr(static_cast<size_t>(id), static_cast<size_t>(size))) & mask;
            e.Unknown = e.Size == mask;
            e.Data = at + id + size;
            return true;
        }

        struct MkvTrack
        {
            uint64_t Number = 0, Type = 0;
            std::string Codec, Language = "eng", Bcp47, Name;
            bool Default = true, Encoded = false;
        };

        std::vector<Embedded> ReadMatroska(File& file, const std::function<bool(const std::vector<Embedded>&)>& progress, unsigned every)
        {
            std::vector<Embedded> found;
            std::vector<MkvTrack> tracks;
            std::vector<uint64_t> numbers;   // of the text tracks, as `found` has them
            std::vector<size_t> where;
            std::vector<bool> ass;
            uint64_t scale = 1'000'000, cluster = 0, groupEnd = 0, total = 0, cues = 0;
            struct { bool Set = false; size_t Track = 0; int64_t Time = 0, Length = -1; std::string Bytes; } block;
            int64_t groupLength = -1;
            ULONGLONG told = GetTickCount64();
            bool listed = false;

            const auto ms = [&](int64_t ticks) { return static_cast<int64_t>(static_cast<double>(ticks) * scale / 1'000'000.0 + 0.5); };
            const auto finish = [&]
            {
                if (block.Set && found[block.Track].Cues.size() < MaxCues && cues < MaxEmbeddedCues && total < MaxEmbeddedText && block.Time >= 0 && block.Time < (int64_t{ 1 } << 40))
                {
                    // without a duration: five seconds
                    const int64_t from = ms(block.Time), to = block.Length > 0 && block.Length < (int64_t{ 1 } << 40) ? ms(block.Time + block.Length) : from + 5000;
                    Cue cue;
                    if (TextCue(from, to, block.Bytes, ass[block.Track], cue)) { total += cue.Text.size(); cues++; found[block.Track].Cues.push_back(std::move(cue)); }
                }
                block.Set = false;
                groupLength = -1;
            };
            const auto list = [&]
            {
                listed = true;
                for (const MkvTrack& t : tracks)
                {
                    if (t.Type != 0x11 || found.size() >= MaxEmbeddedTracks) continue;
                    Embedded e;
                    e.Number = static_cast<uint32_t>(t.Number);
                    e.Language = Utf8(t.Bcp47.empty() ? t.Language : t.Bcp47);
                    e.Title = Utf8(t.Name).substr(0, 80);
                    e.Default = t.Default;
                    const bool isAss = t.Codec == "S_TEXT/ASS" || t.Codec == "S_TEXT/SSA" || t.Codec == "S_ASS" || t.Codec == "S_SSA";
                    const bool text = isAss || t.Codec == "S_TEXT/UTF8" || t.Codec == "S_TEXT/ASCII" || t.Codec == "S_TEXT/WEBVTT";
                    if (t.Codec == "S_HDMV/PGS" || t.Codec == "S_VOBSUB" || t.Codec == "S_DVBSUB" || t.Codec == "S_IMAGE/BMP") e.Why = Unusable::Picture;
                    else if (!text) e.Why = Unusable::Format;
                    // shortcut: compressed or header-stripped subtitle tracks aren't read (writers leave text ones as they are)
                    else if (t.Encoded) e.Why = Unusable::Compressed;
                    else { numbers.push_back(t.Number); where.push_back(found.size()); }
                    found.push_back(std::move(e));
                    ass.push_back(isAss);
                }
            };

            std::string value;
            const auto read = [&](const Element& e) { return !e.Unknown && e.Size <= 256 && file.Read(e.Data, static_cast<size_t>(e.Size), value); };
            uint64_t at = 0;
            Element e;
            // One flat walk: the containers that matter are entered (also those of unknown size, a recording's), the rest skipped.
            for (uint32_t count = 1; ElementAt(file, at, e); count++)
            {
                // first: the containers below go on to the next element from the middle of the loop
                if (progress && !(count & (every ? 255 : 0)) && GetTickCount64() - told >= every)
                {
                    told = GetTickCount64();
                    if (!progress(found)) return {};
                }
                if (groupEnd && at >= groupEnd) { finish(); groupEnd = 0; }
                switch (e.Id)
                {
                case 0x18538067: case 0x1549A966: case 0x1654AE6B: at = e.Data; continue;   // Segment, Info, Tracks
                case 0x1F43B675:                                                            // Cluster
                    finish();
                    if (!listed) list();
                    if (numbers.empty()) return found;                                      // nothing to read in the rest
                    cluster = 0;
                    at = e.Data;
                    continue;
                case 0xAE: if (tracks.size() < 4 * MaxEmbeddedTracks && !listed) tracks.emplace_back(); at = e.Data; continue;
                case 0xA0: finish(); groupEnd = e.Unknown ? 0 : e.Data + e.Size; at = e.Data; continue;
                case 0x6D80: if (!tracks.empty()) tracks.back().Encoded = true; break;
                case 0x2AD7B1: if (read(e) && Number(value) > 0 && Number(value) <= 1'000'000'000) scale = Number(value); break;
                case 0xD7: if (!tracks.empty() && read(e)) tracks.back().Number = Number(value); break;
                case 0x83: if (!tracks.empty() && read(e)) tracks.back().Type = Number(value); break;
                case 0x88: if (!tracks.empty() && read(e)) tracks.back().Default = Number(value) != 0; break;
                case 0x86: if (!tracks.empty() && read(e)) tracks.back().Codec = value.substr(0, value.find('\0')); break;
                case 0x22B59C: if (!tracks.empty() && read(e)) tracks.back().Language = value; break;
                case 0x22B59D: if (!tracks.empty() && read(e)) tracks.back().Bcp47 = value; break;
                case 0x536E: if (!tracks.empty() && read(e)) tracks.back().Name = value; break;
                case 0xE7: if (read(e)) cluster = Number(value); break;
                case 0x9B:
                    if (read(e)) { groupLength = static_cast<int64_t>(Number(value) & 0xFF'FFFF'FFFF); if (block.Set) block.Length = groupLength; }
                    break;
                case 0xA1: case 0xA3:                                                       // Block, SimpleBlock
                {
                    if (e.Id == 0xA3) finish();
                    std::string head;
                    if (e.Unknown || e.Size < 4 || !file.Read(e.Data, static_cast<size_t>((std::min<uint64_t>)(11, e.Size)), head)) break;
                    int n = 0;
                    const auto first = static_cast<unsigned char>(head[0]);
                    for (int i = 1; i <= 8 && !n; i++) if (first & (0x80 >> (i - 1))) n = i;
                    if (!n || static_cast<size_t>(n) + 3 > head.size()) break;
                    const uint64_t track = Number(head.substr(0, static_cast<size_t>(n))) & ((uint64_t{ 1 } << (7 * n)) - 1);
                    const auto it = std::find(numbers.begin(), numbers.end(), track);
                    if (it == numbers.end() || (head[static_cast<size_t>(n) + 2] & 0x06)) break;  // another track, or laced
                    const uint64_t skip = static_cast<uint64_t>(n) + 3;
                    if (!file.Read(e.Data + skip, static_cast<size_t>((std::min<uint64_t>)(e.Size - skip, MaxBlock + 1)), block.Bytes)) break;
                    const auto relative = static_cast<int16_t>(Number(head.substr(static_cast<size_t>(n), 2)));
                    block.Set = true;
                    block.Track = where[static_cast<size_t>(it - numbers.begin())];
                    block.Time = static_cast<int64_t>(cluster & 0xFF'FFFF'FFFF) + relative;
                    block.Length = groupLength;
                    break;
                }
                default: break;
                }
                if (e.Unknown || e.Size > file.Size - e.Data) break;   // cut short, or lying: what was read stays
                at = e.Data + e.Size;
            }
            finish();
            if (!listed) list();
            return found;
        }

        // ---------- MP4 ----------

        std::vector<Embedded> ReadMp4(File& file, const wchar_t* path, const std::function<bool(const std::vector<Embedded>&)>& progress, unsigned every)
        {
            const Movie movie = InspectPath(path);
            std::vector<Embedded> found;
            size_t total = 0, cues = 0;
            uint64_t readBytes = 0;
            ULONGLONG told = GetTickCount64();
            for (const Track& t : movie.Tracks)
            {
                if (t.Kind != TrackKind::Subtitle || found.size() >= MaxEmbeddedTracks) continue;
                Embedded e;
                e.Number = t.Id;
                if (t.Language) for (int shift = 10; shift >= 0; shift -= 5) e.Language += static_cast<wchar_t>(0x60 + ((t.Language >> shift) & 31));
                if (t.Codec == 'mp4s') e.Why = Unusable::Picture;
                else if (t.Codec != 'tx3g' && t.Codec != 'text') e.Why = Unusable::Format;
                const size_t samples = (std::min)({ t.SampleRanges.size(), t.Pts.size(), t.Durations.size() });
                std::string bytes;
                for (size_t i = 0; e.Why == Unusable::No && i < samples && e.Cues.size() < MaxCues && cues < MaxEmbeddedCues && total < MaxEmbeddedText && readBytes < MaxSampleBytes; i++)
                {
                    if (progress && !(i & (every ? 255 : 0)) && GetTickCount64() - told >= every)
                    {
                        told = GetTickCount64();
                        if (!progress(found)) return {};
                    }
                    const Range r = t.SampleRanges[i];
                    if (r.Size <= 2 || r.Size > MaxBlock || !file.Read(r.Offset, static_cast<size_t>(r.Size), bytes)) continue;
                    readBytes += r.Size;
                    const size_t length = (std::min)(static_cast<size_t>(Number(bytes.substr(0, 2))), bytes.size() - 2);
                    if (!length || t.Pts[i] < 0 || !t.Timescale) continue;
                    std::string raw = bytes.substr(2, length);
                    // UTF-8, or UTF-16 with its mark
                    const std::wstring text = Decode(raw.compare(0, 2, "\xFE\xFF") == 0 || raw.compare(0, 2, "\xFF\xFE") == 0 ? raw : "\xEF\xBB\xBF" + raw);
                    Cue cue;
                    cue.From = static_cast<int64_t>(static_cast<double>(t.Pts[i]) * 1000 / t.Timescale + 0.5);
                    cue.To = static_cast<int64_t>(static_cast<double>(t.Pts[i] + t.Durations[i]) * 1000 / t.Timescale + 0.5);
                    // literal text, not markup: only the control characters go
                    for (wchar_t c : text)
                        if (cue.Text.size() < MaxCueText && (c >= 0x20 || c == L'\n')) cue.Text += c;
                    while (!cue.Text.empty() && (cue.Text.back() == L'\n' || cue.Text.back() == L' ')) cue.Text.pop_back();
                    if (cue.Text.empty() || cue.To <= cue.From) continue;
                    // the boxes after the text: 'styl' says which characters are bold or italic
                    for (size_t at = 2 + length; at + 10 <= bytes.size();)
                    {
                        const size_t size = static_cast<size_t>(Number(bytes.substr(at, 4)));
                        if (size < 8 || size > bytes.size() - at) break;
                        if (bytes.compare(at + 4, 4, "styl") == 0 && size >= 10)
                        {
                            const size_t records = (std::min)(static_cast<size_t>(Number(bytes.substr(at + 8, 2))), (size - 10) / 12);
                            for (size_t k = 0; k < records && cue.Runs.size() < 64; k++)
                            {
                                const size_t p = at + 10 + 12 * k;
                                const auto from = static_cast<uint32_t>(Number(bytes.substr(p, 2))), to = static_cast<uint32_t>(Number(bytes.substr(p + 2, 2)));
                                const auto face = static_cast<unsigned char>(bytes[p + 6]);
                                if (from >= to || from >= cue.Text.size()) continue;
                                const uint32_t n = (std::min)(to, static_cast<uint32_t>(cue.Text.size())) - from;
                                if (face & 1) cue.Runs.push_back({ from, n, false, true });
                                if (face & 2) cue.Runs.push_back({ from, n, true, false });
                            }
                        }
                        at += size;
                    }
                    total += cue.Text.size();
                    cues++;
                    e.Cues.push_back(std::move(cue));
                }
                found.push_back(std::move(e));
            }
            return found;
        }

        void SortByStart(std::vector<Embedded>& tracks)
        {
            for (auto& t : tracks) std::stable_sort(t.Cues.begin(), t.Cues.end(), [](const Cue& a, const Cue& b) { return a.From < b.From; });
        }
    }

    std::vector<Embedded> ReadEmbedded(const wchar_t* path, const std::function<bool(const std::vector<Embedded>&)>& progress, unsigned every)
    {
        std::vector<Embedded> found;
        File file(path);
        std::string head;
        if (!file.Read(0, 8, head)) return found;
        std::vector<size_t> sent;   // cues of each track already given
        bool stopped = false;
        const auto sorted = !progress ? std::function<bool(const std::vector<Embedded>&)>() : [&](const std::vector<Embedded>& so)
        {
            std::vector<Embedded> fresh;
            for (size_t i = 0; i < so.size(); i++)
            {
                const Embedded& t = so[i];
                const bool more = i < sent.size();
                if (!more) sent.push_back(0);
                fresh.push_back({ t.Number, t.Language, t.Title, t.Default, t.Why, { t.Cues.begin() + static_cast<ptrdiff_t>(sent[i]), t.Cues.end() }, more });
                sent[i] = t.Cues.size();
            }
            SortByStart(fresh);
            if (!progress(fresh)) stopped = true;
            return !stopped;
        };
        // by what the file is, not by its name
        found = head.compare(0, 4, "\x1A\x45\xDF\xA3") == 0 ? ReadMatroska(file, sorted, every) : ReadMp4(file, path, sorted, every);
        if (sorted && !stopped) sorted(found);   // the rest, before the sort moves what `sent` counts
        SortByStart(found);
        return found;
    }

    void Merge(std::vector<Cue>& into, std::vector<Cue>&& fresh, bool more)
    {
        if (!more) { into = std::move(fresh); return; }
        const auto earlier = [](const Cue& a, const Cue& b) { return a.From < b.From; };
        const size_t had = into.size();
        into.insert(into.end(), std::make_move_iterator(fresh.begin()), std::make_move_iterator(fresh.end()));
        // each batch comes sorted: only one that starts before the old end needs the two joined by time
        if (had && into.size() > had && earlier(into[had], into[had - 1]))
            std::inplace_merge(into.begin(), into.begin() + static_cast<ptrdiff_t>(had), into.end(), earlier);
    }

    std::vector<const Embedded*> Order(const std::vector<Embedded>& tracks, const std::wstring& tag)
    {
        wchar_t language[128] = L"-";
        GetLocaleInfoEx(tag.c_str(), LOCALE_SNATIVELANGUAGENAME, language, ARRAYSIZE(language));
        std::vector<const Embedded*> order;
        for (const auto& t : tracks) order.push_back(&t);
        const auto rank = [&](const Embedded* t) { return LanguageName(t->Language).starts_with(language) ? 0 : t->Default ? 1 : 2; };
        std::stable_sort(order.begin(), order.end(), [&](const Embedded* a, const Embedded* b) { return rank(a) < rank(b); });
        return order;
    }

    std::wstring LanguageName(const std::wstring& code)
    {
        static const wchar_t* const three[][2] = { {L"por",L"pt"},{L"eng",L"en"},{L"spa",L"es"},{L"fre",L"fr"},{L"fra",L"fr"},{L"ger",L"de"},{L"deu",L"de"},{L"ita",L"it"},{L"jpn",L"ja"},{L"chi",L"zh"},{L"zho",L"zh"},{L"kor",L"ko"},{L"rus",L"ru"},{L"ara",L"ar"},{L"dut",L"nl"},{L"nld",L"nl"},{L"pol",L"pl"},{L"tur",L"tr"},{L"swe",L"sv"},{L"nor",L"nb"},{L"dan",L"da"},{L"fin",L"fi"},{L"hin",L"hi"},{L"cze",L"cs"},{L"ces",L"cs"},{L"gre",L"el"},{L"ell",L"el"},{L"heb",L"he"},{L"tha",L"th"},{L"vie",L"vi"},{L"ukr",L"uk"},{L"hun",L"hu"},{L"rum",L"ro"},{L"ron",L"ro"},{L"ind",L"id"} };
        if (code.empty() || code == L"und") return L"";
        std::wstring tag = code;
        for (const auto& pair : three) if (tag == pair[0]) tag = pair[1];
        wchar_t full[128] = L"";
        if (IsValidLocaleName(tag.c_str()) && GetLocaleInfoEx(tag.c_str(), LOCALE_SNATIVEDISPLAYNAME, full, ARRAYSIZE(full)) > 1) return full;
        return code.substr(0, 16);
    }
}

#ifdef KOS_VIDEO_EXPORTS
namespace
{
    std::wstring Dump(const std::vector<KosVideo::Subtitles::Embedded>& tracks)
    {
        std::wstring all;
        for (const auto& t : tracks)
        {
            all += L"#" + std::to_wstring(t.Number) + L"|" + t.Language + L"|" + t.Title + L"|" + (t.Default ? L"1" : L"0") + L"|" + std::to_wstring(static_cast<int>(t.Why)) + L"\n";
            for (const auto& cue : t.Cues)
            {
                std::wstring text = cue.Text, italic, bold;
                std::replace(text.begin(), text.end(), L'\n', L'\x00B6');
                for (const auto& run : cue.Runs) (run.Italic ? italic : bold) += std::to_wstring(run.Start) + L"+" + std::to_wstring(run.Length) + L",";
                all += std::to_wstring(cue.From) + L"-" + std::to_wstring(cue.To) + L"|" + text + L"|" + italic + L"|" + bold + L"\n";
            }
        }
        return all;
    }
}

int KosVideoSubtitleEmbedded(const wchar_t* path, wchar_t* out, int outLength)
{
    using namespace KosVideo::Subtitles;
    // the batches joined as the window joins them must be the result
    std::vector<Embedded> given;
    const auto read = ReadEmbedded(path, [&](const std::vector<Embedded>& fresh)
    {
        for (size_t i = 0; i < fresh.size(); i++)
        {
            if (i >= given.size()) given.push_back(fresh[i]);
            else Merge(given[i].Cues, std::vector<Cue>(fresh[i].Cues), fresh[i].More);
        }
        return true;
    }, 0);
    const std::wstring all = Dump(read);
    if (Dump(given) != all) return -2;
    if (!out || all.size() > static_cast<size_t>(outLength)) return -1;
    std::copy(all.begin(), all.end(), out);
    return static_cast<int>(all.size());
}

int KosVideoSubtitleBatches(const wchar_t* path, int stopAfter)
{
    int calls = 0;
    try
    {
        KosVideo::Subtitles::ReadEmbedded(path, [&](const std::vector<KosVideo::Subtitles::Embedded>&)
        {
            calls++;
            if (stopAfter < 0) throw std::bad_alloc();
            return calls != stopAfter;
        }, 0);
    }
    catch (const std::bad_alloc&) { return -3; }
    return calls;
}

int KosVideoSubtitleOrder(const wchar_t* path, const wchar_t* tag, wchar_t* out, int outLength)
{
    const auto read = KosVideo::Subtitles::ReadEmbedded(path);
    std::wstring all;
    for (const auto* t : KosVideo::Subtitles::Order(read, tag)) all += (all.empty() ? L"" : L",") + std::to_wstring(t->Number);
    if (!out || all.size() > static_cast<size_t>(outLength)) return -1;
    std::copy(all.begin(), all.end(), out);
    return static_cast<int>(all.size());
}
#endif
