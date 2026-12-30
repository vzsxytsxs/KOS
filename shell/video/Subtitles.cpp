#include "Subtitles.h"
#include <windows.h>
#include <algorithm>
#include <cstring>
#include <cwctype>

namespace KosVideo::Subtitles
{
    namespace
    {
        std::wstring From(unsigned codePage, DWORD flags, const char* bytes, size_t length)
        {
            const int n = MultiByteToWideChar(codePage, flags, bytes, static_cast<int>(length), nullptr, 0);
            std::wstring text(static_cast<size_t>(n > 0 ? n : 0), L'\0');
            if (n > 0) MultiByteToWideChar(codePage, flags, bytes, static_cast<int>(length), text.data(), n);
            return text;
        }

        std::wstring Utf16(const std::string& bytes, size_t at, bool bigEndian)
        {
            std::wstring text((bytes.size() - at) / 2, L'\0');
            for (size_t i = 0; i < text.size(); i++)
            {
                const auto a = static_cast<unsigned char>(bytes[at + 2 * i]), b = static_cast<unsigned char>(bytes[at + 2 * i + 1]);
                text[i] = static_cast<wchar_t>(bigEndian ? (a << 8) | b : (b << 8) | a);
            }
            return text;
        }

        /// "[hh:]mm:ss,mmm" (or '.') at `at`; -1 when it isn't one. Hours to 4 digits, the fraction any number of digits.
        int64_t ReadTime(const std::wstring& s, size_t& at)
        {
            while (at < s.size() && (s[at] == L' ' || s[at] == L'\t')) at++;
            int64_t parts[3]{};
            int count = 0;
            for (; count < 3; )
            {
                int64_t value = 0;
                size_t digits = 0;
                for (; at < s.size() && s[at] >= L'0' && s[at] <= L'9' && digits < 5; at++, digits++) value = value * 10 + (s[at] - L'0');
                if (!digits || digits > 4) return -1;
                parts[count++] = value;
                if (at >= s.size() || s[at] != L':') break;
                at++;
            }
            if (count < 2 || (at < s.size() && s[at] == L':')) return -1;
            int64_t ms = 0;
            if (at < s.size() && (s[at] == L',' || s[at] == L'.'))
            {
                at++;
                for (int64_t scale = 100; at < s.size() && s[at] >= L'0' && s[at] <= L'9'; at++, scale /= 10) ms += (s[at] - L'0') * scale;
            }
            const int64_t h = count == 3 ? parts[0] : 0, m = parts[count - 2], sec = parts[count - 1];
            if (m > 59 || sec > 59) return -1;
            return ((h * 60 + m) * 60 + sec) * 1000 + ms;
        }

        bool Timing(const std::wstring& line, int64_t& from, int64_t& to)
        {
            const size_t arrow = line.find(L"-->");
            if (arrow == std::wstring::npos) return false;
            size_t at = 0;
            from = ReadTime(line, at);
            while (at < line.size() && (line[at] == L' ' || line[at] == L'\t')) at++;
            if (from < 0 || at != arrow) return false;
            at = arrow + 3;
            to = ReadTime(line, at); // what follows (VTT's position settings) is left
            return to >= 0;
        }

        /// The cue's text without its markup: <i> and <b> become runs, every other tag and ASS "{\...}" goes, entities are read.
        void Plain(const std::wstring& raw, Cue& cue)
        {
            std::wstring& out = cue.Text;
            int italic = 0, bold = 0;
            uint32_t italicAt = 0, boldAt = 0;
            const auto length = [&] { return static_cast<uint32_t>(out.size()); };
            const auto add = [&](const Run& run) { if (cue.Runs.size() < MaxRuns) cue.Runs.push_back(run); };
            // Searched once per opening: a line of thousands of '<' with no '>' must not cost a search each.
            size_t angle = raw.find(L'>'), brace = raw.find(L'}'), eol = raw.find(L'\n');
            for (size_t i = 0; i < raw.size() && out.size() < MaxCueText; i++)
            {
                const wchar_t c = raw[i];
                if (c == L'<' && i + 1 < raw.size() && (raw[i + 1] == L'/' || iswalnum(raw[i + 1])))
                {
                    while (angle != std::wstring::npos && angle < i) angle = raw.find(L'>', i);
                    while (eol != std::wstring::npos && eol < i) eol = raw.find(L'\n', i);
                    if (angle != std::wstring::npos && eol > angle)
                    {
                        const bool closing = raw[i + 1] == L'/';
                        size_t at = i + (closing ? 2 : 1);
                        std::wstring name;
                        for (; at < angle && iswalnum(raw[at]) && name.size() < 8; at++) name += static_cast<wchar_t>(towlower(raw[at]));
                        if (name == L"i")
                        {
                            if (!closing) { if (!italic++) italicAt = length(); }
                            else if (italic && !--italic && length() > italicAt) add({ italicAt, length() - italicAt, true, false });
                        }
                        else if (name == L"b")
                        {
                            if (!closing) { if (!bold++) boldAt = length(); }
                            else if (bold && !--bold && length() > boldAt) add({ boldAt, length() - boldAt, false, true });
                        }
                        i = angle;
                        continue;
                    }
                }
                if (c == L'{' && i + 1 < raw.size() && raw[i + 1] == L'\\')
                {
                    while (brace != std::wstring::npos && brace < i) brace = raw.find(L'}', i);
                    if (brace != std::wstring::npos) { i = brace; continue; }
                }
                if (c == L'&')
                {
                    static const struct { const wchar_t* Name; wchar_t Value; } entities[] = { { L"&amp;", L'&' }, { L"&lt;", L'<' }, { L"&gt;", L'>' }, { L"&quot;", L'"' }, { L"&nbsp;", L'\x00A0' }, { L"&lrm;", L'\x200E' }, { L"&rlm;", L'\x200F' } };
                    bool read = false;
                    for (const auto& e : entities)
                    {
                        const size_t n = wcslen(e.Name);
                        if (raw.compare(i, n, e.Name) == 0) { out += e.Value; i += n - 1; read = true; break; }
                    }
                    if (read) continue;
                }
                if (c == L'\n' && (out.empty() || out.back() == L'\n')) continue; // a line that was only markup
                if (c == L'\t') out += L' ';
                else if (c >= 0x20 || c == L'\n') out += c;
            }
            while (!out.empty() && (out.back() == L'\n' || out.back() == L' ')) out.pop_back();
            if (italic && length() > italicAt) add({ italicAt, length() - italicAt, true, false });
            if (bold && length() > boldAt) add({ boldAt, length() - boldAt, false, true });
            for (auto& run : cue.Runs) run.Length = run.Start < length() ? (std::min)(run.Length, length() - run.Start) : 0;
        }

        bool Digits(const std::wstring& s) { return !s.empty() && std::all_of(s.begin(), s.end(), [](wchar_t c) { return iswdigit(c) != 0; }); }
        bool Same(const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; }

        /// "pt", "pt-BR", "pt_BR", "por", "es-419", "zh-Hans": two or three letters, then parts of two to eight.
        bool LanguageTag(const std::wstring& tag)
        {
            size_t at = 0, part = 0;
            while (true)
            {
                size_t end = at;
                while (end < tag.size() && tag[end] < 128 && (part ? iswalnum(tag[end]) : iswalpha(tag[end]))) end++;
                if (end - at < 2 || end - at > (part ? 8u : 3u)) return false;
                if (end == tag.size()) return true;
                if (tag[end] != L'-' && tag[end] != L'_') return false;
                at = end + 1;
                part++;
            }
        }

        std::wstring Primary(const std::wstring& tag) { return tag.substr(0, tag.find_first_of(L"-_")); }
    }

    std::wstring Decode(const std::string& bytes, unsigned codePage)
    {
        if (bytes.empty()) return L"";
        if (bytes.compare(0, 3, "\xEF\xBB\xBF") == 0) return From(CP_UTF8, 0, bytes.data() + 3, bytes.size() - 3);
        if (bytes.compare(0, 2, "\xFF\xFE") == 0) return Utf16(bytes, 2, false);
        if (bytes.compare(0, 2, "\xFE\xFF") == 0) return Utf16(bytes, 2, true);
        if (bytes.size() >= 4 && bytes[0] && !bytes[1] && bytes[2] && !bytes[3]) return Utf16(bytes, 0, false);
        std::wstring text = From(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), bytes.size());
        if (!text.empty()) return text;
        if (!codePage) codePage = GetACP();
        // "UTF-8 everywhere" Windows: the old files that aren't UTF-8 are Western ones far more often than anything else
        return From(codePage == CP_UTF8 ? 1252 : codePage, 0, bytes.data(), bytes.size());
    }

    bool MakeCue(int64_t from, int64_t to, const std::wstring& raw, Cue& cue)
    {
        cue = { from, to, {}, {} };
        if (from < 0 || to <= from) return false;
        Plain(raw, cue);
        return !cue.Text.empty();
    }

    std::vector<Cue> Parse(const std::string& bytes, unsigned codePage)
    {
        std::vector<Cue> cues;
        if (bytes.size() > MaxBytes) return cues;
        const std::wstring text = Decode(bytes, codePage);
        size_t at = 0;
        const auto line = [&](std::wstring& out)
        {
            if (at >= text.size()) return false;
            size_t end = text.find_first_of(L"\r\n", at);
            if (end == std::wstring::npos) end = text.size();
            out.assign(text, at, end - at);
            at = end + (end + 1 < text.size() && text[end] == L'\r' && text[end + 1] == L'\n' ? 2 : 1);
            return true;
        };
        std::wstring current, raw, last;
        size_t lastAt = 0; // where `last` starts in `raw`: it may have been cut short there
        int64_t from = 0, to = 0;
        bool inCue = false;
        const auto end = [&]
        {
            Cue cue;
            if (inCue && cues.size() < MaxCues && MakeCue(from, to, raw, cue)) cues.push_back(std::move(cue));
            inCue = false;
            raw.clear();
            last.clear();
        };
        while (cues.size() < MaxCues && line(current))
        {
            int64_t a = 0, b = 0;
            if (current.find(L"-->") != std::wstring::npos)
            {
                // no empty line before it: the line just taken as text was this cue's number
                if (inCue && Digits(last)) raw.resize(lastAt);
                end();
                inCue = Timing(current, a, b);
                from = a;
                to = b;
            }
            else if (current.find_first_not_of(L" \t") == std::wstring::npos) end();
            else if (inCue)
            {
                last = current;
                if (raw.size() < 4 * MaxCueText) { lastAt = raw.size(); raw += current.substr(0, 4 * MaxCueText); raw += L'\n'; }
                else last.clear();
            }
        }
        end();
        std::stable_sort(cues.begin(), cues.end(), [](const Cue& x, const Cue& y) { return x.From < y.From; });
        return cues;
    }

    std::vector<Cue> Load(const wchar_t* path, unsigned codePage)
    {
        const HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) return {};
        std::vector<Cue> cues;
        LARGE_INTEGER size{};
        if (GetFileType(file) == FILE_TYPE_DISK && GetFileSizeEx(file, &size) && size.QuadPart > 0 && size.QuadPart <= static_cast<LONGLONG>(MaxBytes))
            try
            {
                std::string bytes(static_cast<size_t>(size.QuadPart), '\0');
                DWORD read = 0;
                if (ReadFile(file, bytes.data(), static_cast<DWORD>(bytes.size()), &read, nullptr))
                {
                    bytes.resize(read);
                    cues = Parse(bytes, codePage);
                }
            }
            catch (const std::exception&) { cues.clear(); } // whatever a file does, the handle is closed and the player goes on
        CloseHandle(file);
        return cues;
    }

    std::vector<size_t> ActiveAt(const std::vector<Cue>& cues, int64_t ms, int64_t delay)
    {
        const int64_t t = ms - delay;
        std::vector<size_t> on;
        // by start: nothing after the first cue that starts later can be on
        for (size_t i = 0; i < cues.size() && cues[i].From <= t && on.size() < MaxOnScreen; i++)
            if (t < cues[i].To) on.push_back(i);
        return on;
    }

    bool IsSubtitleName(const std::wstring& path)
    {
        const size_t n = path.size();
        return n > 4 && (Same(path.substr(n - 4), L".srt") || Same(path.substr(n - 4), L".vtt"));
    }

    std::vector<Found> Match(const std::wstring& video, const std::vector<std::wstring>& names, const std::wstring& language, const std::wstring& iso3)
    {
        const size_t dot = video.find_last_of(L'.');
        const std::wstring stem = dot == std::wstring::npos || dot == 0 ? video : video.substr(0, dot);
        std::vector<Found> found;
        for (const auto& name : names)
        {
            if (!IsSubtitleName(name) || name.size() < stem.size() + 4 || !Same(name.substr(0, stem.size()), stem)) continue;
            std::wstring middle = name.substr(stem.size(), name.size() - stem.size() - 4); // "" or ".pt-BR" or ".en.forced"
            if (!middle.empty())
            {
                if (middle[0] != L'.') continue;
                middle.erase(0, 1);
                if (!LanguageTag(middle.substr(0, middle.find(L'.')))) continue; // "film.2.srt" is another video's
            }
            found.push_back({ name, middle });
        }
        const auto rank = [&](const Found& f)
        {
            const std::wstring tag = f.Tag.substr(0, f.Tag.find(L'.'));
            if (tag.empty()) return 2;
            std::wstring wanted = language, given = tag;
            std::replace(given.begin(), given.end(), L'_', L'-');
            if (Same(given, wanted)) return 0;
            return Same(Primary(tag), Primary(language)) || Same(Primary(tag), iso3) ? 1 : 3;
        };
        std::sort(found.begin(), found.end(), [&](const Found& a, const Found& b)
        {
            const int x = rank(a), y = rank(b);
            return x != y ? x < y : CompareStringOrdinal(a.Path.c_str(), -1, b.Path.c_str(), -1, TRUE) == CSTR_LESS_THAN;
        });
        if (found.size() > MaxFiles) found.resize(MaxFiles);
        return found;
    }

    std::vector<Found> Beside(const std::wstring& video)
    {
        const size_t slash = video.find_last_of(L"\\/");
        if (slash == std::wstring::npos) return {};
        const std::wstring folder = video.substr(0, slash + 1), name = video.substr(slash + 1);
        std::vector<std::wstring> names;
        WIN32_FIND_DATAW data;
        const HANDLE find = FindFirstFileExW((folder + L"*").c_str(), FindExInfoBasic, &data, FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
        if (find != INVALID_HANDLE_VALUE)
        {
            do if (!(data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && IsSubtitleName(data.cFileName)) names.push_back(data.cFileName);
            while (names.size() < 10'000 && FindNextFileW(find, &data));
            FindClose(find);
        }
        wchar_t language[LOCALE_NAME_MAX_LENGTH] = L"", iso3[16] = L"";
        if (LCIDToLocaleName(MAKELCID(GetUserDefaultUILanguage(), SORT_DEFAULT), language, ARRAYSIZE(language), 0))
            GetLocaleInfoEx(language, LOCALE_SISO639LANGNAME2, iso3, ARRAYSIZE(iso3));
        std::vector<Found> found = Match(name, names, language, iso3);
        for (auto& f : found) f.Path = folder + f.Path;
        return found;
    }

    std::wstring Label(const Found& file)
    {
        const std::wstring name = file.Path.substr(file.Path.find_last_of(L"\\/") + 1);
        if (file.Tag.empty()) return name;
        const size_t dot = file.Tag.find(L'.');
        std::wstring tag = file.Tag.substr(0, dot), rest = dot == std::wstring::npos ? L"" : L" (" + file.Tag.substr(dot + 1) + L")";
        std::replace(tag.begin(), tag.end(), L'_', L'-');
        wchar_t full[128] = L"";
        if (IsValidLocaleName(tag.c_str()) && GetLocaleInfoEx(tag.c_str(), LOCALE_SNATIVEDISPLAYNAME, full, ARRAYSIZE(full)) > 1) return full + rest;
        return tag + rest;
    }

    Choice ReadChoice(const wchar_t* key)
    {
        Choice choice;
        DWORD value = 0, size = sizeof value;
        if (RegGetValueW(HKEY_CURRENT_USER, key, L"VideoSubtitleSize", RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value <= 2)
            choice.Size = static_cast<int>(value);
        size = sizeof value;
        choice.On = !(RegGetValueW(HKEY_CURRENT_USER, key, L"VideoSubtitles", RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value == 0);
        return choice;
    }

    bool SaveChoice(const Choice& choice, const wchar_t* key)
    {
        const DWORD size = static_cast<DWORD>((std::max)(0, (std::min)(2, choice.Size))), on = choice.On ? 1 : 0;
        return RegSetKeyValueW(HKEY_CURRENT_USER, key, L"VideoSubtitleSize", REG_DWORD, &size, sizeof size) == ERROR_SUCCESS &&
               RegSetKeyValueW(HKEY_CURRENT_USER, key, L"VideoSubtitles", REG_DWORD, &on, sizeof on) == ERROR_SUCCESS;
    }
}

#ifdef KOS_VIDEO_EXPORTS
namespace
{
    int Out(const std::wstring& text, wchar_t* out, int outLength)
    {
        if (!out || outLength < 0 || text.size() > static_cast<size_t>(outLength)) return -1;
        std::copy(text.begin(), text.end(), out);
        return static_cast<int>(text.size());
    }

    std::wstring Dump(const std::vector<KosVideo::Subtitles::Cue>& cues)
    {
        std::wstring all;
        for (const auto& cue : cues)
        {
            std::wstring text = cue.Text, italic, bold;
            std::replace(text.begin(), text.end(), L'\n', L'\x00B6');
            for (const auto& run : cue.Runs) (run.Italic ? italic : bold) += std::to_wstring(run.Start) + L"+" + std::to_wstring(run.Length) + L",";
            all += std::to_wstring(cue.From) + L"-" + std::to_wstring(cue.To) + L"|" + text + L"|" + italic + L"|" + bold + L"\n";
        }
        return all;
    }
}

using namespace KosVideo::Subtitles;

int KosVideoSubtitleParse(const char* bytes, int length, unsigned codePage, wchar_t* out, int outLength)
{
    return Out(Dump(Parse(std::string(bytes, static_cast<size_t>(length)), codePage)), out, outLength);
}

int KosVideoSubtitleLoad(const wchar_t* path, unsigned codePage, wchar_t* out, int outLength) { return Out(Dump(Load(path, codePage)), out, outLength); }

int KosVideoSubtitleActive(const char* bytes, int length, int64_t ms, int64_t delay, wchar_t* out, int outLength)
{
    std::wstring all;
    for (size_t i : ActiveAt(Parse(std::string(bytes, static_cast<size_t>(length)), 1252), ms, delay)) all += (all.empty() ? L"" : L",") + std::to_wstring(i);
    return Out(all, out, outLength);
}

int KosVideoSubtitleMatch(const wchar_t* video, const wchar_t* names, const wchar_t* language, const wchar_t* iso3, wchar_t* out, int outLength)
{
    std::vector<std::wstring> list;
    const std::wstring all = names;
    for (size_t at = 0, end; at < all.size(); at = end + 1)
    {
        end = (std::min)(all.find(L'\n', at), all.size());
        if (end > at) list.push_back(all.substr(at, end - at));
    }
    std::wstring text;
    for (const auto& f : Match(video, list, language, iso3)) text += f.Path + L"|" + f.Tag + L"\n";
    return Out(text, out, outLength);
}

int KosVideoReadSubtitleChoice(const wchar_t* key)
{
    if (!key || !*key) return -1;
    const Choice choice = ReadChoice(key);
    return choice.Size + (choice.On ? 10 : 0);
}

int KosVideoSaveSubtitleChoice(const wchar_t* key, int size, int on) { return key && *key && SaveChoice({ size, on != 0 }, key) ? 1 : 0; }
#endif
