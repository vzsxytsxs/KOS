// KOS Video's logic without the engine or the window (see VideoCore.h). The file is untrusted: nothing here trusts a size, a count
// or an offset it read from the file before comparing it with the bytes that are really there.
#define NOMINMAX
#include "VideoCore.h"
#include <windows.h>
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <limits>
#include <new>

namespace KosVideo
{
    namespace
    {
        constexpr uint32_t CC(char a, char b, char c, char d)
        {
            return (uint32_t(uint8_t(a)) << 24) | (uint32_t(uint8_t(b)) << 16) | (uint32_t(uint8_t(c)) << 8) | uint32_t(uint8_t(d));
        }
        constexpr char Copyright = '\xA9';

        /// Bytes in memory and the file offset they came from. Every read is checked: out of range reads as 0, never as memory
        /// outside the buffer (the callers still check Has first, so a short box is an error and not a silent zero).
        struct View
        {
            const uint8_t* Data = nullptr;
            size_t Size = 0;
            uint64_t At = 0;
            bool Has(size_t at, size_t n) const { return at <= Size && n <= Size - at; }
            uint8_t U8(size_t at) const { return Has(at, 1) ? Data[at] : uint8_t(0); }
            uint16_t U16(size_t at) const { return Has(at, 2) ? uint16_t((Data[at] << 8) | Data[at + 1]) : uint16_t(0); }
            uint32_t U32(size_t at) const
            {
                return Has(at, 4) ? (uint32_t(Data[at]) << 24) | (uint32_t(Data[at + 1]) << 16) | (uint32_t(Data[at + 2]) << 8) | uint32_t(Data[at + 3]) : 0u;
            }
            uint64_t U64(size_t at) const { return Has(at, 8) ? (uint64_t(U32(at)) << 32) | U32(at + 4) : 0ull; }
            View Sub(size_t at, size_t n) const { return Has(at, n) ? View{ Data + at, n, At + at } : View{}; }
            bool AnySet(size_t at, size_t n) const
            {
                if (!Has(at, n)) return false;
                for (size_t i = 0; i < n; i++) if (Data[at + i]) return true;
                return false;
            }
        };

        struct Box
        {
            uint32_t Type = 0;
            /// In the file: where the box starts, its whole size and its header's (8 or 16).
            uint64_t Offset = 0, Size = 0;
            uint32_t Header = 0;
            View Body;
        };

        std::string Printable(const uint8_t* p, size_t n, size_t max = 80)
        {
            std::string s;
            size_t i = 0;
            for (; i < n && s.size() < max; i++)
            {
                const uint8_t c = p[i];
                if (c == 0) break;
                s += (c < 0x20 || c == 0x7F || c == '|') ? ' ' : char(c);
            }
            if (i < n && p[i] != 0)
            {
                // Cut by the limit: never end inside a UTF-8 sequence.
                while (!s.empty() && (uint8_t(s.back()) & 0xC0) == 0x80) s.pop_back();
                if (!s.empty() && uint8_t(s.back()) >= 0xC0) s.pop_back();
            }
            while (!s.empty() && s.back() == ' ') s.pop_back();
            return s;
        }
        std::string Printable(const View& v, size_t at, size_t n) { return v.Has(at, n) ? Printable(v.Data + at, n) : std::string(); }

        std::string CodeText(uint32_t code)
        {
            std::string s;
            for (int shift = 24; shift >= 0; shift -= 8)
            {
                const auto b = uint8_t(code >> shift);
                if (b == uint8_t(Copyright)) s += "\xC2\xA9";
                else s += (b > 0x20 && b < 0x7F && b != '|') ? char(b) : '?';
            }
            return s;
        }

        /// Seconds since 1904-01-01 (the MP4 epoch) as YYYY-MM-DD, empty when out of range.
        std::string DateText(uint64_t seconds)
        {
            if (seconds == 0 || seconds > 255'000'000'000ull) return {};
            // Days since 1970-01-01, then the civil date (Howard Hinnant's algorithm).
            const int64_t z = int64_t(seconds / 86'400) - 24'107 + 719'468;
            const int64_t era = (z >= 0 ? z : z - 146'096) / 146'097;
            const auto doe = uint32_t(z - era * 146'097);
            const uint32_t yoe = (doe - doe / 1460 + doe / 36'524 - doe / 146'096) / 365;
            const uint32_t doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
            const uint32_t mp = (5 * doy + 2) / 153;
            const uint32_t day = doy - (153 * mp + 2) / 5 + 1;
            const uint32_t month = mp < 10 ? mp + 3 : mp - 9;
            const int64_t year = int64_t(yoe) + era * 400 + (month <= 2 ? 1 : 0);
            char text[32];
            sprintf_s(text, "%04lld-%02u-%02u", static_cast<long long>(year), month, day);
            return text;
        }

        Mark ByCode(uint32_t t)
        {
            switch (t)
            {
            case CC(Copyright, 'n', 'a', 'm'): case CC('t', 'i', 't', 'l'):
                return Mark::Title;
            case CC(Copyright, 'A', 'R', 'T'): case CC('a', 'A', 'R', 'T'): case CC(Copyright, 'w', 'r', 't'): case CC(Copyright, 'a', 'u', 't'):
            case CC('a', 'u', 't', 'h'): case CC('p', 'e', 'r', 'f'): case CC(Copyright, 'd', 'i', 'r'): case CC(Copyright, 'p', 'r', 'd'):
                return Mark::Author;
            case CC(Copyright, 'c', 'm', 't'): case CC('d', 'e', 's', 'c'): case CC('l', 'd', 'e', 's'): case CC('d', 's', 'c', 'p'):
            case CC(Copyright, 'd', 'e', 's'): case CC(Copyright, 'i', 'n', 'f'):
                return Mark::Comment;
            case CC(Copyright, 'x', 'y', 'z'): case CC('l', 'o', 'c', 'i'):
                return Mark::Location;
            case CC(Copyright, 'm', 'a', 'k'): return Mark::Make;
            case CC(Copyright, 'm', 'o', 'd'): return Mark::Model;
            case CC(Copyright, 't', 'o', 'o'): case CC(Copyright, 's', 'w', 'r'): case CC(Copyright, 'e', 'n', 'c'):
                return Mark::Software;
            case CC(Copyright, 'd', 'a', 'y'): case CC('y', 'r', 'r', 'c'):
                return Mark::Date;
            case CC('c', 'o', 'v', 'r'): return Mark::Cover;
            case CC('c', 'h', 'p', 'l'): return Mark::Chapters;
            case CC('X', 'M', 'P', '_'): return Mark::Xmp;
            default: return Mark::Other;
            }
        }

        /// A QuickTime key name ("com.apple.quicktime.location.ISO6709").
        Mark ByKey(std::string key)
        {
            for (auto& c : key) if (c >= 'A' && c <= 'Z') c = char(c - 'A' + 'a');
            auto has = [&](const char* part) { return key.find(part) != std::string::npos; };
            if (has("location") || has("gps")) return Mark::Location;
            if (has("make")) return Mark::Make;
            if (has("model")) return Mark::Model;
            if (has("software") || has("encoder")) return Mark::Software;
            if (has("date") || has("year") || has("creation")) return Mark::Date;
            if (has("title")) return Mark::Title;
            if (has("artist") || has("author") || has("director") || has("producer")) return Mark::Author;
            if (has("comment") || has("description")) return Mark::Comment;
            if (has("artwork")) return Mark::Cover;
            return Mark::Other;
        }

        constexpr size_t MaxFindings = 200;
        const uint8_t XmpId[16] = { 0xBE, 0x7A, 0xCF, 0xCB, 0x97, 0xA9, 0x42, 0xE8, 0x9C, 0x71, 0x99, 0x94, 0x91, 0xE3, 0xAF, 0xAC };

        struct Reference { uint32_t Type = 0; Box Self; std::vector<uint32_t> Ids; };
        struct TrackBoxes { Box Trak, Tref; std::vector<Reference> References; };

        struct Reader
        {
            const Source& File;
            Movie& M;
            Problem Error = Problem::None;
            uint32_t Boxes = 0;
            int Depth = 0;
            bool MovieHeader = false;
            /// Parallel to M.Tracks.
            std::vector<TrackBoxes> Extra;
            /// 'mdat' payloads: a removed track's data is only zeroed inside one.
            std::vector<Range> Data;
            /// Samples read so far, all tracks together.
            uint64_t Samples = 0;
            // One finding each, however many boxes carry them.
            uint64_t Created = 0;
            bool Dates = false, Leftover = false;
            std::string Names, Encoders;

            bool Fail(Problem p) { if (Error == Problem::None) Error = p; return false; }
            bool Count() { return ++Boxes <= MaxBoxes || Fail(Problem::TooManyBoxes); }
            void Find(Mark kind, std::string name, std::string value = {}, bool removable = true)
            {
                if (M.Findings.size() < MaxFindings) M.Findings.push_back({ kind, std::move(name), std::move(value), removable });
            }
            void Zero(uint64_t offset, uint64_t size) { if (size) M.Patches.push_back({ offset, size, 0 }); }
            void Free(const Box& b) { M.Patches.push_back({ b.Offset, b.Size, b.Header }); }
            static void Join(std::string& list, const std::string& one)
            {
                if (one.empty() || list.size() > 80 || (", " + list + ", ").find(", " + one + ", ") != std::string::npos) return;
                if (!list.empty()) list += ", ";
                list += one;
            }
        };

        /// Entering a container. The descent is fixed by the format (movie, track, media, tables; user data, its list, an item),
        /// so the limit is far from reached by a well-formed file; it is here so a change to the readers can't make it unbounded.
        struct Down
        {
            Reader& R;
            bool Ok;
            explicit Down(Reader& r) : R(r), Ok(++r.Depth <= MaxDepth || r.Fail(Problem::TooDeep)) {}
            ~Down() { R.Depth--; }
            Down(const Down&) = delete;
            Down& operator=(const Down&) = delete;
        };

        /// The next box of a container in memory. False at the end or on an error (r.Error). strict: the container must be made of
        /// boxes to its last byte (the movie's structure). Not strict (metadata, which is only listed and then wiped whole): a
        /// zero size or leftover bytes end the list, as some writers leave them.
        bool Next(Reader& r, const View& in, size_t& at, Box& box, bool strict)
        {
            if (at == in.Size) return false;
            if (!in.Has(at, 8)) return strict ? r.Fail(Problem::BadBox) : false;
            uint64_t size = in.U32(at);
            uint32_t header = 8;
            if (size == 1)
            {
                if (!in.Has(at, 16)) return strict ? r.Fail(Problem::BadBox) : false;
                size = in.U64(at + 8);
                header = 16;
            }
            if (size < header || size > in.Size - at) return strict ? r.Fail(Problem::BadBox) : false;
            if (!r.Count()) return false;
            box.Type = in.U32(at + 4);
            box.Offset = in.At + at;
            box.Size = size;
            box.Header = header;
            box.Body = in.Sub(at + header, static_cast<size_t>(size - header));
            at += static_cast<size_t>(size);
            return true;
        }

        // ---- Metadata (listed for the panel; the cleaner wipes the whole container whatever is listed) ----

        void ListItems(Reader& r, const View& list, const std::vector<std::string>& keys)
        {
            Down down(r);
            if (!down.Ok) return;
            size_t at = 0;
            Box item;
            while (Next(r, list, at, item, false))
            {
                Mark kind;
                std::string name;
                if (!keys.empty() && item.Type >= 1 && item.Type <= keys.size()) { name = keys[item.Type - 1]; kind = ByKey(name); }
                else { name = CodeText(item.Type); kind = ByCode(item.Type); }
                std::string value;
                size_t inner = 0;
                Box data;
                while (Next(r, item.Body, inner, data, false))
                    if (data.Type == CC('d', 'a', 't', 'a') && data.Body.Has(0, 8))
                    {
                        // Type 1 is UTF-8 text; a cover or a number has no preview.
                        if (data.Body.U32(0) == 1) value = Printable(data.Body, 8, data.Body.Size - 8);
                        break;
                    }
                r.Find(kind, name, value);
            }
        }

        void ListMeta(Reader& r, const View& body)
        {
            Down down(r);
            if (!down.Ok) return;
            // ISO: a version and flags come first. QuickTime: the boxes start right away.
            const size_t skip = body.Has(0, 4) && body.U32(0) == 0 ? 4 : 0;
            const View in = body.Sub(skip, body.Size - skip);
            std::vector<std::string> keys;
            size_t at = 0;
            Box b;
            while (Next(r, in, at, b, false))
                if (b.Type == CC('k', 'e', 'y', 's') && b.Body.Has(0, 8))
                {
                    size_t k = 8;
                    // Bounded by the bytes there, whatever the count says.
                    while (b.Body.Has(k, 8) && keys.size() < 1024)
                    {
                        const uint32_t size = b.Body.U32(k);
                        if (size < 8 || !b.Body.Has(k, size)) break;
                        keys.push_back(Printable(b.Body, k + 8, size - 8));
                        k += size;
                    }
                }
            at = 0;
            while (Next(r, in, at, b, false))
            {
                if (b.Type == CC('i', 'l', 's', 't')) ListItems(r, b.Body, keys);
                else if (b.Type == CC('x', 'm', 'l', ' ') || b.Type == CC('X', 'M', 'P', '_')) r.Find(Mark::Xmp, CodeText(b.Type));
            }
        }

        void ListUserData(Reader& r, const View& body)
        {
            Down down(r);
            if (!down.Ok) return;
            size_t at = 0;
            Box b;
            while (Next(r, body, at, b, false))
            {
                if (b.Type == CC('m', 'e', 't', 'a')) { ListMeta(r, b.Body); continue; }
                if (b.Type == CC('f', 'r', 'e', 'e') || b.Body.Size == 0) continue;
                std::string value;
                // QuickTime text: a length, a language, the text. 3GPP text: a version, a language, the text.
                if (uint8_t(b.Type >> 24) == uint8_t(Copyright)) value = Printable(b.Body, 4, std::min<size_t>(b.Body.U16(0), b.Body.Size >= 4 ? b.Body.Size - 4 : 0));
                else if (ByCode(b.Type) != Mark::Other && b.Type != CC('l', 'o', 'c', 'i') && b.Type != CC('c', 'h', 'p', 'l') && b.Type != CC('X', 'M', 'P', '_') && b.Body.Size > 6)
                    value = Printable(b.Body, 6, b.Body.Size - 6);
                r.Find(ByCode(b.Type), CodeText(b.Type), value);
            }
        }

        /// A box that only carries metadata, at the movie's or a track's level: listed, and the cleaner turns it into unused space.
        bool Metadata(Reader& r, const Box& b)
        {
            if (b.Type == CC('u', 'd', 't', 'a')) ListUserData(r, b.Body);
            else if (b.Type == CC('m', 'e', 't', 'a')) ListMeta(r, b.Body);
            else if (b.Type == CC('u', 'u', 'i', 'd'))
            {
                const bool xmp = b.Body.Has(0, 16) && memcmp(b.Body.Data, XmpId, 16) == 0;
                r.Find(xmp ? Mark::Xmp : Mark::Other, "uuid");
            }
            else if (b.Type == CC('f', 'r', 'e', 'e') || b.Type == CC('s', 'k', 'i', 'p'))
            {
                if (b.Body.AnySet(0, b.Body.Size)) { r.Leftover = true; r.Zero(b.Body.At, b.Body.Size); }
                return true;
            }
            else return false;
            r.Free(b);
            return r.Error == Problem::None;
        }

        /// Creation and modification times of a movie, track or media header.
        bool Times(Reader& r, const Box& b)
        {
            const size_t n = b.Body.U8(0) == 1 ? 16 : 8;
            if (b.Body.U8(0) > 1 || !b.Body.Has(0, 4 + n)) return r.Fail(Problem::BadBox);
            if (!b.Body.AnySet(4, n)) return true;
            r.Dates = true;
            if (!r.Created) r.Created = n == 16 ? b.Body.U64(4) : b.Body.U32(4);
            r.Zero(b.Body.At + 4, n);
            return true;
        }

        /// A handler box: its type, and its name (with the maker's code QuickTime puts before it) for the cleaner.
        bool Handler(Reader& r, const Box& b, uint32_t* type)
        {
            if (!b.Body.Has(0, 12)) return r.Fail(Problem::BadBox);
            if (type) *type = b.Body.U32(8);
            if (b.Body.AnySet(12, b.Body.Size - 12))
            {
                if (b.Body.Size > 24)
                {
                    // A C string, or a Pascal one (QuickTime): skip its length byte.
                    const size_t skip = b.Body.U8(24) < 0x20 && b.Body.U8(24) != 0 ? 1 : 0;
                    Reader::Join(r.Names, Printable(b.Body, 24 + skip, b.Body.Size - 24 - skip));
                }
                if (r.Names.empty()) r.Names = "?";
                r.Zero(b.Body.At + 12, b.Body.Size - 12);
            }
            return true;
        }

        TrackKind KindOf(uint32_t handler)
        {
            switch (handler)
            {
            case CC('v', 'i', 'd', 'e'): return TrackKind::Video;
            case CC('s', 'o', 'u', 'n'): return TrackKind::Audio;
            case CC('s', 'b', 't', 'l'): case CC('s', 'u', 'b', 't'): case CC('t', 'e', 'x', 't'): case CC('c', 'l', 'c', 'p'): case CC('s', 'u', 'b', 'p'):
                return TrackKind::Subtitle;
            default: return TrackKind::Data;
            }
        }

        /// The sample descriptions: the codec, the picture or sound format, and the encoder's name and vendor for the cleaner.
        bool Descriptions(Reader& r, Track& t, const Box& stsd)
        {
            const View& b = stsd.Body;
            if (!b.Has(0, 8)) return r.Fail(Problem::BadTable);
            const uint32_t count = b.U32(4);
            size_t at = 8;
            // Bounded by the bytes there: an entry is at least 16 bytes.
            for (uint32_t i = 0; i < count; i++)
            {
                if (!b.Has(at, 16)) return r.Fail(Problem::BadTable);
                const uint32_t size = b.U32(at), format = b.U32(at + 4);
                if (size < 16 || !b.Has(at, size)) return r.Fail(Problem::BadTable);
                if (format == CC('e', 'n', 'c', 'v') || format == CC('e', 'n', 'c', 'a')) return r.Fail(Problem::Unsupported);
                if (i == 0) t.Codec = format;
                if ((t.Kind == TrackKind::Video || t.Kind == TrackKind::Audio) && size >= 24 && b.AnySet(at + 20, 4))
                {
                    Reader::Join(r.Encoders, Printable(b, at + 20, 4));
                    r.Zero(b.At + at + 20, 4);
                }
                if (t.Kind == TrackKind::Video && size >= 86)
                {
                    if (i == 0) { t.Width = b.U16(at + 32); t.Height = b.U16(at + 34); }
                    if (b.AnySet(at + 50, 32))
                    {
                        // A Pascal string in 32 bytes.
                        Reader::Join(r.Encoders, Printable(b, at + 51, std::min<size_t>(b.U8(at + 50), 31)));
                        r.Zero(b.At + at + 50, 32);
                    }
                    if (i == 0)
                    {
                        size_t inner = 0;
                        Box c;
                        const View rest = b.Sub(at + 86, size - 86);
                        while (Next(r, rest, inner, c, false))
                        {
                            if (c.Type == CC('a', 'v', 'c', 'C') && c.Body.Has(0, 5)) t.NalLength = uint8_t((c.Body.U8(4) & 3) + 1);
                            if (c.Type == CC('h', 'v', 'c', 'C') && c.Body.Has(0, 22)) t.NalLength = uint8_t((c.Body.U8(21) & 3) + 1);
                        }
                        if (r.Error != Problem::None) return false;
                    }
                }
                if (t.Kind == TrackKind::Audio && size >= 36 && i == 0) { t.Channels = b.U16(at + 24); t.SampleRate = b.U32(at + 32) >> 16; }
                at += size;
            }
            return true;
        }

        /// The sample tables. Each table's count is compared with the table's own bytes before it is read, and the tables with
        /// each other; every chunk must be inside the file.
        bool Tables(Reader& r, Track& t, const Box& stbl)
        {
            Down down(r);
            if (!down.Ok) return false;
            Box stsd, stts, ctts, stss, stsc, stsz, stz2, stco, co64, b;
            size_t at = 0;
            while (Next(r, stbl.Body, at, b, true))
                switch (b.Type)
                {
                case CC('s', 't', 's', 'd'): stsd = b; break;
                case CC('s', 't', 't', 's'): stts = b; break;
                case CC('c', 't', 't', 's'): ctts = b; break;
                case CC('s', 't', 's', 's'): stss = b; break;
                case CC('s', 't', 's', 'c'): stsc = b; break;
                case CC('s', 't', 's', 'z'): stsz = b; break;
                case CC('s', 't', 'z', '2'): stz2 = b; break;
                case CC('s', 't', 'c', 'o'): stco = b; break;
                case CC('c', 'o', '6', '4'): co64 = b; break;
                default: break;
                }
            if (r.Error != Problem::None) return false;
            if (!stsd.Type || !Descriptions(r, t, stsd)) return r.Fail(Problem::BadTable);

            // Sample sizes: one size for all, a table of 32-bit sizes, or a compact table of 4, 8 or 16 bits.
            uint32_t n = 0, uniform = 0, field = 32;
            View sizes;
            if (stsz.Type)
            {
                if (!stsz.Body.Has(0, 12)) return r.Fail(Problem::BadTable);
                uniform = stsz.Body.U32(4);
                n = stsz.Body.U32(8);
                if (!uniform)
                {
                    if (uint64_t(n) * 4 > stsz.Body.Size - 12) return r.Fail(Problem::BadTable);
                    sizes = stsz.Body.Sub(12, size_t(n) * 4);
                }
            }
            else if (stz2.Type)
            {
                if (!stz2.Body.Has(0, 12)) return r.Fail(Problem::BadTable);
                field = stz2.Body.U8(7);
                n = stz2.Body.U32(8);
                if (field != 4 && field != 8 && field != 16) return r.Fail(Problem::BadTable);
                const uint64_t bytes = (uint64_t(n) * field + 7) / 8;
                if (bytes > stz2.Body.Size - 12) return r.Fail(Problem::BadTable);
                sizes = stz2.Body.Sub(12, static_cast<size_t>(bytes));
            }
            else return r.Fail(Problem::BadTable);
            if (n > MaxSamples) return r.Fail(Problem::TooBig);
            if (n > MaxAllSamples - r.Samples) return r.Fail(Problem::TooBig);
            r.Samples += n;
            auto sizeOf = [&](uint32_t i) -> uint32_t {
                if (uniform) return uniform;
                switch (field)
                {
                case 32: return sizes.U32(size_t(i) * 4);
                case 16: return sizes.U16(size_t(i) * 2);
                case 8: return sizes.U8(i);
                default: return (i & 1) ? sizes.U8(i / 2) & 15u : sizes.U8(i / 2) >> 4;
                }
            };

            // Durations: runs of (count, duration). The runs must add up to the number of samples.
            if (!stts.Type || !stts.Body.Has(0, 8)) return r.Fail(Problem::BadTable);
            const bool video = t.Kind == TrackKind::Video, text = t.Kind == TrackKind::Subtitle;
            {
                const uint32_t runs = stts.Body.U32(4);
                if (uint64_t(runs) * 8 > stts.Body.Size - 8) return r.Fail(Problem::BadTable);
                if (video || text) { t.Pts.reserve(n); t.Durations.reserve(n); }
                uint32_t total = 0;
                uint64_t ticks = 0;
                int64_t dts = 0;
                for (uint32_t e = 0; e < runs; e++)
                {
                    const uint32_t count = stts.Body.U32(8 + size_t(e) * 8), duration = stts.Body.U32(12 + size_t(e) * 8);
                    if (count > n - total) return r.Fail(Problem::BadTable);
                    total += count;
                    ticks += uint64_t(count) * duration;
                    if (video || text)
                        for (uint32_t k = 0; k < count; k++) { t.Pts.push_back(dts); t.Durations.push_back(duration); dts += duration; }
                }
                if (total != n) return r.Fail(Problem::BadTable);
                t.Samples = n;
                t.Duration = ticks;
            }

            // Composition offsets (video): when a frame is shown, relative to when it is decoded.
            if (video && ctts.Type)
            {
                if (!ctts.Body.Has(0, 8)) return r.Fail(Problem::BadTable);
                const uint32_t runs = ctts.Body.U32(4);
                if (uint64_t(runs) * 8 > ctts.Body.Size - 8) return r.Fail(Problem::BadTable);
                uint32_t i = 0;
                for (uint32_t e = 0; e < runs; e++)
                {
                    const uint32_t count = ctts.Body.U32(8 + size_t(e) * 8);
                    // Signed in practice, whatever the version says.
                    const auto offset = static_cast<int32_t>(ctts.Body.U32(12 + size_t(e) * 8));
                    if (count > n - i) return r.Fail(Problem::BadTable);
                    for (uint32_t k = 0; k < count; k++) t.Pts[i++] += offset;
                }
            }
            if (video)
                for (uint32_t i = 1; i < n; i++) if (t.Pts[i] < t.Pts[i - 1]) { t.Reordered = true; break; }

            // Key frames: absent means every sample is one.
            if (stss.Type)
            {
                if (!stss.Body.Has(0, 8)) return r.Fail(Problem::BadTable);
                const uint32_t count = stss.Body.U32(4);
                if (uint64_t(count) * 4 > stss.Body.Size - 8) return r.Fail(Problem::BadTable);
                if (video) t.Key.assign(n, 0);
                for (uint32_t e = 0; e < count; e++)
                {
                    const uint32_t sample = stss.Body.U32(8 + size_t(e) * 4);
                    if (sample < 1 || sample > n) return r.Fail(Problem::BadTable);
                    if (!video) t.Keys++;
                    else if (!t.Key[sample - 1]) { t.Key[sample - 1] = 1; t.Keys++; }
                }
            }
            else
            {
                if (video) t.Key.assign(n, 1);
                t.Keys = n;
            }

            // Chunks: where the samples are. Each chunk holds at least one sample, so there are never more chunks than samples.
            if (n == 0) return true;
            const bool wide = !stco.Type;
            const Box& offsets = wide ? co64 : stco;
            if (!offsets.Type || !stsc.Type || !offsets.Body.Has(0, 8) || !stsc.Body.Has(0, 8)) return r.Fail(Problem::BadTable);
            const uint32_t chunks = offsets.Body.U32(4), runs = stsc.Body.U32(4);
            if (uint64_t(chunks) * (wide ? 8 : 4) > offsets.Body.Size - 8 || chunks > n) return r.Fail(Problem::BadTable);
            if (runs == 0 || uint64_t(runs) * 12 > stsc.Body.Size - 8 || stsc.Body.U32(8) != 1) return r.Fail(Problem::BadTable);
            t.Chunks.reserve(chunks);
            uint32_t sample = 0, run = 0;
            for (uint32_t c = 0; c < chunks; c++)
            {
                // The run this chunk belongs to: the last one whose first chunk is not after it. run only moves forward.
                while (run + 1 < runs && stsc.Body.U32(8 + size_t(run + 1) * 12) <= c + 1) run++;
                const uint32_t per = stsc.Body.U32(8 + size_t(run) * 12 + 4);
                if (per == 0 || per > n - sample) return r.Fail(Problem::BadTable);
                uint64_t bytes = 0;
                const uint64_t start = wide ? offsets.Body.U64(8 + size_t(c) * 8) : offsets.Body.U32(8 + size_t(c) * 4);
                for (uint32_t k = 0; k < per; k++)
                {
                    const uint32_t size = sizeOf(sample + k);
                    if (text && start <= r.File.Size && bytes + size <= r.File.Size - start) t.SampleRanges.push_back({ start + bytes, size });
                    bytes += size;
                }
                const uint64_t offset = wide ? offsets.Body.U64(8 + size_t(c) * 8) : offsets.Body.U32(8 + size_t(c) * 4);
                if (offset > r.File.Size || bytes > r.File.Size - offset) return r.Fail(Problem::OutOfFile);
                if (c == 0) t.FirstSample = { offset, sizeOf(0) };
                t.Chunks.push_back({ offset, bytes });
                sample += per;
            }
            if (sample != n) return r.Fail(Problem::BadTable);
            return true;
        }

        bool Media(Reader& r, Track& t, const Box& mdia)
        {
            Down down(r);
            if (!down.Ok) return false;
            // The handler says what the track is, and the tables are read knowing it: collect first.
            Box mdhd, hdlr, minf, b;
            size_t at = 0;
            while (Next(r, mdia.Body, at, b, true))
            {
                if (b.Type == CC('m', 'd', 'h', 'd')) mdhd = b;
                else if (b.Type == CC('h', 'd', 'l', 'r')) hdlr = b;
                else if (b.Type == CC('m', 'i', 'n', 'f')) minf = b;
                else if (!Metadata(r, b) && r.Error != Problem::None) return false;
            }
            if (r.Error != Problem::None) return false;
            if (!mdhd.Type || !hdlr.Type || !minf.Type) return r.Fail(Problem::BadBox);
            if (!Times(r, mdhd)) return false;
            const bool wide = mdhd.Body.U8(0) == 1;
            if (!mdhd.Body.Has(0, wide ? 32 : 20)) return r.Fail(Problem::BadBox);
            t.Timescale = mdhd.Body.U32(wide ? 20 : 12);
            if (mdhd.Body.Has(wide ? 32 : 20, 2)) t.Language = static_cast<uint16_t>(mdhd.Body.U16(wide ? 32 : 20) & 0x7FFF);
            if (t.Timescale == 0) return r.Fail(Problem::BadTable);
            if (!Handler(r, hdlr, &t.Handler)) return false;
            t.Kind = KindOf(t.Handler);

            Down inner(r);
            if (!inner.Ok) return false;
            Box stbl;
            at = 0;
            while (Next(r, minf.Body, at, b, true))
            {
                if (b.Type == CC('s', 't', 'b', 'l')) stbl = b;
                else if (b.Type == CC('h', 'd', 'l', 'r')) { if (!Handler(r, b, nullptr)) return false; }
                else if (!Metadata(r, b) && r.Error != Problem::None) return false;
            }
            if (r.Error != Problem::None) return false;
            // shortcut: other boxes inside the media (sample groups, the data reference) are not looked into; add them here if a
            // writer is found that hides marks there.
            return stbl.Type ? Tables(r, t, stbl) : r.Fail(Problem::BadBox);
        }

        bool TrackBox(Reader& r, const Box& trak)
        {
            Down down(r);
            if (!down.Ok) return false;
            if (r.M.Tracks.size() >= MaxTracks) return r.Fail(Problem::TooBig);
            Track t;
            TrackBoxes extra;
            extra.Trak = trak;
            bool header = false, media = false;
            size_t at = 0;
            Box b;
            while (Next(r, trak.Body, at, b, true))
                switch (b.Type)
                {
                case CC('t', 'k', 'h', 'd'):
                {
                    if (header || !Times(r, b)) return r.Fail(Problem::BadBox);
                    header = true;
                    const bool wide = b.Body.U8(0) == 1;
                    if (!b.Body.Has(0, wide ? 24 : 16)) return r.Fail(Problem::BadBox);
                    t.Id = b.Body.U32(wide ? 20 : 12);
                    break;
                }
                case CC('m', 'd', 'i', 'a'):
                    if (media || !Media(r, t, b)) return r.Fail(Problem::BadBox);
                    media = true;
                    break;
                case CC('t', 'r', 'e', 'f'):
                {
                    extra.Tref = b;
                    size_t inner = 0;
                    Box ref;
                    while (Next(r, b.Body, inner, ref, true))
                    {
                        if (extra.References.size() == MaxReferences) return r.Fail(Problem::TooBig);
                        Reference reference;
                        reference.Type = ref.Type;
                        reference.Self = ref;
                        // More tracks than a file can have: a lie (cut short, a reference to a kept track could be dropped).
                        for (size_t i = 0; ref.Body.Has(i, 4); i += 4)
                        {
                            if (reference.Ids.size() == MaxTracks) return r.Fail(Problem::TooBig);
                            reference.Ids.push_back(ref.Body.U32(i));
                        }
                        extra.References.push_back(std::move(reference));
                    }
                    break;
                }
                // Known and not metadata: edits, and QuickTime's display settings.
                case CC('e', 'd', 't', 's'): case CC('l', 'o', 'a', 'd'): case CC('t', 'a', 'p', 't'): case CC('c', 'l', 'i', 'p'): case CC('m', 'a', 't', 't'):
                case CC('i', 'm', 'a', 'p'): case CC('k', 'm', 'a', 't'): case CC('t', 's', 'e', 'l'): case CC('t', 'x', 'a', 's'):
                    break;
                default:
                    // Not known: reported and left where it is (it is never claimed as removed).
                    if (!Metadata(r, b)) r.Find(Mark::Other, CodeText(b.Type), {}, false);
                    break;
                }
            if (r.Error != Problem::None) return false;
            if (!header || !media) return r.Fail(Problem::BadBox);
            r.M.Tracks.push_back(std::move(t));
            r.Extra.push_back(std::move(extra));
            return true;
        }

        bool MovieBox(Reader& r, const View& moov)
        {
            Down down(r);
            if (!down.Ok) return false;
            size_t at = 0;
            Box b;
            while (Next(r, moov, at, b, true))
                switch (b.Type)
                {
                case CC('m', 'v', 'h', 'd'):
                {
                    if (r.MovieHeader || !Times(r, b)) return r.Fail(Problem::BadBox);
                    r.MovieHeader = true;
                    const bool wide = b.Body.U8(0) == 1;
                    if (!b.Body.Has(0, wide ? 32 : 20)) return r.Fail(Problem::BadBox);
                    const uint32_t timescale = b.Body.U32(wide ? 20 : 12);
                    const uint64_t duration = wide ? b.Body.U64(24) : b.Body.U32(16);
                    // All ones: unknown.
                    if (timescale && duration < (wide ? uint64_t(INT64_MAX) : 0xFFFFFFFFull)) r.M.Duration = ToHns(int64_t(duration), timescale);
                    break;
                }
                case CC('t', 'r', 'a', 'k'): if (!TrackBox(r, b)) return false; break;
                case CC('m', 'v', 'e', 'x'): return r.Fail(Problem::Fragmented);
                case CC('c', 'm', 'o', 'v'): case CC('r', 'm', 'r', 'a'): return r.Fail(Problem::Unsupported);
                case CC('i', 'o', 'd', 's'): break;
                default:
                    if (!Metadata(r, b)) r.Find(Mark::Other, CodeText(b.Type), {}, false);
                    break;
                }
            if (r.Error != Problem::None) return false;
            return r.MovieHeader || r.Fail(Problem::BadBox);
        }

        // ---- After the boxes: what the tracks are, what goes, what an encoder left inside the video ----

        bool Read(const Source& file, uint64_t offset, void* buffer, size_t bytes)
        {
            return offset <= file.Size && bytes <= file.Size - offset && file.Read && file.Read(offset, buffer, bytes);
        }

        /// Whether any of a track's chunks shares bytes with `kept` (sorted by offset, with the furthest end so far), or isn't
        /// wholly inside the file's media data.
        bool Shared(const Track& t, const std::vector<Range>& kept, const std::vector<uint64_t>& reach, const std::vector<Range>& data)
        {
            for (const auto& c : t.Chunks)
            {
                if (c.Size == 0) continue;
                // The media data boxes are the file's own top-level boxes, in file order and apart: the one that can hold the
                // chunk is the last that starts at or before it (found by halving: a file can have a hundred thousand of them).
                const auto after = std::upper_bound(data.begin(), data.end(), c.Offset, [](uint64_t at, const Range& d) { return at < d.Offset; });
                if (after == data.begin()) return true;
                const Range& d = *(after - 1);
                if (c.Offset - d.Offset > d.Size || c.Size > d.Size - (c.Offset - d.Offset)) return true;
                // Kept ranges that start before this chunk ends: does any of them reach past its start?
                const auto count = static_cast<size_t>(std::lower_bound(kept.begin(), kept.end(), c.Offset + c.Size,
                    [](const Range& k, uint64_t end) { return k.Offset < end; }) - kept.begin());
                if (count > 0 && reach[count - 1] > c.Offset) return true;
            }
            return false;
        }

        /// Whether any patch would write over a byte of a video, sound or subtitle track.
        bool PatchesTouchKeptData(const Movie& m)
        {
            std::vector<Range> kept;
            for (const auto& t : m.Tracks)
                if (t.Kind != TrackKind::Chapter && t.Kind != TrackKind::Data)
                    for (const auto& c : t.Chunks) if (c.Size) kept.push_back(c);
            std::sort(kept.begin(), kept.end(), [](const Range& a, const Range& b) { return a.Offset < b.Offset; });
            std::vector<uint64_t> reach(kept.size());
            uint64_t furthest = 0;
            for (size_t i = 0; i < kept.size(); i++) reach[i] = furthest = std::max(furthest, kept[i].Offset + kept[i].Size);
            for (const auto& p : m.Patches)
            {
                // Kept ranges that start before this patch ends: does any of them reach past its start?
                const auto count = static_cast<size_t>(std::lower_bound(kept.begin(), kept.end(), p.Offset + p.Size,
                    [](const Range& k, uint64_t end) { return k.Offset < end; }) - kept.begin());
                if (count > 0 && reach[count - 1] > p.Offset) return true;
            }
            return false;
        }

        void Classify(Reader& r)
        {
            auto& tracks = r.M.Tracks;
            for (const auto& extra : r.Extra)
                for (const auto& reference : extra.References)
                    if (reference.Type == CC('c', 'h', 'a', 'p'))
                        for (auto id : reference.Ids)
                            for (auto& t : tracks) if (t.Id == id) t.Kind = TrackKind::Chapter;

            std::vector<Range> kept;
            for (const auto& t : tracks)
                if (t.Kind != TrackKind::Chapter && t.Kind != TrackKind::Data)
                    for (const auto& c : t.Chunks) if (c.Size) kept.push_back(c);
            std::sort(kept.begin(), kept.end(), [](const Range& a, const Range& b) { return a.Offset < b.Offset; });
            std::vector<uint64_t> reach(kept.size());
            uint64_t furthest = 0;
            for (size_t i = 0; i < kept.size(); i++) reach[i] = furthest = std::max(furthest, kept[i].Offset + kept[i].Size);

            std::vector<uint32_t> gone;
            for (size_t i = 0; i < tracks.size(); i++)
            {
                const auto& t = tracks[i];
                if (t.Kind != TrackKind::Chapter && t.Kind != TrackKind::Data) continue;
                // Its data is zeroed, so it must be its own: bytes it shares with a kept track (or that aren't media data) stay,
                // and the track with them, reported as not removable.
                const bool removable = !Shared(t, kept, reach, r.Data);
                r.Find(t.Kind == TrackKind::Chapter ? Mark::Chapters : Mark::DataTrack, CodeText(t.Handler) + " " + CodeText(t.Codec), {}, removable);
                if (!removable) continue;
                gone.push_back(t.Id);
                r.Free(r.Extra[i].Trak);
                Range run;
                for (const auto& c : t.Chunks)
                {
                    if (run.Size && run.Offset + run.Size == c.Offset) { run.Size += c.Size; continue; }
                    r.Zero(run.Offset, run.Size);
                    run = c;
                }
                r.Zero(run.Offset, run.Size);
            }
            // References to the tracks that go: the whole reference box when nothing else is in it.
            for (size_t i = 0; i < tracks.size(); i++)
            {
                const auto& extra = r.Extra[i];
                if (std::find(gone.begin(), gone.end(), tracks[i].Id) != gone.end()) continue;
                std::vector<const Reference*> dead;
                for (const auto& reference : extra.References)
                    if (!reference.Ids.empty() && std::all_of(reference.Ids.begin(), reference.Ids.end(), [&](uint32_t id) { return std::find(gone.begin(), gone.end(), id) != gone.end(); }))
                        dead.push_back(&reference);
                if (dead.empty()) continue;
                if (dead.size() == extra.References.size()) r.Free(extra.Tref);
                else for (auto reference : dead) r.Free(reference->Self);
            }

            int videos = 0;
            for (size_t i = 0; i < tracks.size(); i++)
            {
                if (tracks[i].Kind != TrackKind::Video) continue;
                if (videos++ == 0) r.M.Video = static_cast<int>(i);
            }
            if (videos == 0) r.M.CutError = Problem::NoVideo;
            else if (videos > 1) r.M.CutError = Problem::ManyVideos;
            else for (const auto& t : tracks) if (t.Kind == TrackKind::Audio && t.Codec == CC('f', 'L', 'a', 'C')) r.M.CutError = Problem::SoundFormat;
        }

        /// Text an encoder wrote inside the first frame (SEI "user data unregistered": 16 bytes of id, then anything).
        void InsideVideo(Reader& r)
        {
            if (r.M.Video < 0) return;
            const auto& t = r.M.Tracks[static_cast<size_t>(r.M.Video)];
            const bool hevc = t.Codec == CC('h', 'v', 'c', '1') || t.Codec == CC('h', 'e', 'v', '1');
            if ((!hevc && t.Codec != CC('a', 'v', 'c', '1') && t.Codec != CC('a', 'v', 'c', '3')) || t.NalLength == 0 || t.FirstSample.Size == 0) return;
            // shortcut: only the first megabyte of the first frame is looked at (where encoders put it); a mark in a later frame
            // is not reported. Scan every key frame if one is found that does that.
            std::vector<uint8_t> frame(static_cast<size_t>(std::min<uint64_t>(t.FirstSample.Size, 1 << 20)));
            if (!Read(r.File, t.FirstSample.Offset, frame.data(), frame.size())) return;
            const size_t n = frame.size(), head = hevc ? 2 : 1;
            size_t at = 0;
            for (int units = 0; units < 256 && n - at >= t.NalLength; units++)
            {
                size_t length = 0;
                for (int i = 0; i < t.NalLength; i++) length = (length << 8) | frame[at++];
                length = std::min(length, n - at);
                const uint8_t* nal = frame.data() + at;
                at += length;
                if (length <= head) continue;
                const int type = hevc ? (nal[0] >> 1) & 0x3F : nal[0] & 0x1F;
                if (hevc ? (type != 39 && type != 40) : type != 6) continue;
                // Messages: a type and a size, each as a run of 255s and a last byte.
                size_t i = head;
                while (i < length)
                {
                    size_t kind = 0, size = 0;
                    while (i < length && nal[i] == 0xFF) { kind += 255; i++; }
                    if (i >= length) break;
                    kind += nal[i++];
                    while (i < length && nal[i] == 0xFF) { size += 255; i++; }
                    if (i >= length) break;
                    size += nal[i++];
                    if (size > length - i) break;
                    if (kind == 5 && size > 16)
                    {
                        r.Find(Mark::InVideo, "SEI", Printable(nal + i + 16, size - 16), false);
                        return;
                    }
                    i += size;
                }
            }
        }

        void Scan(Reader& r)
        {
            const Source& file = r.File;
            Movie& m = r.M;
            std::vector<uint8_t> movie;
            bool found = false, first = true;
            uint64_t offset = 0, movieAt = 0;
            while (offset < file.Size)
            {
                uint8_t head[16]{};
                if (file.Size - offset < 8) { r.Fail(Problem::BadBox); return; }
                if (!Read(file, offset, head, 8)) { r.Fail(Problem::Unreadable); return; }
                const View h{ head, 16, offset };
                uint64_t size = h.U32(0);
                const uint32_t type = h.U32(4);
                uint32_t header = 8;
                if (first)
                {
                    // What a movie file starts with; anything else is another kind of file.
                    if (type != CC('f', 't', 'y', 'p') && type != CC('m', 'o', 'o', 'v') && type != CC('m', 'd', 'a', 't') && type != CC('w', 'i', 'd', 'e')
                        && type != CC('f', 'r', 'e', 'e') && type != CC('s', 'k', 'i', 'p') && type != CC('p', 'n', 'o', 't')) { r.Fail(Problem::NotMp4); return; }
                    first = false;
                }
                if (size == 1)
                {
                    if (file.Size - offset < 16) { r.Fail(Problem::Truncated); return; }
                    if (!Read(file, offset + 8, head + 8, 8)) { r.Fail(Problem::Unreadable); return; }
                    size = h.U64(8);
                    header = 16;
                }
                else if (size == 0) size = file.Size - offset;   // The last box: to the end of the file.
                if (size < header) { r.Fail(Problem::BadBox); return; }
                if (size > file.Size - offset) { r.Fail(Problem::Truncated); return; }
                if (!r.Count()) return;
                Box box;
                box.Type = type;
                box.Offset = offset;
                box.Size = size;
                box.Header = header;
                const uint64_t body = offset + header, bodySize = size - header;
                switch (type)
                {
                case CC('f', 't', 'y', 'p'):
                {
                    uint8_t brand[4]{};
                    if (bodySize >= 4 && !Read(file, body, brand, 4)) { r.Fail(Problem::Unreadable); return; }
                    m.Brand = View{ brand, 4, 0 }.U32(0);
                    break;
                }
                case CC('m', 'o', 'o', 'v'):
                    if (found) { r.Fail(Problem::BadBox); return; }
                    if (bodySize > MaxMovieBytes) { r.Fail(Problem::TooBig); return; }
                    found = true;
                    movie.resize(static_cast<size_t>(bodySize));
                    if (bodySize && !Read(file, body, movie.data(), movie.size())) { r.Fail(Problem::Unreadable); return; }
                    movieAt = body;
                    break;
                case CC('m', 'd', 'a', 't'): r.Data.push_back({ body, bodySize }); break;
                case CC('w', 'i', 'd', 'e'): break;
                case CC('m', 'o', 'o', 'f'): case CC('s', 't', 'y', 'p'): case CC('s', 'i', 'd', 'x'): case CC('m', 'f', 'r', 'a'):
                    r.Fail(Problem::Fragmented);
                    return;
                case CC('f', 'r', 'e', 'e'): case CC('s', 'k', 'i', 'p'):
                {
                    // Unused space with something in it. Past 16 MB it isn't read: it is zeroed anyway.
                    bool set = bodySize > (16u << 20);
                    uint8_t block[4096];
                    for (uint64_t done = 0; !set && done < bodySize;)
                    {
                        const auto step = static_cast<size_t>(std::min<uint64_t>(sizeof block, bodySize - done));
                        if (!Read(file, body + done, block, step)) { r.Fail(Problem::Unreadable); return; }
                        for (size_t i = 0; i < step; i++) if (block[i]) { set = true; break; }
                        done += step;
                    }
                    if (set) { r.Leftover = true; r.Zero(body, bodySize); }
                    break;
                }
                default:
                {
                    // Nothing else at the top of the file is needed to play it: XMP and writers' marks ('uuid'), a top-level
                    // 'meta', previews. Listed, and the cleaner turns it into unused space.
                    uint8_t start[80]{};
                    const auto got = static_cast<size_t>(std::min<uint64_t>(sizeof start, bodySize));
                    if (got && !Read(file, body, start, got)) { r.Fail(Problem::Unreadable); return; }
                    if (type == CC('u', 'u', 'i', 'd') && got >= 16 && memcmp(start, XmpId, 16) == 0) r.Find(Mark::Xmp, "uuid");
                    else if (type == CC('u', 'u', 'i', 'd') && got > 20) r.Find(Mark::Software, "uuid", Printable(start + 20, got - 20));
                    else r.Find(Mark::Other, CodeText(type));
                    r.Free(box);
                    break;
                }
                }
                offset += size;
            }
            if (!found) { r.Fail(Problem::NoMovie); return; }
            // Read only now that the whole file is known to be made of boxes: a download that stopped is "cut short" whether the
            // movie comes before the data or after it.
            if (!MovieBox(r, View{ movie.data(), movie.size(), movieAt })) return;
            Classify(r);
            if (r.Dates) r.Find(Mark::Dates, "mvhd", DateText(r.Created));
            if (!r.Names.empty()) r.Find(Mark::Names, "hdlr", r.Names == "?" ? std::string() : r.Names);
            if (!r.Encoders.empty()) r.Find(Mark::Encoder, "stsd", r.Encoders);
            if (r.Leftover) r.Find(Mark::Leftover, "free");
            InsideVideo(r);
            // The panel's order: by kind, each kind in the order it was found.
            std::stable_sort(m.Findings.begin(), m.Findings.end(), [](const Finding& a, const Finding& b) { return a.Kind < b.Kind; });
            // The cleaner writes only where no kept track has its data. A file that puts video or sound inside what would be
            // removed (a hostile file, or a writer that reuses unused space) is left whole: nothing is listed as removable.
            if (PatchesTouchKeptData(m))
            {
                m.CleanError = Problem::Overlap;
                m.Patches.clear();
                for (auto& f : m.Findings) f.Removable = false;
            }
        }

        // ---- Planning a cut ----

        constexpr int64_t Far = std::numeric_limits<int64_t>::max() / 4;
        int64_t Clamp(int64_t t) { return std::max(-Far, std::min(Far, t)); }
        int64_t Distance(int64_t a, int64_t b) { return a > b ? a - b : b - a; }

        struct Timeline
        {
            const Track& T;
            size_t N;
            /// After[i]: the earliest time shown among the samples stored from i on (ticks).
            std::vector<int64_t> After;
            /// The end of the last frame shown (ticks).
            int64_t End = 0;

            explicit Timeline(const Track& t) : T(t), N(std::min({ t.Pts.size(), t.Durations.size(), t.Key.size() })), After(N + 1)
            {
                int64_t earliest = std::numeric_limits<int64_t>::max();
                After[N] = earliest;
                End = std::numeric_limits<int64_t>::min();
                for (size_t i = N; i-- > 0;)
                {
                    earliest = std::min(earliest, t.Pts[i]);
                    After[i] = earliest;
                    End = std::max(End, t.Pts[i] + t.Durations[i]);
                }
            }
            int64_t H(int64_t ticks) const { return Clamp(ToHns(ticks, T.Timescale)); }

            /// The key frame shown nearest to `time` among the samples stored from `from` on and shown at or after `least`; N when none.
            size_t NearestKey(int64_t time, size_t from, int64_t least) const
            {
                size_t best = N;
                int64_t distance = 0;
                for (size_t i = from; i < N; i++)
                {
                    if (!T.Key[i] || T.Pts[i] < least) continue;
                    const int64_t d = Distance(H(T.Pts[i]), time);
                    if (best == N || d < distance) { best = i; distance = d; }
                }
                return best;
            }

            /// Keep from the sample `first` (a key frame) to the point nearest to `to` where the kept frames need nothing after
            /// it and leave no hole: every frame stored before it is shown before every frame stored after it. Frames stored
            /// after `first` but shown before it belong to the group before (they need frames that are gone): dropped.
            /// mayBeEmpty: ending right at `first` (nothing kept) is also a choice.
            Cut Fast(size_t first, int64_t to, bool mayBeEmpty) const
            {
                Cut c;
                const int64_t start = T.Pts[first];
                c.Start = c.End = H(start);
                c.First = c.Until = static_cast<uint32_t>(first);
                bool any = false;
                int64_t best = 0, shown = std::numeric_limits<int64_t>::min(), end = start;
                uint32_t frames = 0;
                if (mayBeEmpty) { any = true; best = Distance(c.End, to); }
                for (size_t i = first; i < N; i++)
                {
                    if (T.Pts[i] < start) continue;
                    shown = std::max(shown, T.Pts[i]);
                    end = std::max(end, T.Pts[i] + T.Durations[i]);
                    frames++;
                    if (i + 1 < N && shown >= After[i + 1]) continue;
                    const int64_t d = Distance(H(end), to);
                    if (!any || d < best) { any = true; best = d; c.End = H(end); c.Until = static_cast<uint32_t>(i + 1); c.Frames = frames; }
                }
                return c;
            }

            /// The times frames are shown at, in order.
            std::vector<int64_t> Shown() const
            {
                std::vector<int64_t> shown(T.Pts.begin(), T.Pts.begin() + static_cast<ptrdiff_t>(N));
                std::sort(shown.begin(), shown.end());
                return shown;
            }
            /// Index in `shown` (N: the end of the video) nearest to `time`, from `from` on.
            size_t NearestFrame(const std::vector<int64_t>& shown, int64_t time, size_t from) const
            {
                size_t best = N;
                int64_t distance = Distance(H(End), time);
                for (size_t i = N; i-- > from;)
                {
                    const int64_t d = Distance(H(shown[i]), time);
                    if (d <= distance) { best = i; distance = d; }
                }
                return best;
            }
            /// The key frame decoding must start at to show the frame at `ticks`.
            int64_t KeyFor(int64_t ticks) const
            {
                bool any = false;
                int64_t key = N ? After[0] : 0;
                for (size_t i = 0; i < N; i++)
                    if (T.Key[i] && T.Pts[i] <= ticks && (!any || T.Pts[i] > key)) { any = true; key = T.Pts[i]; }
                return H(key);
            }
        };
    }

    const char* Name(Problem p)
    {
        switch (p)
        {
        case Problem::None: return "none";
        case Problem::Unreadable: return "unreadable";
        case Problem::NotMp4: return "not-mp4";
        case Problem::Truncated: return "truncated";
        case Problem::BadBox: return "bad-box";
        case Problem::TooDeep: return "too-deep";
        case Problem::TooManyBoxes: return "too-many-boxes";
        case Problem::TooBig: return "too-big";
        case Problem::NoMovie: return "no-movie";
        case Problem::BadTable: return "bad-table";
        case Problem::OutOfFile: return "out-of-file";
        case Problem::Fragmented: return "fragmented";
        case Problem::Unsupported: return "unsupported";
        case Problem::NoVideo: return "no-video";
        case Problem::ManyVideos: return "many-videos";
        case Problem::SoundFormat: return "sound-format";
        case Problem::Empty: return "empty";
        case Problem::TooShort: return "too-short";
        case Problem::Overlap: return "overlap";
        }
        return "?";
    }

    const char* Name(Mark m)
    {
        switch (m)
        {
        case Mark::Title: return "title";
        case Mark::Author: return "author";
        case Mark::Comment: return "comment";
        case Mark::Location: return "location";
        case Mark::Make: return "make";
        case Mark::Model: return "model";
        case Mark::Software: return "software";
        case Mark::Date: return "date";
        case Mark::Cover: return "cover";
        case Mark::Chapters: return "chapters";
        case Mark::Xmp: return "xmp";
        case Mark::Dates: return "dates";
        case Mark::Names: return "names";
        case Mark::Encoder: return "encoder";
        case Mark::DataTrack: return "data-track";
        case Mark::Leftover: return "leftover";
        case Mark::Other: return "other";
        case Mark::InVideo: return "in-video";
        }
        return "?";
    }

    int64_t ToHns(int64_t ticks, uint32_t timescale)
    {
        if (timescale == 0) return 0;
        int64_t whole = ticks / timescale, rest = ticks % timescale;
        if (rest < 0) { whole--; rest += timescale; }
        constexpr int64_t limit = std::numeric_limits<int64_t>::max() / Hns - 1;
        if (whole > limit) return std::numeric_limits<int64_t>::max();
        if (whole < -limit) return std::numeric_limits<int64_t>::min();
        return whole * Hns + rest * Hns / timescale;
    }

    Movie Inspect(const Source& file)
    {
        Movie m;
        Reader r{ file, m };
        try { Scan(r); }
        catch (const std::bad_alloc&) { r.Fail(Problem::TooBig); }
        if (r.Error != Problem::None)
        {
            // Half-read is never acted on: no tracks, nothing to clean.
            m = Movie();
            m.Error = r.Error;
        }
        return m;
    }

    /// A file handle as the core reads it. On failure the handle is closed and set to INVALID_HANDLE_VALUE.
    static Source OverHandle(void*& handle)
    {
        Source s;
        if (handle == INVALID_HANDLE_VALUE) return s;
        LARGE_INTEGER size{};
        if (!GetFileSizeEx(handle, &size) || size.QuadPart < 0) { CloseHandle(handle); handle = INVALID_HANDLE_VALUE; return s; }
        s.Size = static_cast<uint64_t>(size.QuadPart);
        const HANDLE h = handle;
        s.Read = [h](uint64_t offset, void* buffer, size_t bytes) {
            auto* out = static_cast<uint8_t*>(buffer);
            while (bytes > 0)
            {
                OVERLAPPED at{};
                at.Offset = static_cast<DWORD>(offset);
                at.OffsetHigh = static_cast<DWORD>(offset >> 32);
                DWORD got = 0;
                if (!ReadFile(h, out, static_cast<DWORD>(std::min<size_t>(bytes, 1u << 30)), &got, &at) || got == 0) return false;
                out += got;
                offset += got;
                bytes -= got;
            }
            return true;
        };
        return s;
    }

    Source OpenFile(const wchar_t* path, void*& handle)
    {
        handle = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        return OverHandle(handle);
    }

    Movie InspectPath(const wchar_t* path)
    {
        void* handle = INVALID_HANDLE_VALUE;
        const Source file = OpenFile(path ? path : L"", handle);
        if (handle == INVALID_HANDLE_VALUE) { Movie m; m.Error = Problem::Unreadable; return m; }
        Movie m = Inspect(file);
        CloseHandle(handle);
        return m;
    }

    Cut PlanKeep(const Track& video, int64_t from, int64_t to, bool exact)
    {
        const Timeline line(video);
        Cut c;
        from = Clamp(from);
        to = Clamp(to);
        if (line.N == 0 || to <= from) { c.Error = Problem::Empty; return c; }
        if (!exact)
        {
            size_t key = line.NearestKey(from, 0, std::numeric_limits<int64_t>::min());
            if (key == line.N) key = 0;
            c = line.Fast(key, to, false);
            // Both marks inside one group of frames: the nearest key frame is outside what was marked.
            if (c.Start >= to || c.End <= from) c.Error = Problem::TooShort;
            return c;
        }
        const auto shown = line.Shown();
        const size_t first = line.NearestFrame(shown, from, 0);
        if (first == line.N) { c.Error = Problem::Empty; return c; }
        const size_t until = line.NearestFrame(shown, to, first + 1);
        c.Start = line.H(shown[first]);
        c.End = until == line.N ? line.H(line.End) : line.H(shown[until]);
        c.Frames = static_cast<uint32_t>(until - first);
        c.DecodeFrom = line.KeyFor(shown[first]);
        return c;
    }

    std::vector<int64_t> FrameTimes(const Track& video)
    {
        std::vector<int64_t> times;
        times.reserve(video.Pts.size());
        for (const int64_t pts : video.Pts) times.push_back(ToHns(pts, video.Timescale));
        std::sort(times.begin(), times.end());
        return times;
    }

    int64_t StepBack(const std::vector<int64_t>& frames, int64_t now, int64_t least)
    {
        // The frame shown is the last one that starts at or before now (half a millisecond of tolerance: the player's clock is a double).
        const auto after = std::upper_bound(frames.begin(), frames.end(), now + 5000);
        if (after - frames.begin() < 2) return -1;
        // A millisecond before the frame shown is inside the frame before it; further back when that is too near to now.
        return std::max<int64_t>(0, std::min(*(after - 1) - 10000, now - least));
    }

    Removal PlanRemove(const Track& video, int64_t from, int64_t to, bool exact)
    {
        const Timeline line(video);
        Removal r;
        from = Clamp(from);
        to = Clamp(to);
        if (line.N == 0 || to <= from) { r.Error = Problem::Empty; return r; }
        const int64_t end = line.H(line.End);
        r.After.Start = r.After.End = end;
        r.After.First = r.After.Until = static_cast<uint32_t>(line.N);
        if (!exact)
        {
            r.Before = line.Fast(0, from, true);
            // What follows starts at a key frame stored and shown after everything kept before, or nothing follows.
            const int64_t least = r.Before.Frames ? line.After[r.Before.Until] : std::numeric_limits<int64_t>::min();
            const size_t key = line.NearestKey(to, r.Before.Until, least);
            if (key != line.N && Distance(line.H(video.Pts[key]), to) <= Distance(end, to)) r.After = line.Fast(key, Far, false);
        }
        else
        {
            const auto shown = line.Shown();
            const size_t a = line.NearestFrame(shown, from, 0), b = line.NearestFrame(shown, to, a);
            r.Before.Start = line.H(shown[0]);
            r.Before.End = a == line.N ? end : line.H(shown[a]);
            r.Before.Frames = static_cast<uint32_t>(a);
            r.Before.DecodeFrom = line.KeyFor(shown[0]);
            if (b != line.N)
            {
                r.After.Start = line.H(shown[b]);
                r.After.Frames = static_cast<uint32_t>(line.N - b);
                r.After.DecodeFrom = line.KeyFor(shown[b]);
            }
            r.Before.Until = static_cast<uint32_t>(a);
            r.After.First = static_cast<uint32_t>(b);
        }
        if (r.Before.Frames == 0 && r.After.Frames == 0) r.Error = Problem::Empty;
        // Nothing between the two parts: the marks fall on the same point.
        else if (r.After.First == r.Before.Until) r.Error = Problem::TooShort;
        r.Duration = (r.Before.End - r.Before.Start) + (r.After.End - r.After.Start);
        return r;
    }

    /// What the cleaner writes for a file of `size` bytes: where "free" goes (the type of a box that becomes unused space) and
    /// the ranges that become zeros, sorted and not overlapping. Zeros win over a stamp: a box inside a box that is emptied whole
    /// is zeros like the rest of it. The ranges are merged, so a file whose removed chunks overlap a million times is still
    /// written in one pass. False: the file can't be edited or cleaned, or a patch isn't inside it.
    static bool CleanRanges(const Movie& before, uint64_t size, std::vector<Range>& zeros, std::vector<uint64_t>& stamps)
    {
        if (before.Error != Problem::None || before.CleanError != Problem::None) return false;
        for (const Patch& p : before.Patches)
        {
            if (p.Header > p.Size || p.Offset > size || p.Size > size - p.Offset) return false;
            if (p.Header) stamps.push_back(p.Offset + 4);
            if (p.Size > p.Header) zeros.push_back({ p.Offset + p.Header, p.Size - p.Header });
        }
        std::sort(stamps.begin(), stamps.end());
        std::sort(zeros.begin(), zeros.end(), [](const Range& a, const Range& b) { return a.Offset < b.Offset; });
        size_t merged = 0;
        for (const Range& z : zeros)
        {
            if (merged && z.Offset <= zeros[merged - 1].Offset + zeros[merged - 1].Size)
                zeros[merged - 1].Size = std::max(zeros[merged - 1].Offset + zeros[merged - 1].Size, z.Offset + z.Size) - zeros[merged - 1].Offset;
            else zeros[merged++] = z;
        }
        zeros.resize(merged);
        return true;
    }

    bool CleanInPlace(const wchar_t* path, Movie& before)
    {
        void* handle = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        const Source file = OverHandle(handle);
        if (handle == INVALID_HANDLE_VALUE) return false;
        before = Inspect(file);
        std::vector<Range> zeros;
        std::vector<uint64_t> stamps;
        if (!CleanRanges(before, file.Size, zeros, stamps)) { CloseHandle(handle); SetLastError(ERROR_INVALID_DATA); return false; }
        const auto write = [&](uint64_t offset, const void* bytes, size_t count)
        {
            OVERLAPPED at{};
            at.Offset = static_cast<DWORD>(offset);
            at.OffsetHigh = static_cast<DWORD>(offset >> 32);
            DWORD wrote = 0;
            return WriteFile(handle, bytes, static_cast<DWORD>(count), &wrote, &at) && wrote == count;
        };
        bool ok = true;
        for (size_t s = 0; ok && s < stamps.size(); s++) ok = write(stamps[s], "free", 4);
        const std::vector<uint8_t> nothing(1u << 20);
        for (size_t z = 0; ok && z < zeros.size(); z++)
            for (uint64_t done = 0; ok && done < zeros[z].Size; done += nothing.size())
                ok = write(zeros[z].Offset + done, nothing.data(), static_cast<size_t>(std::min<uint64_t>(nothing.size(), zeros[z].Size - done)));
        ok = ok && FlushFileBuffers(handle);
        const DWORD error = ok ? ERROR_SUCCESS : GetLastError();
        CloseHandle(handle);
        if (!ok) SetLastError(error ? error : ERROR_WRITE_FAULT);
        return ok;
    }

    bool WriteClean(const wchar_t* from, const wchar_t* to, Movie& before)
    {
        // Open for reading, shared for reading only: what was inspected is what is copied, nobody writes to it in between.
        void* in = INVALID_HANDLE_VALUE;
        const Source file = OpenFile(from, in);
        if (in == INVALID_HANDLE_VALUE) return false;
        before = Inspect(file);
        std::vector<Range> zeros;
        std::vector<uint64_t> stamps;
        if (!CleanRanges(before, file.Size, zeros, stamps)) { CloseHandle(in); SetLastError(ERROR_INVALID_DATA); return false; }

        // A new file (never over one that exists), so it has one stream: the original's alternate streams are not copied.
        const HANDLE out = CreateFileW(to, GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (out == INVALID_HANDLE_VALUE) { const DWORD error = GetLastError(); CloseHandle(in); SetLastError(error); return false; }
        std::vector<uint8_t> buffer(1u << 20);
        size_t stamp = 0, zero = 0;
        bool ok = true;
        for (uint64_t at = 0; ok && at < file.Size; )
        {
            const size_t n = static_cast<size_t>(std::min<uint64_t>(buffer.size(), file.Size - at));
            const uint64_t end = at + n;
            if (!file.Read(at, buffer.data(), n)) { ok = false; break; }
            while (stamp < stamps.size() && stamps[stamp] + 4 <= at) stamp++;
            for (size_t s = stamp; s < stamps.size() && stamps[s] < end; s++)
                for (uint64_t k = 0; k < 4; k++)
                    if (stamps[s] + k >= at && stamps[s] + k < end) buffer[static_cast<size_t>(stamps[s] + k - at)] = static_cast<uint8_t>("free"[k]);
            while (zero < zeros.size() && zeros[zero].Offset + zeros[zero].Size <= at) zero++;
            for (size_t z = zero; z < zeros.size() && zeros[z].Offset < end; z++)
            {
                const uint64_t a = std::max(zeros[z].Offset, at), b = std::min(zeros[z].Offset + zeros[z].Size, end);
                std::memset(buffer.data() + (a - at), 0, static_cast<size_t>(b - a));
            }
            DWORD wrote = 0;
            ok = WriteFile(out, buffer.data(), static_cast<DWORD>(n), &wrote, nullptr) && wrote == n;
            at = end;
        }
        ok = ok && FlushFileBuffers(out);
        const DWORD error = ok ? ERROR_SUCCESS : GetLastError();
        CloseHandle(out);
        CloseHandle(in);
        // Half a file is never left behind (it was created here, so it is this function's to delete).
        if (!ok) { DeleteFileW(to); SetLastError(error ? error : ERROR_READ_FAULT); }
        return ok;
    }

    bool IsClean(const Movie& before, const wchar_t* path)
    {
        void* handle = INVALID_HANDLE_VALUE;
        const Source file = OpenFile(path, handle);
        if (handle == INVALID_HANDLE_VALUE) return false;
        const Movie after = Inspect(file);
        CloseHandle(handle);
        // Patches, not Findings: the list of findings is capped, the patches are everything that can still be removed.
        if (after.Error != Problem::None || !after.Patches.empty()) return false;
        const auto stays = [](const Track& t) { return t.Kind != TrackKind::Chapter && t.Kind != TrackKind::Data; };
        size_t b = 0;
        for (const Track& t : after.Tracks)
        {
            if (!stays(t)) continue;
            while (b < before.Tracks.size() && !stays(before.Tracks[b])) b++;
            if (b == before.Tracks.size()) return false;
            const Track& was = before.Tracks[b++];
            if (t.Id != was.Id || t.Kind != was.Kind || t.Codec != was.Codec || t.Timescale != was.Timescale || t.Duration != was.Duration || t.Samples != was.Samples
                || t.Keys != was.Keys || t.Chunks.size() != was.Chunks.size()) return false;
            for (size_t c = 0; c < t.Chunks.size(); c++) if (t.Chunks[c].Offset != was.Chunks[c].Offset || t.Chunks[c].Size != was.Chunks[c].Size) return false;
        }
        while (b < before.Tracks.size() && !stays(before.Tracks[b])) b++;
        return b == before.Tracks.size();
    }
}

namespace KosVideo
{
    bool IsFilePath(const std::wstring& path)
    {
        const std::wstring device = L"\\\\.\\", longPath = L"\\\\?\\";
        if (path.empty() || path.find(L"://") != std::wstring::npos || path.rfind(device, 0) == 0) return false;
        const size_t from = path.rfind(longPath, 0) == 0 ? longPath.size() : 0;
        const size_t colon = path.find(L':', from);
        if (colon == std::wstring::npos) return true;
        const wchar_t drive = path[from];
        return colon == from + 1 && ((drive >= L'A' && drive <= L'Z') || (drive >= L'a' && drive <= L'z')) && path.find(L':', colon + 1) == std::wstring::npos;
    }
}

// ---- For the tests ----
#ifdef KOS_VIDEO_EXPORTS

namespace
{
    using namespace KosVideo;

    int Out(const std::string& text, wchar_t* out, int outLength)
    {
        const int needed = MultiByteToWideChar(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), nullptr, 0);
        if (!out || needed + 1 > outLength) return -1;
        MultiByteToWideChar(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), out, needed);
        out[needed] = 0;
        return needed;
    }

    std::string Code(uint32_t code)
    {
        std::string s;
        for (int shift = 24; shift >= 0; shift -= 8) { const auto b = static_cast<uint8_t>(code >> shift); s += (b > 0x20 && b < 0x7F) ? static_cast<char>(b) : '?'; }
        return s;
    }

    std::string Describe(const Cut& c)
    {
        return "start=" + std::to_string(c.Start) + ";end=" + std::to_string(c.End) + ";frames=" + std::to_string(c.Frames) + ";first=" + std::to_string(c.First)
            + ";until=" + std::to_string(c.Until) + ";decode=" + std::to_string(c.DecodeFrom);
    }
}

extern "C" int KosVideoInspect(const wchar_t* path, wchar_t* out, int outLength)
{
    const Movie m = InspectPath(path);
    if (m.Error != Problem::None) return Out(std::string("error=") + Name(m.Error), out, outLength);
    static const char* kinds[] = { "video", "audio", "subtitle", "chapter", "data" };
    std::string s = "ok\nbrand=" + Code(m.Brand) + "\nduration=" + std::to_string(m.Duration) + "\ncut=" + Name(m.CutError) + "\nvideo=" + std::to_string(m.Video) + "\nclean=" + Name(m.CleanError);
    for (const auto& t : m.Tracks)
    {
        s += "\ntrack=" + std::to_string(t.Id) + ";" + kinds[static_cast<int>(t.Kind)] + ";" + Code(t.Codec) + ";timescale=" + std::to_string(t.Timescale) + ";duration=" + std::to_string(t.Duration)
            + ";samples=" + std::to_string(t.Samples) + ";keys=" + std::to_string(t.Keys) + ";reordered=" + (t.Reordered ? "1" : "0") + ";chunks=" + std::to_string(t.Chunks.size());
        if (t.Kind == TrackKind::Video) s += ";size=" + std::to_string(t.Width) + "x" + std::to_string(t.Height);
        if (t.Kind == TrackKind::Audio) s += ";sound=" + std::to_string(t.SampleRate) + "x" + std::to_string(t.Channels);
    }
    for (const auto& f : m.Findings) s += std::string("\nfinding=") + Name(f.Kind) + "|" + f.Name + "|" + f.Value + "|" + (f.Removable ? "1" : "0");
    for (const auto& p : m.Patches) s += "\npatch=" + std::to_string(p.Offset) + "," + std::to_string(p.Size) + "," + std::to_string(p.Header);
    return Out(s, out, outLength);
}

extern "C" int KosVideoClean(const wchar_t* from, const wchar_t* to, wchar_t* out, int outLength)
{
    Movie before;
    if (!WriteClean(from ? from : L"", to ? to : L"", before)) return Out("error=write;code=" + std::to_string(GetLastError()), out, outLength);
    return Out(IsClean(before, to) ? "ok" : "error=verify", out, outLength);
}

extern "C" int64_t KosVideoStepBack(const wchar_t* path, int64_t now, int64_t least, int64_t* frame)
{
    const Movie movie = InspectPath(path ? path : L"");
    if (movie.Error != Problem::None || movie.Video < 0 || !frame) return -2;
    const std::vector<int64_t> frames = FrameTimes(movie.Tracks[static_cast<size_t>(movie.Video)]);
    const int64_t target = StepBack(frames, now, least);
    const auto after = std::upper_bound(frames.begin(), frames.end(), target);
    *frame = target < 0 || after == frames.begin() ? -1 : *(after - 1);
    return target;
}

extern "C" int KosVideoCleanInPlace(const wchar_t* path)
{
    Movie before;
    return CleanInPlace(path ? path : L"", before) ? 1 : 0;
}

extern "C" int KosVideoIsClean(const wchar_t* before, const wchar_t* path)
{
    return IsClean(InspectPath(before), path ? path : L"") ? 1 : 0;
}

extern "C" int KosVideoPlanKeep(const wchar_t* path, int64_t from, int64_t to, int exact, wchar_t* out, int outLength)
{
    const Movie m = InspectPath(path);
    const Problem problem = m.Error != Problem::None ? m.Error : m.Video < 0 ? Problem::NoVideo : Problem::None;
    if (problem != Problem::None) return Out(std::string("error=") + Name(problem), out, outLength);
    const Cut c = PlanKeep(m.Tracks[static_cast<size_t>(m.Video)], from, to, exact != 0);
    return Out(c.Error != Problem::None ? std::string("error=") + Name(c.Error) + ";" + Describe(c) : "ok;" + Describe(c), out, outLength);
}

extern "C" int KosVideoPlanRemove(const wchar_t* path, int64_t from, int64_t to, int exact, wchar_t* out, int outLength)
{
    const Movie m = InspectPath(path);
    const Problem problem = m.Error != Problem::None ? m.Error : m.Video < 0 ? Problem::NoVideo : Problem::None;
    if (problem != Problem::None) return Out(std::string("error=") + Name(problem), out, outLength);
    const Removal r = PlanRemove(m.Tracks[static_cast<size_t>(m.Video)], from, to, exact != 0);
    const std::string text = "duration=" + std::to_string(r.Duration) + "\nbefore:" + Describe(r.Before) + "\nafter:" + Describe(r.After);
    return Out((r.Error != Problem::None ? std::string("error=") + Name(r.Error) : std::string("ok")) + "\n" + text, out, outLength);
}

extern "C" int KosVideoIsFilePath(const wchar_t* path) { return path && IsFilePath(path) ? 1 : 0; }
#endif
