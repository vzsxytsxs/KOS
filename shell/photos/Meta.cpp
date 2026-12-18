// What a picture file carries besides the picture, and the file without it. One walk per format turns the file into pieces (keep,
// drop, or replace) and the list of what was found; Scan reports that list and Strip joins the kept pieces, so the two can't
// disagree. Each walk keeps only what it knows the picture needs and drops everything else: an unknown block is metadata until
// proven otherwise. Every read is checked against the end of the buffer first (Has).
#include "PhotosCore.h"
#include <windows.h>
#include <cstring>
#include <cwchar>
#include <exception>
#include <initializer_list>

namespace KosPhotos
{
    namespace
    {
        struct Piece
        {
            size_t Offset, Length;        // of the input
            bool Keep;
            std::vector<uint8_t> Replace; // written in its place when not empty (Keep is then true)
        };

        struct Plan
        {
            Support Support = Support::Damaged;
            std::vector<Piece> Pieces;
            std::vector<MetaItem> Items;
            size_t MoreItems = 0;
            int Orientation = 0;
            bool TooMany = false;
            bool ExifSeen = false; // the first EXIF block is the one whose orientation counts

            /// A stretch of the input, joined to the piece before when it has the same fate (so a file of ten thousand kept blocks is one piece).
            void Add(size_t offset, size_t length, bool keep)
            {
                if (length == 0) return;
                if (!Pieces.empty() && Pieces.back().Keep == keep && Pieces.back().Replace.empty() && Pieces.back().Offset + Pieces.back().Length == offset)
                {
                    Pieces.back().Length += length;
                    return;
                }
                if (Pieces.size() >= MaxPieces) { TooMany = true; return; }
                Pieces.push_back({ offset, length, keep, {} });
            }
            void Insert(size_t index, std::vector<uint8_t> bytes)
            {
                if (Pieces.size() >= MaxPieces) { TooMany = true; return; }
                Pieces.insert(Pieces.begin() + static_cast<ptrdiff_t>(index), Piece{ 0, 0, true, std::move(bytes) });
            }
            void Found(MetaKind kind, std::wstring value, uint64_t bytes, bool kept = false)
            {
                if (Items.size() >= MaxItems) { if (!kept) MoreItems++; return; }
                Items.push_back({ kind, std::move(value), bytes, kept });
            }
        };

        struct Span
        {
            const uint8_t* P;
            size_t N;
            bool Has(size_t offset, size_t length) const { return offset <= N && length <= N - offset; }
            bool Starts(size_t offset, const char* text, size_t length) const { return Has(offset, length) && memcmp(P + offset, text, length) == 0; }
        };

        /// Text out of a file, for the info panel: UTF-8 when it is, else byte for byte; no control characters, 120 at most.
        std::wstring Clean(const uint8_t* bytes, size_t length)
        {
            length = length > 480 ? 480 : length;
            while (length > 0 && bytes[length - 1] == 0) length--;
            std::wstring text;
            if (length > 0)
            {
                const int n = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, reinterpret_cast<const char*>(bytes), static_cast<int>(length), nullptr, 0);
                if (n > 0)
                {
                    text.resize(static_cast<size_t>(n));
                    MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, reinterpret_cast<const char*>(bytes), static_cast<int>(length), text.data(), n);
                }
                else for (size_t i = 0; i < length; i++) text.push_back(static_cast<wchar_t>(bytes[i]));
            }
            std::wstring clean;
            for (const wchar_t c : text)
            {
                if (clean.size() >= 120) break;
                // no control or line characters, nor the ones that reorder text (a name must read the way it is written)
                const bool bad = c < 0x20 || (c >= 0x7F && c < 0xA0) || c == 0x2028 || c == 0x2029 || (c >= 0x200B && c <= 0x200F) || (c >= 0x202A && c <= 0x202E) || (c >= 0x2066 && c <= 0x2069) || c == 0xFEFF;
                clean.push_back(bad ? L' ' : c);
            }
            while (!clean.empty() && clean.back() == L' ') clean.pop_back();
            size_t first = 0;
            while (first < clean.size() && clean[first] == L' ') first++;
            return clean.substr(first);
        }

        // ---------- TIFF directories (EXIF is one) ----------

        struct Tiff
        {
            const uint8_t* P;
            size_t N;
            bool Little;
            bool Has(size_t offset, size_t length) const { return offset <= N && length <= N - offset; }
            uint16_t U16(size_t at) const { return Little ? static_cast<uint16_t>(P[at] | P[at + 1] << 8) : static_cast<uint16_t>(P[at] << 8 | P[at + 1]); }
            uint32_t U32(size_t at) const
            {
                return Little ? static_cast<uint32_t>(P[at]) | static_cast<uint32_t>(P[at + 1]) << 8 | static_cast<uint32_t>(P[at + 2]) << 16 | static_cast<uint32_t>(P[at + 3]) << 24
                              : static_cast<uint32_t>(P[at]) << 24 | static_cast<uint32_t>(P[at + 1]) << 16 | static_cast<uint32_t>(P[at + 2]) << 8 | static_cast<uint32_t>(P[at + 3]);
            }
        };

        struct Entry
        {
            uint16_t Tag = 0, Type = 0;
            uint32_t Count = 0;
            size_t At = 0;     // where the value's bytes are; only when Ok
            uint64_t Bytes = 0;
            bool Ok = false;   // the value lies inside the block
        };

        /// One 12-byte directory entry at `at` (the caller checked the 12 bytes are there).
        Entry ReadEntry(const Tiff& t, size_t at)
        {
            static const uint8_t unit[] = { 0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8 };
            Entry e;
            e.Tag = t.U16(at); e.Type = t.U16(at + 2); e.Count = t.U32(at + 4);
            if (e.Type == 0 || e.Type >= sizeof(unit)) return e;
            e.Bytes = static_cast<uint64_t>(unit[e.Type]) * e.Count; // at most 8 * 2^32: no overflow in 64 bits
            if (e.Bytes <= 4) { e.At = at + 8; e.Ok = true; return e; }
            const uint32_t offset = t.U32(at + 8);
            e.Ok = e.Bytes <= t.N && offset <= t.N - e.Bytes;
            e.At = offset;
            return e;
        }

        /// Calls each(entry) for a directory's entries (at most 512 of them) and returns where the next directory is (0: none).
        template <typename F> uint32_t Directory(const Tiff& t, size_t at, int& fields, F each)
        {
            if (!t.Has(at, 2)) return 0;
            const size_t count = t.U16(at);
            for (size_t i = 0; i < count && i < 512; i++)
            {
                const size_t entry = at + 2 + i * 12; // at < N <= 2^30 and i < 512: no overflow
                if (!t.Has(entry, 12)) return 0;
                fields++;
                each(ReadEntry(t, entry));
            }
            const size_t next = at + 2 + count * 12;
            return t.Has(next, 4) ? t.U32(next) : 0;
        }

        struct ExifInfo
        {
            int Orientation = 0, Fields = 0;
            std::wstring Make, Model, Software, Date, DateTaken, Artist, Copyright;
            bool Gps = false, HasPlace = false, Xmp = false, Iptc = false;
            double Latitude = 0, Longitude = 0;
            uint64_t Thumbnail = 0;
        };

        /// Degrees from three rationals (degrees, minutes, seconds); false when they aren't there or divide by zero.
        bool Degrees(const Tiff& t, const Entry& e, double& out)
        {
            if (!e.Ok || e.Type != 5 || e.Count != 3) return false;
            double parts[3];
            for (int i = 0; i < 3; i++)
            {
                const uint32_t num = t.U32(e.At + static_cast<size_t>(i) * 8), den = t.U32(e.At + static_cast<size_t>(i) * 8 + 4);
                if (den == 0) return false;
                parts[i] = static_cast<double>(num) / den;
            }
            out = parts[0] + parts[1] / 60 + parts[2] / 3600;
            return out >= 0 && out <= 180;
        }

        /// Reads a TIFF block's directories: the first, its EXIF and GPS ones and the one after it (the thumbnail's). Each is read
        /// once, from a fixed list, so a block that points at itself can't loop. False when it isn't a TIFF block at all.
        bool ReadTiff(const uint8_t* p, size_t n, ExifInfo& x)
        {
            if (n < 8) return false;
            Tiff t{ p, n, false };
            if (p[0] == 'I' && p[1] == 'I') t.Little = true;
            else if (!(p[0] == 'M' && p[1] == 'M')) return false;
            if (t.U16(2) != 42) return false;
            uint32_t exifAt = 0, gpsAt = 0;
            const auto text = [&](const Entry& e) { return e.Ok && e.Type == 2 ? Clean(p + e.At, static_cast<size_t>(e.Bytes)) : std::wstring(); };
            const uint32_t next = Directory(t, t.U32(4), x.Fields, [&](const Entry& e)
            {
                switch (e.Tag)
                {
                    case 0x010F: x.Make = text(e); break;
                    case 0x0110: x.Model = text(e); break;
                    case 0x0112: if (e.Ok && e.Type == 3 && e.Count == 1) x.Orientation = t.U16(e.At); break;
                    case 0x0131: x.Software = text(e); break;
                    case 0x0132: x.Date = text(e); break;
                    case 0x013B: x.Artist = text(e); break;
                    case 0x8298: x.Copyright = text(e); break;
                    case 0x02BC: x.Xmp = true; break;                // XMP inside a TIFF file
                    case 0x83BB: case 0x8649: x.Iptc = true; break;  // IPTC, Photoshop's block
                    case 0x8769: if (e.Ok && e.Type == 4 && e.Count == 1) exifAt = t.U32(e.At); break;
                    case 0x8825: if (e.Ok && e.Type == 4 && e.Count == 1) gpsAt = t.U32(e.At); break;
                }
            });
            if (x.Orientation < 1 || x.Orientation > 8) x.Orientation = 0;
            if (exifAt) Directory(t, exifAt, x.Fields, [&](const Entry& e) { if (e.Tag == 0x9003) x.DateTaken = text(e); });
            if (gpsAt)
            {
                x.Gps = true;
                bool south = false, west = false, lat = false, lon = false;
                Directory(t, gpsAt, x.Fields, [&](const Entry& e)
                {
                    if (e.Tag == 1 && e.Ok && e.Type == 2 && e.Count >= 1) south = p[e.At] == 'S';
                    else if (e.Tag == 3 && e.Ok && e.Type == 2 && e.Count >= 1) west = p[e.At] == 'W';
                    else if (e.Tag == 2) lat = Degrees(t, e, x.Latitude);
                    else if (e.Tag == 4) lon = Degrees(t, e, x.Longitude);
                });
                x.HasPlace = lat && lon && x.Latitude <= 90;
                if (south) x.Latitude = -x.Latitude;
                if (west) x.Longitude = -x.Longitude;
            }
            if (next)
            {
                int ignored = 0;
                Directory(t, next, ignored, [&](const Entry& e) { if (e.Tag == 0x0202 && e.Ok && (e.Type == 4 || e.Type == 3) && e.Count == 1) x.Thumbnail = e.Type == 4 ? t.U32(e.At) : t.U16(e.At); });
                if (x.Thumbnail > n) x.Thumbnail = n; // a length that lies: it can't be more than the block
            }
            return true;
        }

        /// The panel's lines for an EXIF block: the block itself, then what a person would want to know is in it.
        void ReportExif(Plan& plan, const uint8_t* tiff, size_t n, uint64_t bytes, ExifInfo& x)
        {
            const bool read = ReadTiff(tiff, n, x);
            plan.Found(MetaKind::Exif, read ? std::to_wstring(x.Fields) : L"", bytes);
            if (!read) return;
            std::wstring camera = x.Make;
            if (!x.Model.empty() && x.Model.find(x.Make) == std::wstring::npos) camera += (camera.empty() ? L"" : L" ") + x.Model;
            else if (!x.Model.empty()) camera = x.Model;
            if (!camera.empty()) plan.Found(MetaKind::Camera, camera, 0);
            const std::wstring& date = x.DateTaken.empty() ? x.Date : x.DateTaken;
            if (!date.empty()) plan.Found(MetaKind::Date, date, 0);
            if (x.Gps)
            {
                wchar_t place[64] = L"";
                if (x.HasPlace) swprintf_s(place, L"%.5f, %.5f", x.Latitude, x.Longitude);
                plan.Found(MetaKind::Gps, place, 0);
            }
            if (!x.Software.empty()) plan.Found(MetaKind::Software, x.Software, 0);
            std::wstring author = x.Artist;
            if (!x.Copyright.empty()) author += (author.empty() ? L"" : L", ") + x.Copyright;
            if (!author.empty()) plan.Found(MetaKind::Author, author, 0);
            if (x.Thumbnail) plan.Found(MetaKind::Thumbnail, L"", x.Thumbnail);
            if (x.Xmp) plan.Found(MetaKind::Xmp, L"", 0);
            if (x.Iptc) plan.Found(MetaKind::Iptc, L"", 0);
        }

        /// An EXIF chunk of a PNG or a WebP (the TIFF block itself, no prefix). True: it stays as it is, being exactly what Strip
        /// leaves (the orientation alone). False: it goes, and when it was turning the picture, `bare` takes the block to put in its place.
        bool ChunkExif(Plan& plan, const uint8_t* tiff, size_t n, uint64_t whole, std::vector<uint8_t>& bare)
        {
            ExifInfo x;
            Plan probe;
            ReportExif(probe, tiff, n, whole, x);
            bare.clear();
            if (!plan.ExifSeen && x.Orientation > 1)
            {
                plan.Orientation = x.Orientation;
                bare = OrientationExif(x.Orientation);
                bare.erase(bare.begin(), bare.begin() + 6); // the six bytes before it are JPEG's wrapping
            }
            plan.ExifSeen = true;
            if (!bare.empty() && bare.size() == n && memcmp(bare.data(), tiff, n) == 0)
            {
                plan.Found(MetaKind::Orientation, std::to_wstring(x.Orientation), whole, true);
                return true;
            }
            for (auto& item : probe.Items) plan.Found(item.Kind, std::move(item.Value), item.Bytes);
            return false;
        }

        /// PNG's checksum of a chunk's type and data.
        uint32_t Crc(const uint8_t* bytes, size_t length)
        {
            uint32_t crc = 0xFFFFFFFFu;
            for (size_t i = 0; i < length; i++)
            {
                crc ^= bytes[i];
                for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
            }
            return ~crc;
        }

        // ---------- JPEG ----------

        /// A JPEG's segments. Kept: the frame, table, scan and restart segments, JFIF's header (without its thumbnail), the color
        /// profile and Adobe's color transform marker. Dropped: every other application segment (EXIF, XMP, IPTC, extra pictures'
        /// index, thumbnails...), comments, and whatever follows the end of the picture. A marker this code doesn't know stops it.
        Plan WalkJpeg(const Span& v)
        {
            Plan plan;
            plan.Add(0, 2, true); // FF D8: Sniff saw it
            const uint8_t* d = v.P;
            const size_t n = v.N;
            size_t pos = 2, exifAt = 2; // exifAt: where in the input a new EXIF block goes (after the start, or after JFIF's header when that comes first)
            bool frame = false, scan = false, ended = false, keptOrientation = false;
            while (pos < n && !plan.TooMany)
            {
                const size_t start = pos;
                if (d[pos] != 0xFF) return plan;
                while (pos < n && d[pos] == 0xFF) pos++; // any number of fill bytes before the marker's code
                if (pos >= n) return plan;
                const uint8_t m = d[pos++];
                if (m == 0xD9) { plan.Add(start, pos - start, true); ended = true; break; }
                if ((m >= 0xD0 && m <= 0xD7) || m == 0x01) { plan.Add(start, pos - start, true); continue; } // no length follows these
                if (m == 0x00 || m == 0xD8) return plan;
                if (!v.Has(pos, 2)) return plan;
                const size_t length = static_cast<size_t>(d[pos]) << 8 | d[pos + 1];
                if (length < 2 || !v.Has(pos, length)) return plan;
                const uint8_t* payload = d + pos + 2;
                const size_t size = length - 2, whole = pos + length - start;
                const Span p{ payload, size };
                bool keep = false;
                if ((m >= 0xC0 && m <= 0xCF) || m == 0xDB || m == 0xDD || m == 0xDA || m == 0xDC || m == 0xDE || m == 0xDF)
                {
                    keep = true;
                    if (m != 0xC4 && m != 0xC8 && m != 0xCC && m <= 0xCF) frame = true;
                    if (m == 0xDA) scan = true;
                }
                else if (m == 0xE0 && p.Starts(0, "JFIF\0", 5))
                {
                    keep = true;
                    if (start == 2) exifAt = start + whole;
                    if (size >= 14 && payload[12] != 0 && payload[13] != 0)
                    {
                        // the header carries a small copy of the picture: the same header without it
                        std::vector<uint8_t> header{ 0xFF, 0xE0, 0x00, 0x10 };
                        header.insert(header.end(), payload, payload + 12);
                        header.push_back(0); header.push_back(0);
                        plan.Found(MetaKind::Thumbnail, L"", size - 14);
                        if (plan.Pieces.size() >= MaxPieces) { plan.TooMany = true; break; }
                        plan.Pieces.push_back({ start, whole, true, std::move(header) });
                        pos = start + whole;
                        continue;
                    }
                }
                else if (m == 0xE0 && p.Starts(0, "JFXX\0", 5)) plan.Found(MetaKind::Thumbnail, L"", size);
                else if (m == 0xE1 && p.Starts(0, "Exif\0\0", 6))
                {
                    ExifInfo x;
                    Plan probe; // read once to learn the orientation, reported below
                    ReportExif(probe, payload + 6, size - 6, whole, x);
                    const auto bare = x.Orientation ? OrientationExif(x.Orientation) : std::vector<uint8_t>();
                    const bool first = !plan.ExifSeen; // the first block is the one viewers read: a later one never turns the picture
                    plan.ExifSeen = true;
                    if (first && x.Orientation > 1 && bare.size() == size && memcmp(bare.data(), payload, size) == 0)
                    {
                        // exactly the block Strip writes: the orientation alone. It stays.
                        keep = keptOrientation = true;
                        plan.Orientation = x.Orientation;
                        plan.Found(MetaKind::Orientation, std::to_wstring(x.Orientation), whole, true);
                    }
                    else
                    {
                        if (first) plan.Orientation = x.Orientation;
                        for (auto& item : probe.Items) plan.Found(item.Kind, std::move(item.Value), item.Bytes);
                    }
                }
                else if (m == 0xE1 && (p.Starts(0, "http://ns.adobe.com/xap/1.0/\0", 29) || p.Starts(0, "http://ns.adobe.com/xmp/extension/\0", 35))) plan.Found(MetaKind::Xmp, L"", whole);
                else if (m == 0xE2 && p.Starts(0, "ICC_PROFILE\0", 12)) { keep = true; plan.Found(MetaKind::ColorProfile, L"", whole, true); }
                else if (m == 0xEE && p.Starts(0, "Adobe", 5)) keep = true; // says how the colors are stored: decoders need it
                else if (m == 0xED && p.Starts(0, "Photoshop 3.0\0", 14)) plan.Found(MetaKind::Iptc, L"", whole);
                else if (m == 0xFE) plan.Found(MetaKind::Comment, Clean(payload, size), whole);
                else if (m >= 0xE0 && m <= 0xEF)
                {
                    wchar_t name[48];
                    swprintf_s(name, L"APP%d", m - 0xE0);
                    std::wstring id = name;
                    size_t idLength = 0;
                    while (idLength < size && idLength < 24 && payload[idLength] >= 0x20 && payload[idLength] < 0x7F) idLength++;
                    if (idLength >= 3) id += L" " + Clean(payload, idLength);
                    plan.Found(MetaKind::Other, id, whole);
                }
                else { plan.Support = Support::Unsupported; return plan; } // a marker outside the standard's everyday set: nothing is guessed
                plan.Add(start, whole, keep);
                pos = start + whole;
                if (m == 0xDA)
                {
                    // the compressed picture: up to the next marker that isn't a restart or a stuffed FF 00
                    const size_t data = pos;
                    while (pos < n)
                    {
                        if (d[pos] != 0xFF) { pos++; continue; }
                        if (pos + 1 >= n) return plan;
                        const uint8_t b = d[pos + 1];
                        if (b == 0x00 || (b >= 0xD0 && b <= 0xD7)) { pos += 2; continue; }
                        if (b == 0xFF) { pos++; continue; }
                        break;
                    }
                    if (pos >= n) return plan; // the picture never ends
                    plan.Add(data, pos - data, true);
                }
            }
            if (plan.TooMany || !ended || !frame || !scan) return plan;
            if (pos < n) { plan.Found(MetaKind::Trailing, L"", n - pos); plan.Add(pos, n - pos, false); }
            if (plan.Orientation > 1 && !keptOrientation)
            {
                // the EXIF that goes was turning the picture: a block with only the orientation takes its place
                std::vector<uint8_t> segment{ 0xFF, 0xE1 };
                const auto bare = OrientationExif(plan.Orientation);
                segment.push_back(static_cast<uint8_t>((bare.size() + 2) >> 8));
                segment.push_back(static_cast<uint8_t>((bare.size() + 2) & 0xFF));
                segment.insert(segment.end(), bare.begin(), bare.end());
                // the piece that holds exifAt is cut there (kept blocks in a row are one piece) and the new block goes in between
                size_t index = 0;
                while (index < plan.Pieces.size() && plan.Pieces[index].Offset + plan.Pieces[index].Length <= exifAt) index++;
                if (index < plan.Pieces.size() && plan.Pieces[index].Offset < exifAt)
                {
                    if (plan.Pieces.size() >= MaxPieces) return plan;
                    Piece tail = plan.Pieces[index];
                    const size_t headLength = exifAt - tail.Offset;
                    plan.Pieces[index].Length = headLength;
                    tail.Offset = exifAt; tail.Length -= headLength;
                    index++;
                    plan.Pieces.insert(plan.Pieces.begin() + static_cast<ptrdiff_t>(index), tail);
                }
                plan.Insert(index, std::move(segment));
            }
            if (plan.TooMany) return plan;
            plan.Support = Support::Yes;
            return plan;
        }

        // ---------- PNG ----------

        /// A PNG's chunks. Kept: the ones that make the picture (and an animation), its transparency, gamma, color space and profile,
        /// background, pixel size. Dropped: text (tEXt, zTXt, iTXt: XMP lives in one), the last-modified time, EXIF and every chunk
        /// this list doesn't name, plus whatever follows the end chunk.
        Plan WalkPng(const Span& v)
        {
            static const char* const kept[] = { "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "cICP", "mDCV", "cLLI", "sBIT", "bKGD", "pHYs", "hIST", "acTL", "fcTL", "fdAT" };
            Plan plan;
            plan.Add(0, 8, true);
            size_t pos = 8;
            bool header = false, pixels = false, ended = false;
            while (pos < v.N && !plan.TooMany)
            {
                if (!v.Has(pos, 12)) return plan;
                const uint32_t length = static_cast<uint32_t>(v.P[pos]) << 24 | static_cast<uint32_t>(v.P[pos + 1]) << 16 | static_cast<uint32_t>(v.P[pos + 2]) << 8 | v.P[pos + 3];
                if (length > 0x7FFFFFFF || !v.Has(pos + 12, length)) return plan; // the 12 bytes around the data are there; the data must be too
                const char* type = reinterpret_cast<const char*>(v.P + pos + 4);
                for (int i = 0; i < 4; i++) if (!((type[i] >= 'A' && type[i] <= 'Z') || (type[i] >= 'a' && type[i] <= 'z'))) return plan;
                const uint8_t* data = v.P + pos + 8;
                const size_t whole = static_cast<size_t>(length) + 12;
                if (!header && (memcmp(type, "IHDR", 4) != 0 || length != 13)) return plan; // the header comes first
                header = true;
                bool keep = false;
                for (const char* k : kept) if (memcmp(type, k, 4) == 0) keep = true;
                if (memcmp(type, "IDAT", 4) == 0) pixels = true;
                if (memcmp(type, "iCCP", 4) == 0) plan.Found(MetaKind::ColorProfile, L"", whole, true);
                if (!keep)
                {
                    const bool isText = memcmp(type, "tEXt", 4) == 0 || memcmp(type, "zTXt", 4) == 0 || memcmp(type, "iTXt", 4) == 0;
                    if (isText)
                    {
                        size_t key = 0;
                        while (key < length && key < 79 && data[key] != 0) key++; // the keyword ends at a zero byte
                        const std::wstring keyword = Clean(data, key);
                        if (keyword == L"XML:com.adobe.xmp") plan.Found(MetaKind::Xmp, L"", whole);
                        else
                        {
                            std::wstring value = keyword;
                            if (memcmp(type, "tEXt", 4) == 0 && key + 1 < length) value += L": " + Clean(data + key + 1, length - key - 1);
                            if (value.size() > 120) value.resize(120);
                            plan.Found(MetaKind::Text, value, whole);
                        }
                    }
                    else if (memcmp(type, "tIME", 4) == 0)
                    {
                        wchar_t when[40] = L"";
                        if (length == 7) swprintf_s(when, L"%04d-%02d-%02d %02d:%02d:%02d", data[0] << 8 | data[1], data[2], data[3], data[4], data[5], data[6]);
                        plan.Found(MetaKind::Time, when, whole);
                    }
                    else if (memcmp(type, "eXIf", 4) == 0)
                    {
                        std::vector<uint8_t> bare;
                        keep = ChunkExif(plan, data, length, whole, bare);
                        if (!keep && !bare.empty())
                        {
                            // the chunk that goes was turning the picture: one with only the orientation takes its place
                            std::vector<uint8_t> chunk{ 0, 0, 0, static_cast<uint8_t>(bare.size()), 'e', 'X', 'I', 'f' };
                            chunk.insert(chunk.end(), bare.begin(), bare.end());
                            const uint32_t crc = Crc(chunk.data() + 4, chunk.size() - 4);
                            for (int shift = 24; shift >= 0; shift -= 8) chunk.push_back(static_cast<uint8_t>(crc >> shift));
                            if (plan.Pieces.size() >= MaxPieces) { plan.TooMany = true; break; }
                            plan.Pieces.push_back({ pos, whole, true, std::move(chunk) });
                            pos += whole;
                            continue;
                        }
                    }
                    else plan.Found(MetaKind::Other, Clean(v.P + pos + 4, 4), whole);
                }
                plan.Add(pos, whole, keep);
                pos += whole;
                if (memcmp(type, "IEND", 4) == 0) { ended = true; break; }
            }
            if (plan.TooMany || !ended || !pixels) return plan;
            if (pos < v.N) { plan.Found(MetaKind::Trailing, L"", v.N - pos); plan.Add(pos, v.N - pos, false); }
            plan.Support = Support::Yes;
            return plan;
        }

        // ---------- GIF ----------

        /// Skips a chain of sub-blocks (a size byte, that many bytes, until a size of zero). False when it runs past the end.
        bool SubBlocks(const Span& v, size_t& pos)
        {
            for (;;)
            {
                if (!v.Has(pos, 1)) return false;
                const size_t size = v.P[pos++];
                if (size == 0) return true;
                pos += size; // past the end: the next turn's check says so before anything is read
            }
        }

        /// A GIF's blocks. Kept: the pictures, their timing, text drawn as part of the picture, the animation's loop count and a
        /// color profile. Dropped: comments, XMP and every other application block, and whatever follows the end.
        Plan WalkGif(const Span& v)
        {
            Plan plan;
            if (!v.Has(0, 13)) return plan;
            size_t pos = 13;
            if (v.P[10] & 0x80) pos += static_cast<size_t>(3) << ((v.P[10] & 7) + 1); // the global color table
            if (!v.Has(pos, 0)) return plan;
            plan.Add(0, pos, true);
            bool picture = false, ended = false;
            while (pos < v.N && !plan.TooMany)
            {
                const size_t start = pos;
                const uint8_t kind = v.P[pos++];
                if (kind == 0x3B) { plan.Add(start, 1, true); ended = true; break; }
                if (kind == 0x2C)
                {
                    if (!v.Has(pos, 9)) return plan;
                    const uint8_t packed = v.P[pos + 8];
                    pos += 9;
                    if (packed & 0x80) pos += static_cast<size_t>(3) << ((packed & 7) + 1); // its own color table
                    if (!v.Has(pos, 1)) return plan;
                    pos++; // the code size
                    if (!SubBlocks(v, pos)) return plan;
                    plan.Add(start, pos - start, true);
                    picture = true;
                }
                else if (kind == 0x21)
                {
                    if (!v.Has(pos, 1)) return plan;
                    const uint8_t label = v.P[pos++];
                    const size_t body = pos;
                    if (!SubBlocks(v, pos)) return plan;
                    const size_t whole = pos - start;
                    bool keep = label == 0xF9 || label == 0x01; // timing and transparency; text that is drawn
                    if (label == 0xFE) plan.Found(MetaKind::Comment, v.P[body] ? Clean(v.P + body + 1, v.P[body]) : L"", whole);
                    else if (label == 0xFF)
                    {
                        const Span app{ v.P + body, pos - body };
                        if (app.Starts(0, "\x0BNETSCAPE2.0", 12) || app.Starts(0, "\x0B" "ANIMEXTS1.0", 12)) keep = true; // how many times it loops
                        else if (app.Starts(0, "\x0BICCRGBG1012", 12)) { keep = true; plan.Found(MetaKind::ColorProfile, L"", whole, true); }
                        else if (app.Starts(0, "\x0BXMP DataXMP", 12)) plan.Found(MetaKind::Xmp, L"", whole);
                        else plan.Found(MetaKind::Other, app.Has(1, 11) && app.P[0] == 11 ? Clean(app.P + 1, 11) : L"", whole);
                    }
                    else if (!keep) plan.Found(MetaKind::Other, L"", whole);
                    plan.Add(start, whole, keep);
                }
                else return plan;
            }
            if (plan.TooMany || !ended || !picture) return plan;
            if (pos < v.N) { plan.Found(MetaKind::Trailing, L"", v.N - pos); plan.Add(pos, v.N - pos, false); }
            plan.Support = Support::Yes;
            return plan;
        }

        // ---------- WebP ----------

        /// A WebP's chunks. Kept: the header, the picture and its transparency, the animation and its frames, the color profile.
        /// Dropped: EXIF, XMP, every chunk this list doesn't name, and whatever follows the container's end. Strip then corrects
        /// the container's size and clears the header's "has EXIF" and "has XMP" flags.
        Plan WalkWebp(const Span& v)
        {
            static const char* const kept[] = { "VP8 ", "VP8L", "VP8X", "ALPH", "ANIM", "ANMF", "ICCP" };
            Plan plan;
            if (!v.Has(0, 12)) return plan;
            const uint32_t riff = static_cast<uint32_t>(v.P[4]) | static_cast<uint32_t>(v.P[5]) << 8 | static_cast<uint32_t>(v.P[6]) << 16 | static_cast<uint32_t>(v.P[7]) << 24;
            if (riff < 4 || !v.Has(8, riff)) return plan;
            const size_t end = 8 + static_cast<size_t>(riff);
            plan.Add(0, 12, true);
            size_t pos = 12;
            bool picture = false;
            while (pos < end && !plan.TooMany)
            {
                if (end - pos < 8) return plan;
                const uint32_t size = static_cast<uint32_t>(v.P[pos + 4]) | static_cast<uint32_t>(v.P[pos + 5]) << 8 | static_cast<uint32_t>(v.P[pos + 6]) << 16 | static_cast<uint32_t>(v.P[pos + 7]) << 24;
                if (size > end - pos - 8) return plan;
                size_t whole = 8 + static_cast<size_t>(size);
                if ((size & 1) && whole < end - pos) whole++; // data of odd size is followed by a padding byte (missing only at the very end)
                const char* type = reinterpret_cast<const char*>(v.P + pos);
                for (int i = 0; i < 4; i++) if (type[i] < 0x20 || type[i] > 0x7E) return plan;
                bool keep = false;
                for (const char* k : kept) if (memcmp(type, k, 4) == 0) keep = true;
                if (memcmp(type, "VP8X", 4) == 0 && (pos != 12 || size < 10)) return plan; // the extended header is first or nowhere
                if (memcmp(type, "VP8 ", 4) == 0 || memcmp(type, "VP8L", 4) == 0 || memcmp(type, "ANMF", 4) == 0) picture = true;
                if (memcmp(type, "ICCP", 4) == 0) plan.Found(MetaKind::ColorProfile, L"", whole, true);
                if (!keep)
                {
                    if (memcmp(type, "EXIF", 4) == 0)
                    {
                        const Span p{ v.P + pos + 8, size };
                        const size_t skip = p.Starts(0, "Exif\0\0", 6) ? 6 : 0; // some writers repeat JPEG's prefix
                        std::vector<uint8_t> bare;
                        keep = ChunkExif(plan, p.P + skip, p.N - skip, whole, bare);
                        if (!keep && !bare.empty())
                        {
                            std::vector<uint8_t> chunk{ 'E', 'X', 'I', 'F', static_cast<uint8_t>(bare.size()), 0, 0, 0 }; // an even size: no padding byte
                            chunk.insert(chunk.end(), bare.begin(), bare.end());
                            if (plan.Pieces.size() >= MaxPieces) { plan.TooMany = true; break; }
                            plan.Pieces.push_back({ pos, whole, true, std::move(chunk) });
                            pos += whole;
                            continue;
                        }
                    }
                    else if (memcmp(type, "XMP ", 4) == 0) plan.Found(MetaKind::Xmp, L"", whole);
                    else plan.Found(MetaKind::Other, Clean(v.P + pos, 4), whole);
                }
                plan.Add(pos, whole, keep);
                pos += whole;
            }
            if (plan.TooMany || !picture) return plan;
            if (end < v.N) { plan.Found(MetaKind::Trailing, L"", v.N - end); plan.Add(end, v.N - end, false); }
            plan.Support = Support::Yes;
            return plan;
        }

        /// TIFF: its own directories are the metadata's structure, so the panel lists what is there and nothing is removed.
        Plan WalkTiff(const Span& v)
        {
            Plan plan;
            ExifInfo x;
            ReportExif(plan, v.P, v.N, 0, x);
            if (!plan.Items.empty()) plan.Items.erase(plan.Items.begin()); // the "EXIF block" line: here the whole file is one
            plan.Orientation = x.Orientation;
            plan.Support = Support::Unsupported;
            return plan;
        }

        Plan Walk(Format format, const uint8_t* data, size_t size)
        {
            const Span v{ data, size };
            Plan plan;
            switch (format)
            {
                case Format::Jpeg: plan = WalkJpeg(v); break;
                case Format::Png: plan = WalkPng(v); break;
                case Format::Gif: plan = WalkGif(v); break;
                case Format::Webp: plan = WalkWebp(v); break;
                case Format::Tiff: plan = WalkTiff(v); break;
                case Format::Bmp: case Format::Ico: plan.Support = Support::NoMetadata; break;
                default: plan.Support = Support::Unsupported; break;
            }
            if (plan.Support != Support::Yes && format != Format::Tiff) { plan.Items.clear(); plan.MoreItems = 0; } // a file that couldn't be followed lists nothing
            return plan;
        }

        bool Removable(const Plan& plan)
        {
            if (plan.MoreItems > 0) return true;
            for (const auto& item : plan.Items) if (!item.Kept) return true;
            return false;
        }
    }

    Format Sniff(const uint8_t* data, size_t size)
    {
        const Span v{ data, size };
        if (v.Starts(0, "\xFF\xD8\xFF", 3)) return Format::Jpeg;
        if (v.Starts(0, "\x89PNG\r\n\x1A\n", 8)) return Format::Png;
        if (v.Starts(0, "GIF87a", 6) || v.Starts(0, "GIF89a", 6)) return Format::Gif;
        if (v.Starts(0, "RIFF", 4) && v.Starts(8, "WEBP", 4)) return Format::Webp;
        if (v.Starts(0, "BM", 2)) return Format::Bmp;
        if (v.Starts(0, "II*\0", 4) || v.Starts(0, "MM\0*", 4)) return Format::Tiff;
        if (v.Starts(4, "ftyp", 4))
        {
            if (v.Starts(8, "avif", 4) || v.Starts(8, "avis", 4)) return Format::Avif;
            for (const char* brand : { "heic", "heix", "hevc", "hevx", "heim", "heis", "mif1", "msf1" }) if (v.Starts(8, brand, 4)) return Format::Heif;
        }
        if (v.Starts(0, "\0\0\1\0", 4)) return Format::Ico;
        return Format::Unknown;
    }

    const wchar_t* FormatName(Format format)
    {
        static const wchar_t* const names[] = { L"unknown", L"JPEG", L"PNG", L"GIF", L"WebP", L"BMP", L"TIFF", L"HEIF", L"AVIF", L"ICO" };
        return names[static_cast<int>(format)];
    }

    const wchar_t* KindName(MetaKind kind)
    {
        static const wchar_t* const names[] = { L"exif", L"camera", L"date", L"gps", L"software", L"author", L"thumbnail", L"orientation", L"colorprofile", L"xmp", L"iptc", L"comment", L"text", L"time", L"trailing", L"other" };
        return names[static_cast<int>(kind)];
    }

    std::vector<uint8_t> OrientationExif(int orientation)
    {
        if (orientation < 1 || orientation > 8) return {};
        return { 'E', 'x', 'i', 'f', 0, 0,
                 'M', 'M', 0, 42, 0, 0, 0, 8,                                       // big-endian TIFF, the directory at 8
                 0, 1,                                                              // one field:
                 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, static_cast<uint8_t>(orientation), 0, 0, // Orientation, one SHORT
                 0, 0, 0, 0 };                                                      // no next directory
    }

    bool MetaReport::Removable() const
    {
        if (Support != Support::Yes) return false;
        if (MoreItems > 0) return true;
        for (const auto& item : Items) if (!item.Kept) return true;
        return false;
    }

    MetaReport Scan(const uint8_t* data, size_t size)
    {
        MetaReport report;
        if (!data || size == 0 || size > MaxFileBytes) return report;
        report.Format = Sniff(data, size);
        try
        {
            Plan plan = Walk(report.Format, data, size);
            report.Support = plan.Support;
            report.Items = std::move(plan.Items);
            report.MoreItems = plan.MoreItems;
            report.Orientation = plan.Orientation;
        }
        catch (const std::exception&) { report.Support = Support::Damaged; report.Items.clear(); report.MoreItems = 0; } // no memory for the list
        return report;
    }

    StripResult Strip(const uint8_t* data, size_t size, std::vector<uint8_t>& out)
    {
        out.clear();
        if (!data || size == 0 || size > MaxFileBytes) return StripResult::Unsupported;
        try
        {
            const Format format = Sniff(data, size);
            const Plan plan = Walk(format, data, size);
            if (plan.Support == Support::Damaged) return StripResult::Damaged;
            if (plan.Support != Support::Yes) return StripResult::Unsupported;
            if (!Removable(plan)) return StripResult::Nothing;
            out.reserve(size);
            for (const Piece& piece : plan.Pieces)
            {
                if (!piece.Replace.empty()) out.insert(out.end(), piece.Replace.begin(), piece.Replace.end());
                else if (piece.Keep) out.insert(out.end(), data + piece.Offset, data + piece.Offset + piece.Length);
            }
            if (format == Format::Webp && out.size() >= 12)
            {
                const uint32_t riff = static_cast<uint32_t>(out.size() - 8);
                out[4] = static_cast<uint8_t>(riff); out[5] = static_cast<uint8_t>(riff >> 8); out[6] = static_cast<uint8_t>(riff >> 16); out[7] = static_cast<uint8_t>(riff >> 24);
                if (out.size() >= 21 && memcmp(out.data() + 12, "VP8X", 4) == 0)
                {
                    out[20] &= static_cast<uint8_t>(~0x0C);    // the "has EXIF" and "has XMP" flags
                    if (plan.Orientation > 1) out[20] |= 0x08; // the orientation's block is still there
                }
            }
            // The result is read the way any file is: only a file with nothing left to remove is a success.
            const Plan after = Walk(format, out.data(), out.size());
            const auto turned = [](int orientation) { return orientation > 1 ? orientation : 1; }; // none and 1 both mean "as stored"
            if (after.Support != Support::Yes || Removable(after) || turned(after.Orientation) != turned(plan.Orientation)) { out.clear(); return StripResult::Damaged; }
            return StripResult::Ok;
        }
        catch (const std::exception&) { out.clear(); return StripResult::Damaged; }
    }
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
extern "C" int KosPhotosScan(const unsigned char* data, int size, wchar_t* out, int outLength)
{
    using namespace KosPhotos;
    static const wchar_t* const support[] = { L"yes", L"nometadata", L"unsupported", L"damaged" };
    const MetaReport r = Scan(data, size < 0 ? 0 : static_cast<size_t>(size));
    std::wstring text = std::wstring(FormatName(r.Format)) + L"|" + support[static_cast<int>(r.Support)] + L"|" + std::to_wstring(r.Orientation) + L"|" + std::to_wstring(r.MoreItems) + L"\n";
    for (const auto& item : r.Items)
        text += std::wstring(KindName(item.Kind)) + L"|" + (item.Kept ? L"kept" : L"found") + L"|" + std::to_wstring(item.Bytes) + L"|" + item.Value + L"\n";
    if (!out || outLength <= 0 || text.size() >= static_cast<size_t>(outLength)) return -1;
    wmemcpy(out, text.c_str(), text.size() + 1);
    return static_cast<int>(text.size());
}

extern "C" int KosPhotosStrip(const unsigned char* data, int size, unsigned char* out, int capacity, int* outSize)
{
    std::vector<uint8_t> result;
    const auto r = KosPhotos::Strip(data, size < 0 ? 0 : static_cast<size_t>(size), result);
    if (outSize) *outSize = static_cast<int>(result.size());
    if (r == KosPhotos::StripResult::Ok)
    {
        if (!out || capacity < 0 || result.size() > static_cast<size_t>(capacity)) return -1;
        memcpy(out, result.data(), result.size());
    }
    return static_cast<int>(r);
}
#endif
