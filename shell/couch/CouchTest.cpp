// Test only, built into KosCouchCore.dll and never into KosCouch.exe: the model driven by a script, and the scene a script leaves
// drawn to a PNG with the boxes of what can be pressed, for the xUnit tests and for the captures put beside the preview.
#include <windows.h>
#include <objbase.h>
#include <cmath>
#include <cstdio>
#include "CouchCore.h"
#include "CouchDraw.h"
#include "Text.h"
#include "SteamOverlay.h"
#include "../start/StartCore.h"

using namespace KosCouch;

namespace
{
    int Copy(const std::wstring& text, wchar_t* out, int outLength)
    {
        if (!out || static_cast<int>(text.size()) >= outLength) return -1;
        wmemcpy(out, text.c_str(), text.size() + 1);
        return static_cast<int>(text.size());
    }

    std::wstring Said(const Action& a)
    {
        static const wchar_t* const names[] = { L"None", L"Play", L"Back", L"CloseGame", L"ForceClose", L"Volume", L"Mute", L"Output", L"Gamemode", L"Profile", L"Power",
            L"Exit", L"Favorite", L"GameBarClose", L"GameBarRemove", L"Captures", L"OpenCapture", L"Where", L"Hdr", L"DisplayKeep", L"DisplayBack", L"Sounds", L"OpenSound",
            L"ClipPlay", L"ClipSeek", L"Tv", L"TvScreens", L"TvSetup", L"Hide", L"Sheet", L"GameSet", L"GameCaptures", L"Light", L"PadTest", L"KeyLayout", L"SteamOverlay", L"SteamBusy" };
        static_assert(std::size(names) == static_cast<size_t>(Act::SteamBusy) + 1, "a name for each thing asked"); // read by the number
        std::wstring text = names[static_cast<int>(a.What)];
        if (!a.Text.empty()) text += L" " + a.Text;
        if (a.What == Act::Volume || a.What == Act::Mute || a.What == Act::Gamemode || a.What == Act::Profile || a.What == Act::Where || a.What == Act::Hdr || a.What == Act::Sounds
            || a.What == Act::OpenSound || a.What == Act::ClipSeek || a.What == Act::Tv || a.What == Act::Light || a.What == Act::PadTest || a.What == Act::KeyLayout || a.What == Act::SteamOverlay)
            text += L" " + std::to_wstring(a.Value);
        return text;
    }

    /// The moves' names in the scripts and the answers, in Moved's order.
    const wchar_t* const MoveNames[] = { L"scroll", L"focus", L"open", L"page", L"tint", L"note", L"toast" };

    /// Calls each(command, rest, line) for every line of a script: the command is the line's first word, rest what follows it.
    template <class Each> void Lines(const std::wstring& script, Each each)
    {
        for (size_t at = 0; at <= script.size();)
        {
            auto end = script.find(L'\n', at);
            if (end == std::wstring::npos) end = script.size();
            const auto line = script.substr(at, end - at);
            at = end + 1;
            const auto space = line.find(L' ');
            each(line.substr(0, space), space == std::wstring::npos ? std::wstring() : line.substr(space + 1), line);
        }
    }

    std::wstring Dump(const State& s)
    {
        static const wchar_t* const screens[] = { L"Games", L"Detail", L"Controls", L"Captures", L"Viewer" }, * const zones[] = { L"Hero", L"Filters", L"Grid" },
            * const notes[] = { L"None", L"GameBar", L"Stuck", L"Display", L"TvSetup", L"Alerts", L"Pads", L"PadTest", L"SteamOverlay" }, * const glyphs[] = { L"A", L"B", L"X", L"Y", L"Tabs", L"Logo", L"|" },
            * const controls[] = { L"Volume", L"Mute", L"Output", L"Gamemode", L"Profile", L"Where", L"Hdr", L"Sleep", L"Restart", L"Shutdown", L"Lock", L"Desktop", L"Sounds", L"OpenSound",
                L"Tv", L"TvSetup", L"Alerts", L"Pads" },
            * const cues[] = { L"None", L"Move", L"Select", L"Back", L"Tab", L"Deny", L"Notice", L"Open", L"Close", L"OpenDeep" };
        static_assert(std::size(controls) == ControlCount && std::size(cues) == CueCount, "a name for each control and each sound"); // read by the number
        std::wstring filters, list, hints, captures;
        // each capture as its file name, c or s, and a clip's length as shown
        for (const auto& c : s.Captures) captures += (captures.empty() ? L"" : L",") + CaptureName(c) + (c.Clip ? L"|c|" : L"|s|") + ClipLength(c.Seconds);
        for (const auto& f : Filters(s)) filters += (filters.empty() ? L"" : L",") + (f.empty() ? std::wstring(L"all") : f);
        for (const int i : List(s)) list += (list.empty() ? L"" : L",") + s.Games[i].Id;
        for (const auto& h : Hints(s)) hints += (hints.empty() ? L"" : L",") + std::wstring(glyphs[static_cast<int>(h.What)]) + L":" + h.Text;
        std::wstring sets, rows;
        if (PageOn(s))
        {
            for (int i = 0; i < SheetSettings; i++) sets += (i ? L"|" : L"") + SettingText(s, i) + (SettingGrey(s, i) ? L"(grey)" : L"");
            for (const auto& one : s.Page.Sessions) rows += (rows.empty() ? L"" : L"|") + SessionText(one, 0);
        }
        const auto last = Continue(s);
        const auto n = [](long long v) { return std::to_wstring(v); };
        // the controller test as the six axes, the buttons down, the
        // buttons seen and, once measured, the rest's eight numbers after a semicolon
        std::wstring test;
        if (s.Test.Live)
        {
            const auto& t = s.Test;
            test = n(t.Lx) + L"," + n(t.Ly) + L"," + n(t.Rx) + L"," + n(t.Ry) + L"," + n(t.L2) + L"," + n(t.R2) + L"," + n(t.Buttons) + L"," + n(t.Seen);
            for (int i = 0; t.Rested && i < 8; i++) test += (i ? L"," : L";") + n(t.Rest[i]);
        }
        return L"screen=" + std::wstring(screens[static_cast<int>(s.On)]) + L" zone=" + zones[static_cast<int>(s.In)] + L" gi=" + n(s.Gi) + L" fi=" + n(s.Fi) + L" hi=" + n(s.Hi)
            + L" di=" + n(s.Di) + L" ci=" + n(s.Ci) + L" control=" + controls[s.Ci] + L" held=" + n(s.Held) + L" ni=" + n(s.Ni) + L" filter=" + (s.Filter.empty() ? L"all" : s.Filter) + L" detail=" + s.Detail
            + L" note=" + notes[static_cast<int>(s.Note)] + L" hero=" + n(HeroOn(s)) + L" continue=" + (last ? last->Id : L"") + L" running=" + (s.Running ? s.Now.Id + L"@" + n(s.Since) : L"")
            + L" volume=" + n(s.Volume) + L" muted=" + n(s.Muted) + L" gamemode=" + n(s.Gamemode) + L" profile=" + n(s.Profile) + L" out=" + n(s.Out) + L" battery=" + n(s.Battery)
            + L" percent=" + n(s.Percent) + L" pad=" + (s.Icons == Pad::PlayStation ? L"ps" : L"xbox") + L" where=" + n(s.Where) + L" screens=" + n(s.Screens)
            + L" hdr=" + n(s.Hdr) + L" seconds=" + n(s.Seconds) + L" sounds=" + n(s.Sounds) + L" opensound=" + n(s.OpenDeep) + L" cue=" + cues[static_cast<int>(Audible(s))] + L" ki=" + n(s.Ki)
            + L" viewing=" + (s.On == Screen::Viewer ? CaptureName({ s.Viewing }) : L"") + L" captures=" + captures
            + L" scroll=" + n(static_cast<long long>(ScrollY(s)))
            // phase 26d: TV mode and its setup, how many notices (the newest's text is the step's corner=)
            + L" tv=" + n(s.Tv) + L" tvconf=" + n(s.TvConfigured) + L" tvstart=" + n(s.TvAtStart) + L" tvthen=" + n(s.TvThen) + L" ti=" + n(s.Ti)
            + L" tvscreen=" + n(s.TvScreen) + L" tvscreens=" + n(static_cast<long long>(s.TvScreens.size())) + L" tvoutput=" + n(s.TvOutput) + L" tvhdr=" + n(s.TvHdr)
            + L" alerts=" + n(static_cast<long long>(s.Alerts.size())) + L" dim=" + n(s.Dim)
            + L" keys=" + n(s.Keys) + L" key=" + n(s.Key) + L" abc=" + n(s.Abc) + L" light=" + n(s.Light) + L"," + n(s.LightColor) + L" pi=" + n(s.Pi) + L" overlay=" + n(s.Overlay) + L" typing=" + n(FieldOpen(s)) + L" query=" + s.Query
            + L" test=" + test
            // the game's page: whose rows arrived, its settings as shown (and which are grey), its sessions' lines, a game's captures shown
            + L" page=" + (PageOn(s) ? s.Page.Id : L"") + L" sets=" + sets + L" rows=" + rows + L" frompage=" + (s.FromPage ? n(s.PageSession) : L"")
            + L" filters=" + filters + L" list=" + list + L" hints=" + hints;
    }

    /// One command a line: "feed <a line from the engine>", "press <button>", "tab <n>" (a click on that tab), "click <n> <left or
    /// right>" (a click on that control, on that side of it), "cols <n>", "capturecols <n>", "clip <played> <length> <paused>
    /// <failed>" (the viewer's clip, as the window would say it), "kept <found> <number> <found> <number>" (the window's own two
    /// settings as it reads them from the registry: Sounds, then OpenSound), "favorites <id>,<id>", "pt", "en", "dump".
    /// Each feed, press, click and dump adds a line to the answer.
    std::wstring Run(State& state, const std::wstring& script)
    {
        std::wstring out;
        Text::Portuguese = false;
        for (size_t at = 0; at <= script.size();)
        {
            auto end = script.find(L'\n', at);
            if (end == std::wstring::npos) end = script.size();
            const auto line = script.substr(at, end - at);
            at = end + 1;
            const auto space = line.find(L' ');
            const auto command = line.substr(0, space), rest = space == std::wstring::npos ? std::wstring() : line.substr(space + 1);
            if (command == L"feed")
            {
                const auto step = Feed(state, rest);
                out += L"feed changed=" + std::to_wstring(step.Changed) + L" show=" + std::to_wstring(step.Show) + L" hide=" + std::to_wstring(step.Hide) + L" quit=" + std::to_wstring(step.Quit)
                    + L" do=" + Said(step.Do) + L" verb=" + Verb(step.Do) + L" toast=" + (step.Toast ? step.Toast : L"")
                    + (step.Corner.empty() ? L"" : L" corner=" + step.Corner) + (step.Said.empty() ? L"" : L" said=" + step.Said) + L"\n";
            }
            else if (command == L"keyboard") state.Keys = false; // a real keyboard's key, as the window takes it
            else if (command == L"char") TypeChar(state, static_cast<wchar_t>(_wtoi(rest.c_str()))); // "char <code>": a key typed on a keyboard
            else if (command == L"press")
            {
                const auto step = Feed(state, L"pad\t" + rest);
                out += L"press do=" + Said(step.Do) + L" verb=" + Verb(step.Do) + L"\n";
            }
            else if (command == L"idle") // "idle <ms without a press> <ms after which it darkens> <1 in front, 0 behind>"
            {
                long long idle = 0, after = 0;
                int front = 0;
                swscanf_s(rest.c_str(), L"%lld %lld %d", &idle, &after, &front);
                out += L"idle dark=" + std::to_wstring(Idle(state, idle, after, front != 0)) + L"\n";
            }
            else if (command == L"tab")
            {
                const auto action = OpenTab(state, _wtoi(rest.c_str()));
                out += L"press do=" + Said(action) + L" verb=" + Verb(action) + L"\n";
            }
            else if (command == L"click")
            {
                const auto action = ClickControl(state, _wtoi(rest.c_str()), rest.find(L" right") != std::wstring::npos);
                out += L"press do=" + Said(action) + L" verb=" + Verb(action) + L"\n";
            }
            else if (command == L"steam") state.Overlay = _wtoi(rest.c_str()); // what the window read of Steam's overlay
            else if (command == L"cols") state.Cols = _wtoi(rest.c_str());
            else if (command == L"capturecols") state.CaptureCols = _wtoi(rest.c_str());
            else if (command == L"clip") // what the window says of the clip it plays: "clip <seconds played> <its length> <paused> <failed>"
            {
                int played = 0, length = 0, paused = 0, failed = 0;
                swscanf_s(rest.c_str(), L"%d %d %d %d", &played, &length, &paused, &failed);
                state.Clip = { played, length, paused != 0, failed != 0 };
            }
            else if (command == L"kept") // the window's own settings as the registry holds them: "kept <Sounds found> <its number> <OpenSound found> <its number>"
            {
                int soundsFound = 0, openingFound = 0;
                unsigned long sounds = 0, opening = 0;
                swscanf_s(rest.c_str(), L"%d %lu %d %lu", &soundsFound, &sounds, &openingFound, &opening);
                Kept(state, soundsFound != 0, sounds, openingFound != 0, opening);
            }
            else if (command == L"favorites")
            {
                state.Favorites.clear();
                for (size_t from = 0; from < rest.size();)
                {
                    auto comma = rest.find(L',', from);
                    if (comma == std::wstring::npos) comma = rest.size();
                    state.Favorites.push_back(rest.substr(from, comma - from));
                    from = comma + 1;
                }
            }
            else if (command == L"hidden") // "hidden <id>,<id>": the games hidden from the grid
            {
                state.Hidden.clear();
                for (size_t from = 0; from < rest.size();)
                {
                    auto comma = rest.find(L',', from);
                    if (comma == std::wstring::npos) comma = rest.size();
                    state.Hidden.push_back(rest.substr(from, comma - from));
                    from = comma + 1;
                }
            }
            else if (command == L"pt") Text::Portuguese = true;
            else if (command == L"en") Text::Portuguese = false;
            else if (command == L"dump") { Clamp(state); out += Dump(state) + L"\n"; }
        }
        return out;
    }
}

extern "C"
{
    /// Tests: the settings file SteamOverlay.h picks under a folder of the test's own, for the account Steam names (0: none).
    __declspec(dllexport) int KosCouchOverlayFile(const wchar_t* steam, unsigned long user, wchar_t* out, int outLength)
    {
        return Copy(SettingsFile(steam, user), out, outLength);
    }

    /// Tests: what SteamOverlay.h makes of Steam's folder as the registry holds it (empty: not used).
    __declspec(dllexport) int KosCouchOverlayFolder(const wchar_t* path, wchar_t* out, int outLength)
    {
        return Copy(SteamFolder(path), out, outLength);
    }

    /// Tests: what SteamOverlay.h reads of a file (1 on, 0 off, -2 not one it reads).
    __declspec(dllexport) int KosCouchOverlayRead(const wchar_t* file)
    {
        const auto bytes = ReadBytes(file);
        return bytes ? OverlayIn(*bytes) : -2;
    }

    /// Tests: the whole switch over a file of the test's own, with Steam played by the arguments: a game running, whether Steam
    /// closes when asked and opens again, and what it saves into the file as it closes (null: nothing). Returns OverlayResult;
    /// calls gets what was asked of Steam, in order.
    __declspec(dllexport) int KosCouchOverlaySwitch(const wchar_t* file, int on, int gameRunning, int closes, int starts, const char* saved, wchar_t* calls, int callsLength)
    {
        std::wstring asked;
        const Steam steam{ file,
            [&] { asked += L"game "; return gameRunning != 0; },
            [&]
            {
                asked += L"close ";
                if (saved)
                    if (FILE* out = nullptr; _wfopen_s(&out, file, L"wb") == 0 && out) { fputs(saved, out); fclose(out); }
                return closes != 0;
            },
            [&] { asked += L"start "; return starts != 0; } };
        const auto result = static_cast<int>(SwitchOverlay(steam, on != 0));
        Copy(asked, calls, callsLength);
        return result;
    }

    /// Tests: runs a script over a new state; returns the answer's length, -1 when out is too small.
    __declspec(dllexport) int KosCouchRun(const wchar_t* script, wchar_t* out, int outLength)
    {
        State state;
        return Copy(Run(state, script), out, outLength);
    }

    /// Tests and captures: the scene a script leaves on a screen of width x height (the columns are that screen's), drawn to a PNG.
    /// boxes receives a line per pressable part: "part index left top right bottom focus", in pixels (part: 0 tab, 1 hero button,
    /// 2 filter, 3 cover, 4 page button, 5 control, 6 notice button, 7 capture). Returns its length, -1 when boxes is too small, -2 when the
    /// drawing failed. The scene is the one at rest, but for what the script's own "scene" lines say: "scene <move> <thousandths>" (how
    /// far that move is: scroll, focus, open, page, tint, note, toast), "scene leaving <thousandths>" (how far the scene has gone after
    /// Play) and "scene from <thousandths> <game id>" (the glow the backdrop changes from: how strong, and whose).
    __declspec(dllexport) int KosCouchRender(const wchar_t* script, int width, int height, const wchar_t* png, const wchar_t* clock, long long now, int offsetMinutes,
                                             const wchar_t* toast, wchar_t* boxes, int boxesLength)
    {
        State state;
        state.Cols = Columns(static_cast<float>(width), static_cast<float>(height));
        state.CaptureCols = CaptureColumns(static_cast<float>(width), static_cast<float>(height));
        Run(state, script);
        Clamp(state);
        Scene scene;
        scene.S = &state;
        scene.Width = static_cast<float>(width);
        scene.Height = static_cast<float>(height);
        scene.Scroll = ScrollY(state);
        scene.Clock = clock ? clock : L"";
        scene.Toast = toast ? toast : L"";
        scene.Now = now;
        scene.Offset = offsetMinutes;
        Lines(script, [&](const std::wstring& command, const std::wstring& rest, const std::wstring&)
        {
            const auto space = rest.find(L' ');
            if (command != L"scene" || space == std::wstring::npos) return;
            const auto name = rest.substr(0, space);
            const float value = _wtoi(rest.c_str() + space + 1) / 1000.0f;
            if (name == L"leaving") scene.Leaving = value;
            else if (name == L"dim") scene.Dim = value;
            else if (name == L"corner") scene.Corner = rest.substr(space + 1);
            else if (name == L"from")
            {
                scene.GlowFrom = value;
                if (const auto id = rest.find(L' ', space + 1); id != std::wstring::npos) scene.BehindFrom = rest.substr(id + 1);
            }
            else for (int i = 0; i < static_cast<int>(Moved::Count); i++) if (name == MoveNames[i]) scene.Moves[i] = value;
        });
        std::vector<Box> drawn;
        const auto com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        bool ok = false;
        {
            Painter painter;
            ok = painter.Png(scene, png, &drawn);
        }
        if (SUCCEEDED(com)) CoUninitialize();
        if (!ok) return -2;
        std::wstring text;
        for (const auto& b : drawn)
            text += std::to_wstring(static_cast<int>(b.What)) + L" " + std::to_wstring(b.Index) + L" " + std::to_wstring(b.Left) + L" " + std::to_wstring(b.Top) + L" "
                + std::to_wstring(b.Right) + L" " + std::to_wstring(b.Bottom) + L" " + std::to_wstring(b.Focus) + L"\n";
        return Copy(text, boxes, boxesLength);
    }

    /// Tests: the moves a script leaves, followed after each of Run's commands as the window follows them. Its own commands: "at <ms>"
    /// (the clock), "animate 0|1", "front 0|1" (coming to the front as the window does: an opening that waits begins), "rest" (as
    /// when couch mode opens), "opening" (it opens behind another window), "toast" (one is shown), "leave" (Play was pressed) and
    /// "moves", which adds a line to the answer: "moving=<0|1>", each move's "<name>=<thousandths>" (scroll, focus, open, page, tint,
    /// note, toast), "y=<the page's push, rounded>", "leaving=<thousandths>", "glow=<thousandths>" and "from=<game id>" (the glow the
    /// backdrop changes from). Returns the answer's length, -1 when out is too small.
    __declspec(dllexport) int KosCouchMoves(const wchar_t* script, wchar_t* out, int outLength)
    {
        State state;
        Motion motion;
        Rest(motion, state);
        double now = 0;
        bool animate = true, front = true;
        std::wstring text;
        Lines(script, [&](const std::wstring& command, const std::wstring& rest, const std::wstring& line)
        {
            if (command == L"at") now = _wtof(rest.c_str());
            else if (command == L"animate") animate = rest == L"1";
            else if (command == L"front")
            {
                front = rest == L"1";
                if (front) Fronted(motion, now);
            }
            else if (command == L"rest") { Clamp(state); Rest(motion, state); }
            else if (command == L"opening") Opening(motion, now);
            else if (command == L"toast") Begin(motion, Moved::Toast, now);
            else if (command == L"leave") Leave(motion, now);
            else if (command == L"moves")
            {
                const auto thousandths = [](float part) { return std::to_wstring(lround(part * 1000)); };
                text += L"moving=" + std::to_wstring(Moving(motion, now, animate, front));
                for (int i = 0; i < static_cast<int>(Moved::Count); i++)
                    text += std::wstring(L" ") + MoveNames[i] + L"=" + thousandths(Progress(motion, static_cast<Moved>(i), now, animate && front));
                text += L" y=" + std::to_wstring(lround(ScrollAt(motion, now, animate && front))) + L" leaving=" + thousandths(Leaving(motion, now))
                    + L" glow=" + thousandths(motion.GlowFrom) + L" from=" + motion.BehindFrom + L"\n";
            }
            else if (!line.empty())
            {
                Run(state, line);
                Clamp(state);
                Follow(motion, state, now, animate && front);
            }
        });
        return Copy(text, out, outLength);
    }

    /// Tests: DimAfterMs (phase 26d).
    __declspec(dllexport) long long KosCouchDimAfter(int minutes, long long windowsSeconds) { return DimAfterMs(minutes, windowsSeconds); }

    /// Tests: Columns.
    __declspec(dllexport) int KosCouchColumns(int width, int height) { return Columns(static_cast<float>(width), static_cast<float>(height)); }

    /// Tests: a menu sound's WAV file (WaveFile), by Cue's number; returns its size, and copies it when it fits. Nothing is played.
    __declspec(dllexport) int KosCouchWave(int cue, unsigned char* out, int outLength)
    {
        const auto file = WaveFile(static_cast<Cue>(cue));
        if (out && outLength >= static_cast<int>(file.size())) std::copy(file.begin(), file.end(), out);
        return static_cast<int>(file.size());
    }

    /// Tests: CaptureColumns.
    __declspec(dllexport) int KosCouchCaptureColumns(int width, int height) { return CaptureColumns(static_cast<float>(width), static_cast<float>(height)); }

    /// Tests: the favorites of KOS Start's config, one id a line; returns the length, -1 when out is too small.
    __declspec(dllexport) int KosCouchFavoriteIds(const wchar_t* startConfig, wchar_t* out, int outLength)
    {
        std::wstring text;
        for (const auto& id : FavoriteIds(startConfig)) text += id + L"\n";
        return Copy(text, out, outLength);
    }

    /// Tests: ToggleFavorite; result receives 1 (pinned), 0 (unpinned) or -1 (refused); out the config after it. Returns the length,
    /// -1 when out is too small.
    __declspec(dllexport) int KosCouchToggleFavorite(const wchar_t* startConfig, const wchar_t* id, int* result, wchar_t* out, int outLength)
    {
        std::wstring config = startConfig;
        *result = ToggleFavorite(config, id);
        return Copy(config, out, outLength);
    }

    /// Tests: ToggleHidden, then the hidden games of the config after it, one id a line; result receives 1 (hidden), 0 (shown again)
    /// or -1 (refused); config receives the config after it. Returns the ids' length, -1 when either is too small.
    __declspec(dllexport) int KosCouchToggleHidden(const wchar_t* startConfig, const wchar_t* id, int* result, wchar_t* config, int configLength, wchar_t* out, int outLength)
    {
        std::wstring after = startConfig;
        *result = *id ? ToggleHidden(after, id) : 0; // no id: only read
        // through KOS Start's own read and write too: what it keeps when it saves its pins
        after = KosStart::WriteConfig(KosStart::ParseConfig(after));
        if (Copy(after, config, configLength) < 0) return -1;
        std::wstring text;
        for (const auto& h : HiddenIds(after)) text += h + L"\n";
        return Copy(text, out, outLength);
    }

    /// Tests: When and (played < 0) Duration of -played minutes, in English or Portuguese; returns the length, -1 when out is too small.
    __declspec(dllexport) int KosCouchTime(long long played, long long now, int offsetMinutes, int portuguese, wchar_t* out, int outLength)
    {
        Text::Portuguese = portuguese != 0;
        const auto text = played < 0 ? Duration(static_cast<int>(-played)) : When(played, now, offsetMinutes);
        Text::Portuguese = false;
        return Copy(text, out, outLength);
    }
}
