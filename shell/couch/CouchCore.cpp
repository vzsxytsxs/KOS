#include <windows.h>
#include <algorithm>
#include <cmath>
#include <cwchar>
#include "CouchCore.h"
#include "Text.h"
#include "TextExtras.h"
#include "../start/StartCore.h"

namespace KosCouch
{
    namespace
    {
        /// The stores a filter is shown for, in the preview's order. A program the user added has no store: it is under "All" only.
        const wchar_t* const Stores[] = { L"Steam", L"Epic", L"GOG", L"EA", L"Ubisoft", L"Riot", L"Xbox", L"Battle.net", L"Rockstar", L"Minecraft" };

        /// Library ids are compared as KOS Start compares its pins: ignoring case.
        bool Same(const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; }
        int Count(size_t n) { return static_cast<int>(n); }

        std::vector<std::wstring> Split(const std::wstring& line)
        {
            std::vector<std::wstring> fields;
            for (size_t at = 0;;)
            {
                const auto tab = line.find(L'\t', at);
                fields.push_back(line.substr(at, tab == std::wstring::npos ? tab : tab - at));
                if (tab == std::wstring::npos) return fields;
                at = tab + 1;
            }
        }

        /// A whole number within [low, high]; false for anything else (the value is left alone).
        bool Number(const std::wstring& text, long long low, long long high, long long& value)
        {
            const size_t from = !text.empty() && text[0] == L'-' ? 1 : 0;
            if (text.size() == from || text.size() > 18) return false;
            long long v = 0;
            for (size_t i = from; i < text.size(); i++)
            {
                if (text[i] < L'0' || text[i] > L'9') return false;
                v = v * 10 + (text[i] - L'0');
            }
            if (from) v = -v;
            if (v < low || v > high) return false;
            value = v;
            return true;
        }

        /// To the games tab: with a game open behind, on "Back to the game" (the preview's "playing now").
        void ToGames(State& s)
        {
            s.On = Screen::Games;
            if (s.Running) { s.In = Zone::Hero; s.Hi = 0; }
        }

        /// A tab opened, in the top bar's order. Captures asks the engine for the list: it is read when the tab is opened.
        Action ToTab(State& s, int tab)
        {
            if (tab == 1) { s.On = Screen::Controls; s.Ci = 0; return {}; } // nothing is taken on another tab (Clamp)
            if (tab != 2) { ToGames(s); return {}; }
            s.On = Screen::Captures;
            s.Ki = 0;
            return { Act::Captures };
        }

        /// LB and RB go round the tabs, as the preview's do.
        Action Turn(State& s, Button b)
        {
            const int at = s.On == Screen::Controls ? 1 : s.On == Screen::Captures ? 2 : 0;
            return ToTab(s, (at + (b == Button::RB ? 1 : 2)) % 3);
        }

        /// TV mode's setup: up and down go through its rows (the TV, the sound, HDR, then Save and Cancel side by side); left and right
        /// change a row's value round and round, or go between the two buttons. Save sends the choice (a TV must be chosen first);
        /// Cancel and B close it unchanged.
        Action PressTvSetup(State& s, Button b)
        {
            const int screens = Count(s.TvScreens.size()), outputs = Count(s.Outputs.size());
            const int d = b == Button::Left ? -1 : b == Button::Right ? 1 : 0;
            switch (b)
            {
            case Button::Up: s.Ti = s.Ti >= 3 ? 2 : (std::max)(0, s.Ti - 1); break;
            case Button::Down: if (s.Ti < 3) s.Ti++; break;
            case Button::Left: case Button::Right:
                if (s.Ti == 0 && screens > 0) s.TvScreen = s.TvScreen < 0 ? 0 : (s.TvScreen + d + screens) % screens;
                else if (s.Ti == 1) s.TvOutput = (s.TvOutput + 1 + d + outputs + 1) % (outputs + 1) - 1; // -1 (leave it), then each output
                else if (s.Ti == 2) s.TvHdr = (s.TvHdr + d + 3) % 3;
                else if (s.Ti >= 3) s.Ti = d < 0 ? 3 : 4;
                break;
            case Button::A:
                if (s.Ti < 3) { s.Ti = 3; break; } // A on a row goes to Save
                if (s.Ti == 4) { s.Note = Notice::None; s.TvThen = false; break; }
                if (s.TvScreen < 0 || s.TvScreen >= screens) break; // no TV chosen: nothing to save
                s.Note = Notice::None;
                return { Act::TvSetup, std::to_wstring(s.TvScreen) + L"," + std::to_wstring(s.TvOutput < 0 ? 99 : s.TvOutput) + L"," + std::to_wstring(s.TvHdr) };
            case Button::B: case Button::Logo: s.Note = Notice::None; s.TvThen = false; break;
            default: break;
            }
            return {};
        }

        /// The controllers' card: up and down go through its rows; left and right change the light bar's mode and, with one
        /// colour, which (A the same as right, for the mouse); A on the other rows opens the test, asks about Steam's overlay
        /// (only when the window could read it) or closes the card.
        Action PressPads(State& s, Button b)
        {
            const int d = b == Button::Left ? -1 : 1;
            switch (b)
            {
            case Button::Up: s.Pi = (std::max)(0, s.Pi - 1); break;
            case Button::Down: s.Pi = (std::min)(4, s.Pi + 1); break;
            case Button::Left: case Button::Right: case Button::A:
                if (s.Pi == 0) s.Light = LightOrder[(std::find(std::begin(LightOrder), std::end(LightOrder), s.Light) - std::begin(LightOrder) + d + LightModeCount) % LightModeCount];
                else if (s.Pi == 1 && s.Light == LightOneColor) s.LightColor = (s.LightColor + d + LightColorCount) % LightColorCount;
                else if (b != Button::A || s.Pi < 2) break;
                else if (s.Pi == 2) { s.Note = Notice::PadTest; s.Test = {}; return { Act::PadTest, {}, 1 }; }
                else if (s.Pi == 3) { if (s.Overlay >= 0) { s.Note = Notice::SteamOverlay; s.Ni = 1; } break; } // on Cancel
                else { s.Note = Notice::None; break; }
                return { Act::Light, {}, s.Light * 8 + s.LightColor };
            case Button::B: case Button::Logo: s.Note = Notice::None; break;
            default: break;
            }
            return {};
        }

        Action PressNotice(State& s, Button b)
        {
            if (s.Note == Notice::TvSetup) return PressTvSetup(s, b);
            if (s.Note == Notice::Pads) return PressPads(s, b);
            if (s.Note == Notice::PadTest) // only the keyboard gets here (the controller's buttons are the test's): B leaves it
            {
                if (b != Button::B && b != Button::Logo) return {};
                s.Note = Notice::Pads;
                return { Act::PadTest, {}, 0 };
            }
            if (s.Note == Notice::Alerts) // a list to read: A or B closes it
            {
                if (b == Button::A || b == Button::B || b == Button::Logo) s.Note = Notice::None;
                return {};
            }
            if (s.Note == Notice::SteamOverlay) // yes or no, and back to the controllers' card
            {
                if (b == Button::Left || b == Button::Right) { s.Ni = b == Button::Right; return {}; }
                if (b != Button::A && b != Button::B && b != Button::Logo) return {};
                s.Note = Notice::Pads;
                if (b != Button::A || s.Ni != 0 || s.Overlay < 0) return {};
                return { Act::SteamOverlay, {}, s.Overlay == 0 ? 1 : 0 };
            }
            Action a;
            switch (b)
            {
            case Button::Left: s.Ni = 0; break;
            case Button::Right: s.Ni = 1; break;
            case Button::A:
                if (s.Note == Notice::Display) a.What = s.Ni == 0 ? Act::DisplayKeep : Act::DisplayBack;
                else if (s.Note == Notice::GameBar) a.What = s.Ni == 0 ? Act::GameBarClose : Act::GameBarRemove;
                else if (s.Ni == 1) a.What = Act::ForceClose; // the other button keeps waiting
                s.Note = Notice::None;
                break;
            case Button::B: case Button::Logo:
                if (s.Note == Notice::Display) a.What = Act::DisplayBack; // leaving the question is "as it was": only A on "Keep" keeps
                s.Note = Notice::None;
                break;
            default: break;
            }
            return a;
        }

        /// A press on the keyboard on the screen: the directions move over the keys (round a row's ends), A types, X erases, Y is a
        /// space, LB and RB change the letters' order. Done, B and the logo button are the field's own (PressGames).
        Action PressKeys(State& s, Button b)
        {
            const int row = s.Key / 10, col = s.Key < CharKeys ? s.Key % 10 : s.Key - CharKeys, wide = s.Key < CharKeys ? 10 : KeyCount - CharKeys;
            if (b == Button::Left) s.Key = row * 10 + (col + wide - 1) % wide;
            else if (b == Button::Right) s.Key = row * 10 + (col + 1) % wide;
            else if (b == Button::Up && row == 4) s.Key = 30 + ActionColumns[col];
            else if (b == Button::Up && row > 0) s.Key -= 10;
            else if (b == Button::Down && row < 3) s.Key += 10;
            else if (b == Button::Down && row == 3) { int k = 0; while (col >= ActionColumns[k + 1]) k++; s.Key = CharKeys + k; }
            else if (b == Button::LB || b == Button::RB || (b == Button::A && s.Key == KeyOrder)) { s.Abc = !s.Abc; return { Act::KeyLayout, {}, s.Abc ? 1 : 0 }; }
            else if (b == Button::X || (b == Button::A && s.Key == KeyErase)) TypeChar(s, 8);
            else if (b == Button::Y || (b == Button::A && s.Key == KeySpace)) TypeChar(s, L' ');
            else if (b == Button::A && s.Key < CharKeys) TypeChar(s, KeyRows[s.Abc][row][col]);
            return {};
        }

        Action PressGames(State& s, Button b)
        {
            const auto list = List(s);
            const int count = Count(list.size()), cols = s.Cols;
            if (s.Typing)
            {
                if (s.Keys && b != Button::B && b != Button::Logo && !(b == Button::A && s.Key == KeyDone)) return PressKeys(s, b);
                // the field open: A or Down to what it found, B gives the search up; the tabs and the logo button close it and do as always
                if (b == Button::A || b == Button::Down) { s.Typing = false; if (count) { s.In = Zone::Grid; s.Gi = 0; } return {}; }
                if (b == Button::B) { s.Typing = false; s.Query.clear(); return {}; }
                if (b != Button::LB && b != Button::RB && b != Button::Logo) return {};
                s.Typing = false;
            }
            switch (b)
            {
            case Button::LB: case Button::RB: return Turn(s, b);
            case Button::X: s.In = Zone::Filters; return {};
            case Button::Y: return s.In == Zone::Grid ? Action{ Act::Favorite, s.Games[list[s.Gi]].Id } : Action{};
            case Button::Logo: return { s.Running ? Act::Back : Act::Exit };
            case Button::B: // a search first, then back to the first cover
                if (!s.Query.empty()) { s.Query.clear(); s.Gi = 0; }
                else if (s.In == Zone::Grid) s.Gi = 0;
                return {};
            default: break;
            }
            if (s.In == Zone::Grid) // never with an empty list (Clamp)
            {
                const int c = s.Gi % cols, r = s.Gi / cols;
                if (b == Button::Left && c > 0) s.Gi--;
                else if (b == Button::Right && s.Gi + 1 < count && c < cols - 1) s.Gi++;
                else if (b == Button::Down && s.Gi + cols < count) s.Gi += cols;
                else if (b == Button::Down && r < (count - 1) / cols) s.Gi = count - 1; // a short last row: its last game
                else if (b == Button::Up && r > 0) s.Gi -= cols;
                else if (b == Button::Up) s.In = Zone::Filters;
                else if (b == Button::A) { s.Detail = s.Games[list[s.Gi]].Id; s.Di = 0; s.On = Screen::Detail; s.Page = {}; return { Act::Sheet, s.Detail }; }
            }
            else if (s.In == Zone::Filters)
            {
                const auto filters = Filters(s);
                if (b == Button::Left && s.Fi > 0) s.Fi--;
                else if (b == Button::Right && s.Fi + 1 < Count(filters.size())) s.Fi++;
                else if (b == Button::Down && count) s.In = Zone::Grid;
                else if (b == Button::Up && HeroOn(s)) s.In = Zone::Hero;
                else if (b == Button::A)
                {
                    const bool search = filters[s.Fi] == SearchFilter; // it searches every game; another filter drops the text
                    s.Filter = search ? L"" : filters[s.Fi];
                    if (search) s.Typing = true; else s.Query.clear();
                    s.Gi = 0;
                }
            }
            else
            {
                if (b == Button::Left && s.Hi > 0) s.Hi--;
                else if (b == Button::Right && s.Running && s.Hi < 1) s.Hi++;
                else if (b == Button::Down) s.In = Zone::Filters;
                else if (b == Button::A)
                {
                    if (s.Running) return { s.Hi == 0 ? Act::Back : Act::CloseGame };
                    return { Act::Play, Continue(s)->Id }; // the hero without a running game is "Continue" (Clamp)
                }
            }
            return {};
        }

        Action PressDetail(State& s, Button b)
        {
            switch (b)
            {
            // Under the three buttons, the page's rows: up and down go through them, left and right change a setting's value.
            case Button::Up: if (s.Di >= SheetFps) s.Di = s.Di == SheetFps ? 0 : s.Di - 1; break;
            case Button::Down: s.Di = s.Di < SheetFps ? (PageOn(s) ? SheetFps : s.Di) : s.Di + 1; break; // Clamp keeps it on the last row
            case Button::Left: case Button::Right:
                if (s.Di < SheetFps) s.Di = b == Button::Left ? (std::max)(0, s.Di - 1) : (std::min)(2, s.Di + 1);
                else if (s.Di < SheetCaptures && !SettingGrey(s, s.Di - SheetFps)) return { Act::GameSet, {}, (s.Di - SheetFps) * 2 + (b == Button::Right ? 1 : 0) };
                break;
            case Button::A:
                if (s.Di >= SheetCaptures) // the game's captures, or one session's: the Captures tab's grid, with those alone
                {
                    s.PageSession = s.Di == SheetCaptures ? AllSessions : s.Di - SheetSessions;
                    s.FromPage = true;
                    s.Captures.clear();
                    s.Ki = 0;
                    s.On = Screen::Captures;
                    return { Act::GameCaptures, {}, s.PageSession };
                }
                if (s.Di >= SheetFps) break; // a setting: left and right change it
                if (s.Di == 1) return { Act::Favorite, s.Detail };
                if (s.Di == 2) // hidden, or shown again: back to the grid, where that is seen
                {
                    const Action hide{ Act::Hide, s.Detail };
                    ToGames(s);
                    return hide;
                }
                return s.Running && Same(s.Now.Id, s.Detail) ? Action{ Act::Back } : Action{ Act::Play, s.Detail };
            case Button::Y: return { Act::Favorite, s.Detail };
            case Button::B: ToGames(s); break;
            case Button::Logo: return { s.Running ? Act::Back : Act::Exit };
            default: break;
            }
            return {};
        }

        /// Where each direction goes from a control (Up, Down, Left, Right, in Button's order), as the tab draws its four blocks:
        /// Sound over Display at the left, Game over Power at the right. Past a block's side: the control of the block beside it
        /// nearest in height. Down from the profile and up from the wide Desktop tile: the first tile. At the tab's edges the
        /// focus stays. CouchAppTests holds this table against the boxes the tab is drawn with.
        constexpr Control Beside[ControlCount][4] =
        {
            /* Volume   */ { Control::Volume, Control::Mute, Control::Volume, Control::Gamemode },
            /* Mute     */ { Control::Volume, Control::Output, Control::Mute, Control::Profile },
            /* Output   */ { Control::Mute, Control::Sounds, Control::Output, Control::Alerts },
            /* Gamemode */ { Control::Gamemode, Control::Profile, Control::Volume, Control::Gamemode },
            /* Profile  */ { Control::Gamemode, Control::Alerts, Control::Mute, Control::Profile },
            /* Where    */ { Control::OpenSound, Control::Hdr, Control::Where, Control::Sleep },
            /* Hdr      */ { Control::Where, Control::Tv, Control::Hdr, Control::Sleep },
            /* Sleep    */ { Control::Pads, Control::Desktop, Control::Where, Control::Restart },
            /* Restart  */ { Control::Pads, Control::Desktop, Control::Sleep, Control::Shutdown },
            /* Shutdown */ { Control::Pads, Control::Desktop, Control::Restart, Control::Lock },
            /* Lock     */ { Control::Pads, Control::Desktop, Control::Shutdown, Control::Lock },
            /* Desktop  */ { Control::Sleep, Control::TvSetup, Control::Tv, Control::Desktop },
            /* Sounds   */ { Control::Output, Control::OpenSound, Control::Sounds, Control::Pads },
            /* OpenSound*/ { Control::Sounds, Control::Where, Control::OpenSound, Control::Pads },
            /* Tv       */ { Control::Hdr, Control::TvSetup, Control::Tv, Control::Desktop },
            /* TvSetup  */ { Control::Tv, Control::TvSetup, Control::TvSetup, Control::Desktop },
            /* Alerts   */ { Control::Profile, Control::Pads, Control::Output, Control::Alerts },
            /* Pads     */ { Control::Alerts, Control::Sleep, Control::Sounds, Control::Pads },
        };

        /// TV mode's setup opens (on the TV row, or on Tv before a TV was chosen): the engine is asked for the screens.
        Action OpenTvSetup(State& s)
        {
            s.Note = Notice::TvSetup;
            s.Ti = 0;
            return { Act::TvScreens };
        }

        /// A value (Steps) one step down (-1) or up (1): the volume by five, a choice to the one before or after, round and round.
        Action Nudge(State& s, Control at, int d)
        {
            if (at == Control::Volume)
            {
                s.Volume = std::clamp(s.Volume + d * 5, 0, 100);
                return { Act::Volume, {}, s.Volume };
            }
            if (at == Control::Output)
            {
                const int n = Count(s.Outputs.size());
                if (n < 1) return {}; // never from a press (Steps asks for two): whoever calls with none changes nothing
                s.Out = (s.Out + d + n) % n;
                return { Act::Output, s.Outputs[s.Out].Id };
            }
            if (at == Control::Profile)
            {
                const int n = Count(s.Profiles.size());
                if (n < 1) return {};
                s.Profile = (s.Profile + d + n) % n;
                return { Act::Profile, {}, s.Profile };
            }
            if (at == Control::OpenSound) // one of two: either side is the other one
            {
                s.OpenDeep = !s.OpenDeep;
                return { Act::OpenSound, {}, s.OpenDeep ? 1 : 0 };
            }
            // Asked for, not shown yet: the engine says where the picture is once Windows took the switch (and counts it back).
            return { Act::Where, {}, (s.Where + d + 3) % 3 };
        }

        Action PressControls(State& s, Button b)
        {
            const auto at = static_cast<Control>(s.Ci);
            const bool tile = at >= Control::Sleep && at <= Control::Lock; // the four that ask for a power action
            switch (b)
            {
            case Button::Up: case Button::Down: case Button::Left: case Button::Right:
                // Taken (never but a value: Clamp), left and right change it; any other direction lets it go and moves.
                if (s.Held && (b == Button::Left || b == Button::Right)) return Nudge(s, at, b == Button::Left ? -1 : 1);
                s.Held = false;
                static_assert(static_cast<int>(Button::Up) == 0 && static_cast<int>(Button::Right) == 3, "Beside's columns are Button's first four");
                if (s.Ci >= 0 && s.Ci < ControlCount) s.Ci = static_cast<int>(Beside[s.Ci][static_cast<int>(b)]); // Clamp keeps it there; the table is never read past its end
                break;
            case Button::A:
                if (Steps(s, at)) { s.Held = !s.Held; break; } // a value is taken, and let go
                if (at == Control::Mute) { s.Muted = !s.Muted; return { Act::Mute, {}, s.Muted ? 1 : 0 }; }
                if (at == Control::Gamemode) { s.Gamemode = !s.Gamemode; return { Act::Gamemode, {}, s.Gamemode ? 1 : 0 }; }
                if (at == Control::Hdr && s.Hdr >= 0) { s.Hdr = 1 - s.Hdr; return { Act::Hdr, {}, s.Hdr }; } // a screen without HDR: nothing to turn on
                if (at == Control::Sounds) { s.Sounds = !s.Sounds; return { Act::Sounds, {}, s.Sounds ? 1 : 0 }; }
                // TV mode: on or off once a TV is chosen; before that, its setup (the engine says what is true: tv line)
                if (at == Control::Tv && s.TvConfigured) return { Act::Tv, {}, s.Tv ? 0 : 1 };
                if (at == Control::Tv || at == Control::TvSetup) { const auto ask = OpenTvSetup(s); s.TvThen = at == Control::Tv; return ask; }
                if (at == Control::Alerts) { s.Note = Notice::Alerts; break; }
                if (at == Control::Pads) { s.Note = Notice::Pads; s.Pi = 0; break; }
                if (at == Control::Desktop) return { Act::Exit };
                if (tile) return { Act::Power, at == Control::Sleep ? L"sleep" : at == Control::Restart ? L"restart" : at == Control::Shutdown ? L"shutdown" : L"lock" };
                break;
            case Button::B: // back from a taken value is letting it go: the tab stays
                if (s.Held) s.Held = false;
                else ToGames(s);
                break;
            case Button::LB: case Button::RB: return Turn(s, b);
            case Button::Logo: return { s.Running ? Act::Back : Act::Exit };
            default: break;
            }
            return {};
        }

        /// The captures' grid, as the preview moves in it: left and right go through every capture in order, up and down by a row
        /// (from the row before the last, down goes to the last capture when none is right below).
        Action PressCaptures(State& s, Button b)
        {
            switch (b)
            {
            case Button::Left: s.Ki--; break; // Clamp keeps it inside
            case Button::Right: s.Ki++; break;
            case Button::Up: s.Ki -= s.CaptureCols; break;
            case Button::Down: s.Ki += s.CaptureCols; break;
            // A shows it here (the viewer); X has the engine open it in its own app, by its name alone.
            case Button::A: if (!s.Captures.empty()) { s.Viewing = s.Captures[s.Ki].Path; s.Clip = {}; s.On = Screen::Viewer; } break;
            case Button::X: if (!s.Captures.empty()) return { Act::OpenCapture, CaptureName(s.Captures[s.Ki]) }; break;
            case Button::B: if (s.FromPage) s.On = Screen::Detail; else ToGames(s); break; // a game's captures: back to its page
            case Button::LB: case Button::RB: return Turn(s, b);
            case Button::Logo: return { s.Running ? Act::Back : Act::Exit };
            default: break;
            }
            return {};
        }

        /// The viewer: LB and RB go to the capture before and the one after, and so do left and right on a screenshot. On a clip
        /// A plays or pauses and left and right go ten seconds back or on (the window does both). X opens it in its own app, B
        /// goes back to the tab, on the capture that was shown.
        Action PressViewer(State& s, Button b)
        {
            const int count = Count(s.Captures.size());
            if (s.Ki < 0 || s.Ki >= count) { s.On = Screen::Captures; return {}; } // never (Clamp): the viewer has its capture, at Ki
            const bool clip = s.Captures[s.Ki].Clip;
            const auto to = [&](int k) { if (k >= 0 && k < count) { s.Ki = k; s.Viewing = s.Captures[k].Path; s.Clip = {}; } };
            switch (b)
            {
            case Button::Left: case Button::Right:
                if (clip) return { Act::ClipSeek, {}, b == Button::Left ? -10 : 10 };
                to(s.Ki + (b == Button::Left ? -1 : 1));
                break;
            case Button::LB: to(s.Ki - 1); break;
            case Button::RB: to(s.Ki + 1); break;
            case Button::A: if (clip) return { Act::ClipPlay }; break;
            case Button::X: return { Act::OpenCapture, CaptureName(s.Captures[s.Ki]) };
            case Button::B: s.On = Screen::Captures; break;
            case Button::Logo: return { s.Running ? Act::Back : Act::Exit };
            default: break;
            }
            return {};
        }

        bool ButtonOf(const std::wstring& name, Button& button)
        {
            static const wchar_t* const names[] = { L"Up", L"Down", L"Left", L"Right", L"A", L"B", L"X", L"Y", L"LB", L"RB", L"Logo" };
            for (int i = 0; i < Count(std::size(names)); i++)
                if (name == names[i]) { button = static_cast<Button>(i); return true; }
            return false;
        }
    }

    std::vector<std::wstring> Filters(const State& state)
    {
        std::vector<std::wstring> filters{ L"" };
        for (const auto store : Stores)
            if (std::any_of(state.Games.begin(), state.Games.end(), [&](const Game& g) { return g.Launcher == store; })) filters.push_back(store);
        filters.push_back(FavoritesFilter);
        if (std::any_of(state.Games.begin(), state.Games.end(), [&](const Game& g) { return IsHidden(state, g.Id); })) filters.push_back(HiddenFilter);
        filters.push_back(SearchFilter);
        return filters;
    }

    bool IsFavorite(const State& state, const std::wstring& id)
    {
        return std::any_of(state.Favorites.begin(), state.Favorites.end(), [&](const std::wstring& f) { return Same(f, id); });
    }

    bool IsHidden(const State& state, const std::wstring& id)
    {
        return std::any_of(state.Hidden.begin(), state.Hidden.end(), [&](const std::wstring& h) { return Same(h, id); });
    }

    std::vector<int> List(const State& state)
    {
        std::vector<int> list;
        const bool favorites = state.Filter == FavoritesFilter, hidden = state.Filter == HiddenFilter;
        for (int i = 0; i < Count(state.Games.size()); i++)
        {
            const auto& g = state.Games[i];
            if (IsHidden(state, g.Id) != hidden) continue; // a hidden game shows under its own filter alone
            // the search: the text anywhere in the name, capitals and accents aside
            if (!state.Query.empty() && FindNLSStringEx(LOCALE_NAME_USER_DEFAULT, FIND_FROMSTART | LINGUISTIC_IGNORECASE | LINGUISTIC_IGNOREDIACRITIC,
                    g.Name.c_str(), -1, state.Query.c_str(), -1, nullptr, nullptr, nullptr, 0) < 0) continue;
            if (hidden || state.Filter.empty() || (favorites ? IsFavorite(state, g.Id) : g.Launcher == state.Filter)) list.push_back(i);
        }
        return list;
    }

    std::wstring CleanQuery(const std::wstring& text)
    {
        std::wstring kept;
        for (const wchar_t c : text)
        {
            if (c < 32 || (c >= 0x7F && c <= 0x9F) || c == 0x2028 || c == 0x2029) continue;
            if (kept.size() == MaxQuery) break;
            kept += c;
        }
        if (kept.size() == MaxQuery && IS_HIGH_SURROGATE(kept.back())) kept.pop_back();
        return kept;
    }

    bool FieldOpen(const State& s) { return s.Typing && s.On == Screen::Games && s.Note == Notice::None; }

    void SetQuery(State& s, const std::wstring& text)
    {
        s.Query = CleanQuery(text);
        s.Gi = 0;
        Clamp(s);
    }

    bool TypeChar(State& s, wchar_t c)
    {
        if (!FieldOpen(s)) return false;
        // a name doesn't begin with a space, and Space on the chip is what opened the field: its character arrives after
        if (c == L' ' && s.Query.empty()) return true;
        auto text = s.Query;
        if (c != 8) text += c;
        else if (!text.empty())
        {
            const bool low = IS_LOW_SURROGATE(text.back());
            text.pop_back();
            if (low && !text.empty()) text.pop_back();
        }
        SetQuery(s, text);
        return true;
    }

    const Game* Find(const State& state, const std::wstring& id)
    {
        for (const auto& g : state.Games) if (Same(g.Id, id)) return &g;
        return nullptr;
    }

    const Game* Continue(const State& state)
    {
        const Game* last = nullptr;
        for (const auto& g : state.Games) if (g.LastPlayed > 0 && (!last || g.LastPlayed > last->LastPlayed) && !IsHidden(state, g.Id)) last = &g;
        return last;
    }

    bool HeroOn(const State& state) { return state.Running || Continue(state) != nullptr; }

    void Clamp(State& s)
    {
        s.Cols = (std::max)(1, s.Cols);
        const auto filters = Filters(s);
        if (std::find(filters.begin(), filters.end(), s.Filter) == filters.end()) s.Filter.clear();
        s.Fi = std::clamp(s.Fi, 0, Count(filters.size()) - 1);
        // The field stays only on the games in sight, with the focus on its chip (the last one).
        if (s.On != Screen::Games || s.Note != Notice::None) s.Typing = false;
        if (s.Typing) { s.In = Zone::Filters; s.Fi = Count(filters.size()) - 1; }
        else s.Keys = false;
        s.Key = std::clamp(s.Key, 0, KeyCount - 1);
        const int count = Count(List(s).size());
        s.Gi = std::clamp(s.Gi, 0, (std::max)(0, count - 1));
        s.Hi = std::clamp(s.Hi, 0, s.Running ? 1 : 0);
        if (s.In == Zone::Hero && !HeroOn(s)) s.In = Zone::Grid;
        if (s.In == Zone::Grid && count == 0) s.In = Zone::Filters;
        if (s.On == Screen::Detail && !Find(s, s.Detail)) s.On = Screen::Games;
        s.Di = std::clamp(s.Di, 0, PageOn(s) ? SheetSessions - 1 + Count(s.Page.Sessions.size()) : 2);
        if (s.On != Screen::Captures && s.On != Screen::Viewer) s.FromPage = false;
        s.Ni = std::clamp(s.Ni, 0, 1);
        s.Ci = std::clamp(s.Ci, 0, ControlCount - 1);
        s.CaptureCols = (std::max)(1, s.CaptureCols);
        s.Ki = std::clamp(s.Ki, 0, (std::max)(0, Count(s.Captures.size()) - 1));
        // The viewer follows its capture through a new list, and goes back to the tab when the file left it.
        if (s.On == Screen::Viewer)
        {
            const auto shown = std::find_if(s.Captures.begin(), s.Captures.end(), [&](const Capture& c) { return c.Path == s.Viewing; });
            if (shown == s.Captures.end()) s.On = Screen::Captures;
            else s.Ki = Count(shown - s.Captures.begin());
        }
        s.Volume = std::clamp(s.Volume, 0, 100);
        s.Profile = std::clamp(s.Profile, 0, (std::max)(0, Count(s.Profiles.size()) - 1));
        s.Out = std::clamp(s.Out, 0, (std::max)(0, Count(s.Outputs.size()) - 1));
        s.Ti = std::clamp(s.Ti, 0, 4);
        s.TvScreen = std::clamp(s.TvScreen, -1, Count(s.TvScreens.size()) - 1);
        s.TvOutput = std::clamp(s.TvOutput, -1, Count(s.Outputs.size()) - 1);
        s.TvHdr = std::clamp(s.TvHdr, 0, 2);
        s.Light = std::clamp(s.Light, 0, LightModeCount - 1);
        s.LightColor = std::clamp(s.LightColor, 0, LightColorCount - 1);
        s.Pi = std::clamp(s.Pi, 0, 4);
        // Nothing stays taken out of sight or with nothing to change: another tab, a notice over it, a choice that lost its others.
        if (s.On != Screen::Controls || s.Note != Notice::None || !Steps(s, static_cast<Control>(s.Ci))) s.Held = false;
    }

    bool Steps(const State& s, Control control)
    {
        return control == Control::Volume || control == Control::OpenSound || (control == Control::Output && s.Outputs.size() > 1) || (control == Control::Profile && s.Profiles.size() > 1)
            || (control == Control::Where && s.Screens > 1);
    }

    namespace
    {
        /// What a press changes by itself: where the focus is and what is open.
        struct Place
        {
            Screen On; Zone In; int Gi, Fi, Hi, Di, Ci, Ni, Ki; bool Held; Notice Note; std::wstring Filter, Detail; int Ti, TvScreen, TvOutput, TvHdr, Pi;
            bool Typing; std::wstring Query; bool Keys, Abc; int Key;
            bool operator==(const Place&) const = default;
        };
        Place PlaceOf(const State& s)
        {
            return { s.On, s.In, s.Gi, s.Fi, s.Hi, s.Di, s.Ci, s.Ni, s.Ki, s.Held, s.Note, s.Filter, s.Detail, s.Ti, s.TvScreen, s.TvOutput, s.TvHdr, s.Pi, s.Typing, s.Query, s.Keys, s.Abc, s.Key };
        }

        /// The sound of a press: by what it did, then by the button. One that changed nothing and asked for nothing is denied.
        Cue Heard(Button b, const Place& before, const State& after, const Action& action)
        {
            if (action.What == Act::Exit || action.What == Act::Back) return Cue::Close; // couch mode leaves the front
            if (action.What == Act::ClipPlay || action.What == Act::ClipSeek) return Cue::None; // nothing sounds over the clip's own sound
            if (action.What == Act::SteamBusy) return Cue::Deny;
            if (action.What == Act::OpenSound) return Cue::Open; // the opening sound just chosen is heard (Audible says which)
            const auto now = PlaceOf(after);
            if (action.What == Act::None && now == before) return Cue::Deny;
            if (now.Note != Notice::None && before.Note == Notice::None) return Cue::Notice;
            if (now.On != before.On && (b == Button::LB || b == Button::RB)) return Cue::Tab;
            if (b == Button::B) return Cue::Back;
            if (now.On == Screen::Viewer && before.On == Screen::Viewer && (b == Button::LB || b == Button::RB)) return Cue::Move; // to another capture
            return b <= Button::Right ? Cue::Move : Cue::Select;
        }
    }

    Action Press(State& state, Button button)
    {
        if (Wake(state)) { state.Sound = Cue::None; return {}; } // the first press on a dark window only brings it back
        Clamp(state);
        const auto before = PlaceOf(state);
        auto action = state.Note != Notice::None ? PressNotice(state, button)
            : state.On == Screen::Detail ? PressDetail(state, button)
            : state.On == Screen::Controls ? PressControls(state, button)
            : state.On == Screen::Captures ? PressCaptures(state, button)
            : state.On == Screen::Viewer ? PressViewer(state, button) : PressGames(state, button);
        // Steam is being restarted for its overlay: a game of its started now would bring it up around the write
        if (action.What == Act::Play && state.Overlay == OverlayBusy)
            if (const auto game = Find(state, action.Text); game && game->Launcher == L"Steam") action = { Act::SteamBusy };
        Clamp(state);
        state.Sound = Heard(button, before, state, action);
        return action;
    }

    Action OpenTab(State& state, int tab)
    {
        Clamp(state);
        const auto on = state.On;
        const auto action = state.Note != Notice::None ? Action{} : ToTab(state, tab); // an open notice takes every press
        Clamp(state);
        state.Sound = state.On != on ? Cue::Tab : Cue::None;
        return action;
    }

    Action ClickControl(State& state, int control, bool right)
    {
        Clamp(state);
        state.Sound = Cue::None;
        if (state.Note != Notice::None || state.On != Screen::Controls || control < 0 || control >= ControlCount) return {};
        state.Ci = control;
        state.Held = false;
        const auto at = static_cast<Control>(control);
        const auto action = Steps(state, at) ? Nudge(state, at, right ? 1 : -1) : PressControls(state, Button::A);
        Clamp(state);
        state.Sound = action.What == Act::Exit ? Cue::Close : action.What == Act::OpenSound ? Cue::Open : action.What != Act::None ? Cue::Select : Cue::None;
        return action;
    }

    namespace
    {
        // The menu's sounds are the ones the user chose by ear among candidates made by a small generator (a script that isn't
        // shipped). What follows makes the same samples: the same arithmetic in the same order, in doubles, at the same rate.
        constexpr double Rate = WaveRate, Pi = 3.141592653589793;
        /// A note's pitch by its number (69 is the A of 440 Hz, twelve to an octave).
        double Key(int number) { return 440.0 * std::pow(2.0, (number - 69) / 12.0); }

        /// One layer of a sound. A tone: one to three sines at once (Hz; a share of the layer each), each gliding to To Hz over
        /// the layer's Secs (0: it stays) with a slow Vibrato (a part of its pitch). Hz all 0: noise instead, through a low-pass
        /// that sweeps from Low to LowTo Hz; Skip is how much noise the generator had made before this one. Either comes in over
        /// Attack seconds and dies away after (the higher Curve, the faster), starts At seconds in and is mixed in at Gain.
        struct Layer { double Hz[3], To, Secs, Attack, Curve, Vibrato, At, Gain, Low, LowTo; int Skip; };

        /// The sounds, in Cue's order (None has no layer). A move is one short high tick, since it repeats a lot; what can't be
        /// done is two low ticks; a tab is a short rush of noise; opening is a rush into a chord, or (the other one a user can
        /// choose) a low thump with two high notes over it, and closing is a falling thump.
        const std::vector<Layer>& Layers(Cue cue)
        {
            static const std::vector<Layer> sounds[CueCount] =
            {
                {},
                /* Move     */ { { { 1500 }, 0, 0.035, 0.001, 8, 0, 0, 1 } },
                /* Select   */ { { { 180 }, 0, 0.06, 0.001, 8, 0, 0, 0.6 }, { { Key(86) }, 0, 0.15, 0.004, 7, 0, 0.01, 0.35 } },
                /* Back     */ { { { 1000 }, 450, 0.08, 0.001, 6, 0, 0, 1 } },
                // its noise comes after that of three candidates made before it (0.45, 0.4 and 0.025 s)
                /* Tab      */ { { {}, 0, 0.12, 0.04, 4, 0, 0, 1, 1200, 7000, static_cast<int>(Rate * 0.45) + static_cast<int>(Rate * 0.4) + static_cast<int>(Rate * 0.025) } },
                /* Deny     */ { { { 300 }, 0, 0.04, 0.001, 8, 0, 0, 0.5 }, { { 250 }, 0, 0.05, 0.001, 8, 0, 0.07, 0.5 } },
                /* Notice   */ { { { Key(84), Key(91) }, 0, 0.35, 0.06, 4, 0.006, 0, 1 } },
                /* Open     */ { { {}, 0, 0.45, 0.25, 2, 0, 0, 0.5, 300, 6000, 0 }, { { Key(72), Key(79), Key(88) }, 0, 0.7, 0.05, 3, 0, 0.25, 0.6 } },
                /* Close    */ { { { 220 }, 70, 0.3, 0.002, 5, 0, 0, 0.8 }, { { Key(88) }, 0, 0.15, 0.002, 7, 0, 0, 0.15 } },
                /* OpenDeep */ { { { 110 }, 55, 0.35, 0.002, 6, 0, 0, 0.8 }, { { Key(96) }, 0, 0.5, 0.01, 6, 0.004, 0.05, 0.25 }, { { Key(91) }, 0, 0.5, 0.01, 6, 0, 0.1, 0.2 } },
            };
            return sounds[static_cast<int>(cue)];
        }

        /// The generator's noise: the Mersenne Twister, seeded with 7 and read as Python's random does, so that a sound made of
        /// noise is sample for sample the one that was chosen.
        struct Dice
        {
            unsigned State[624];
            int At = 624;

            Dice()
            {
                State[0] = 19650218u;
                for (int i = 1; i < 624; i++) State[i] = 1812433253u * (State[i - 1] ^ (State[i - 1] >> 30)) + i;
                int i = 1;
                const auto next = [&] { if (++i >= 624) { State[0] = State[623]; i = 1; } };
                for (int k = 0; k < 624; k++, next()) State[i] = (State[i] ^ ((State[i - 1] ^ (State[i - 1] >> 30)) * 1664525u)) + 7u; // the seed, a key of one word
                for (int k = 0; k < 623; k++, next()) State[i] = (State[i] ^ ((State[i - 1] ^ (State[i - 1] >> 30)) * 1566083941u)) - i;
                State[0] = 0x80000000u;
            }

            unsigned Word()
            {
                if (At >= 624)
                {
                    for (int k = 0; k < 624; k++)
                    {
                        const unsigned y = (State[k] & 0x80000000u) | (State[(k + 1) % 624] & 0x7fffffffu);
                        State[k] = State[(k + 397) % 624] ^ (y >> 1) ^ (y & 1 ? 0x9908b0dfu : 0u);
                    }
                    At = 0;
                }
                unsigned y = State[At++];
                y ^= y >> 11;
                y ^= (y << 7) & 0x9d2c5680u;
                y ^= (y << 15) & 0xefc60000u;
                return y ^ (y >> 18);
            }

            /// One number from 0 up to 1: two words a number.
            double Unit() { const unsigned a = Word() >> 5, b = Word() >> 6; return (a * 67108864.0 + b) * (1.0 / 9007199254740992.0); }
        };

        std::vector<double> Voice(const Layer& l)
        {
            const size_t n = static_cast<size_t>(Rate * l.Secs), rise = (std::max<size_t>)(1, static_cast<size_t>(Rate * l.Attack));
            // how loud at sample i: up in a line while it comes in, then dying away to nothing at its end
            const auto loud = [&](size_t i)
            {
                if (i < rise) return static_cast<double>(i) / rise;
                const double t = static_cast<double>(i - rise) / (std::max<size_t>)(1, n - rise);
                return std::exp(-l.Curve * t) * std::pow(1 - t, 0.5);
            };
            std::vector<double> out(n);
            if (l.Hz[0] == 0)
            {
                Dice dice;
                for (int i = 0; i < l.Skip; i++) dice.Unit();
                double last = 0;
                for (size_t i = 0; i < n; i++)
                {
                    const double cut = l.Low * std::pow(l.LowTo / l.Low, static_cast<double>(i) / (std::max<size_t>)(1, n));
                    last += (1 - std::exp(-2 * Pi * cut / Rate)) * ((dice.Unit() * 2 - 1) * loud(i) - last);
                    out[i] = last;
                }
                return out;
            }
            const double share = 1.0 / std::count_if(std::begin(l.Hz), std::end(l.Hz), [](double hz) { return hz > 0; });
            for (const double hz : l.Hz)
            {
                if (hz <= 0) continue;
                double phase = 0;
                for (size_t i = 0; i < n; i++)
                {
                    double now = l.To > 0 ? hz * std::pow(l.To / hz, static_cast<double>(i) / n) : hz;
                    if (l.Vibrato != 0) now *= 1 + l.Vibrato * std::sin(2 * Pi * 5.5 * i / Rate);
                    phase += 2 * Pi * now / Rate;
                    out[i] += std::sin(phase) * loud(i) * share;
                }
            }
            return out;
        }

        std::vector<short> Wave(Cue cue)
        {
            const int which = static_cast<int>(cue);
            if (which <= 0 || which >= CueCount) return {};
            std::vector<double> sum;
            for (const auto& l : Layers(cue))
            {
                const auto voice = Voice(l);
                const size_t first = static_cast<size_t>(Rate * l.At);
                if (sum.size() < first + voice.size()) sum.resize(first + voice.size());
                for (size_t i = 0; i < voice.size(); i++) sum[first + i] += voice[i] * l.Gain;
            }
            // Every sound peaks at the same level, a little over half of full scale, and its last 5 ms fade to silence (no click).
            double most = 1e-9;
            for (const double v : sum) most = (std::max)(most, std::abs(v));
            const size_t fade = static_cast<size_t>(Rate * 0.005);
            for (size_t i = 0; i < fade && i < sum.size(); i++) sum[sum.size() - 1 - i] *= static_cast<double>(i) / fade;
            std::vector<short> wave(sum.size());
            for (size_t i = 0; i < sum.size(); i++) wave[i] = static_cast<short>(sum[i] / most * 0.55 * 32767);
            return wave;
        }
    }

    std::vector<unsigned char> WaveFile(Cue cue)
    {
        const auto wave = Wave(cue);
        if (wave.empty()) return {};
        const unsigned data = static_cast<unsigned>(wave.size() * sizeof(short));
        std::vector<unsigned char> file(44 + data);
        const auto put = [&file](size_t at, unsigned value, int bytes) { for (int i = 0; i < bytes; i++) file[at + i] = static_cast<unsigned char>(value >> (8 * i)); };
        memcpy(file.data(), "RIFF", 4);
        put(4, 36 + data, 4);
        memcpy(file.data() + 8, "WAVEfmt ", 8);
        put(16, 16, 4);                            // the format's size
        put(20, 1, 2);                             // PCM
        put(22, 1, 2);                             // one channel
        put(24, WaveRate, 4);
        put(28, WaveRate * 2, 4);                  // bytes a second
        put(32, 2, 2);                             // bytes a sample
        put(34, 16, 2);                            // bits a sample
        memcpy(file.data() + 36, "data", 4);
        put(40, data, 4);
        memcpy(file.data() + 44, wave.data(), data);
        return file;
    }

    std::wstring CaptureName(const Capture& capture)
    {
        const auto slash = capture.Path.find_last_of(L"\\/");
        return slash == std::wstring::npos ? capture.Path : capture.Path.substr(slash + 1);
    }

    std::wstring ClipLength(int seconds)
    {
        if (seconds < 0) return {};
        wchar_t text[32]{};
        if (seconds < 3600) swprintf_s(text, L"%d:%02d", seconds / 60, seconds % 60);
        else swprintf_s(text, L"%d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60);
        return text;
    }

    std::vector<Hint> Hints(const State& s)
    {
        const Hint gap{ Glyph::Gap, L"" }, back{ Glyph::B, Text::HintBack() }, tabs{ Glyph::Tabs, Text::HintTabs() },
            logo{ Glyph::Logo, s.Running ? Text::HintTapBack() : Text::HintCloseCouch() };
        if (s.On == Screen::Detail)
        {
            const bool now = s.Running && Same(s.Now.Id, s.Detail);
            if (s.Di >= SheetCaptures) return { { Glyph::A, Text::HintSee() }, back, gap, logo };
            if (s.Di >= SheetFps) return { back, gap, logo }; // a setting: its row shows the arrows that change it
            const auto a = s.Di == 2 ? (IsHidden(s, s.Detail) ? Text::HintUnhide() : Text::HintHide()) : s.Di == 1 ? Text::HintFavorite() : now ? Text::BackToGame() : Text::Play();
            return { { Glyph::A, a }, back, { Glyph::Y, Text::HintFavorite() }, gap, logo };
        }
        if (s.On == Screen::Controls)
        {
            // A value is taken with A, changed with left and right, and let go. One with nothing else to choose has nothing for A.
            const auto at = static_cast<Control>(s.Ci);
            const auto what = at >= Control::Sleep && at <= Control::Desktop ? Text::HintChoose()
                : at == Control::Tv ? (s.TvConfigured ? Text::HintOnOff() : Text::HintSetUp()) : at == Control::TvSetup ? Text::HintSetUp()
                : at == Control::Alerts ? Text::HintSee() : at == Control::Pads ? Text::HintOpen()
                : at == Control::Mute || at == Control::Gamemode || at == Control::Hdr || at == Control::Sounds ? Text::HintOnOff()
                : !Steps(s, at) ? nullptr : s.Held ? Text::HintDone() : Text::HintAdjust();
            if (!what) return { back, gap, tabs, logo };
            return { { Glyph::A, what }, back, gap, tabs, logo };
        }
        // X opens a capture in its own app; in the viewer the shoulder buttons go to the one before and after, and A is a clip's.
        const bool capture = (s.On == Screen::Captures || s.On == Screen::Viewer) && s.Ki >= 0 && s.Ki < Count(s.Captures.size());
        const Hint app{ Glyph::X, Text::HintOpenApp() };
        if (s.On == Screen::Captures) return capture ? std::vector<Hint>{ { Glyph::A, Text::HintOpen() }, back, app, gap, tabs, logo } : std::vector<Hint>{ back, gap, tabs, logo };
        if (s.On == Screen::Viewer)
        {
            const Hint other{ Glyph::Tabs, Text::HintOther() };
            if (!capture || !s.Captures[s.Ki].Clip || s.Clip.Failed) return { back, app, gap, other, logo };
            return { { Glyph::A, s.Clip.Paused ? Text::HintPlayClip() : Text::HintPause() }, back, app, gap, other, logo };
        }
        if (s.Keys) return { { Glyph::A, Text::HintType() }, back, { Glyph::X, Text::HintErase() }, { Glyph::Y, Text::HintSpace() }, gap, { Glyph::Tabs, s.Abc ? L"QWERTY" : L"ABC" }, logo };
        if (s.Typing) return { { Glyph::A, Text::HintDone() }, back, gap, logo };
        const auto filters = Filters(s);
        const auto a = s.In == Zone::Filters ? (filters[std::clamp(s.Fi, 0, Count(filters.size()) - 1)] == SearchFilter ? Text::Search() : Text::HintFilter()) : s.In == Zone::Grid ? Text::HintOpen()
            : !s.Running ? Text::Play() : s.Hi == 1 ? Text::CloseGame() : Text::BackToGame();
        return { { Glyph::A, a }, back, { Glyph::X, Text::HintFilters() }, { Glyph::Y, Text::HintFavorite() }, gap, tabs, logo };
    }

    int Columns(float width, float height)
    {
        if (width <= 0 || height <= 0) return 8;
        const float units = width * 1080 / height;
        return (std::max)(1, static_cast<int>(std::floor((units - 2 * Margin + ColumnGap) / (CoverWidth + ColumnGap))));
    }

    float GridTop(const State& state) { return MainTop + (HeroOn(state) ? HeroHeight + BlockGap : 0) + FilterHeight + BlockGap; }

    int CaptureColumns(float width, float height)
    {
        if (width <= 0 || height <= 0) return 4;
        const float units = width * 1080 / height;
        return (std::max)(1, static_cast<int>(std::floor((units - 2 * Margin + CaptureGap) / (370 + CaptureGap))));
    }

    float ScrollY(const State& state)
    {
        // (the viewer keeps the tab's push: back from it the tiles are where they were, the one that was shown among them)
        if (state.On == Screen::Detail) return state.Di >= SheetSessions ? (state.Di - SheetSessions + 1) * SheetRow + SheetPush : 0;
        if (state.On == Screen::Captures || state.On == Screen::Viewer) return (std::max)(0, state.Ki / (std::max)(1, state.CaptureCols) - 1) * (CaptureHeight + CaptureGap);
        // the keyboard takes the foot of the screen: the hero goes up and what was found shows above it
        if (state.On == Screen::Games && state.Keys) return HeroOn(state) ? HeroHeight + BlockGap : 0;
        if (state.On != Screen::Games || state.In != Zone::Grid) return 0;
        const int row = state.Gi / (std::max)(1, state.Cols);
        return row >= 1 ? (std::max)(0.0f, GridTop(state) + row * RowPitch - FocusRow) : 0;
    }

    const Game* HeroGame(const State& state)
    {
        if (!state.Running) return Continue(state);
        const auto known = Find(state, state.Now.Id);
        return known ? known : &state.Now;
    }

    const Game* Behind(const State& state)
    {
        if (state.On == Screen::Games && state.In == Zone::Grid)
            if (const auto list = List(state); state.Gi >= 0 && state.Gi < Count(list.size())) return &state.Games[list[state.Gi]];
        if (const auto hero = HeroGame(state)) return hero;
        return state.Games.empty() ? nullptr : &state.Games[0];
    }

    float Glow(const State& state) { return state.On == Screen::Detail || state.On == Screen::Viewer ? 0 : state.On == Screen::Games ? 0.42f : 0.2f; }

    Look Seen(const State& state)
    {
        const auto of = [](int part, int index) { return part * 10000 + index; }; // a part holds fewer things than that (MaxGames)
        Look look;
        look.Focus = state.Note != Notice::None ? of(0, state.*NoteRow(state)) // a notice takes every press
            : state.On == Screen::Detail ? of(1, state.Di) : state.On == Screen::Controls ? of(2, state.Ci) : state.On == Screen::Captures ? of(3, state.Ki)
            : state.On == Screen::Viewer ? of(7, state.Ki)
            : state.In == Zone::Hero ? of(4, state.Hi) : state.In == Zone::Filters ? of(5, state.Fi) : of(6, state.Gi);
        look.Scroll = ScrollY(state);
        look.Glow = Glow(state);
        look.On = state.On;
        if (const auto behind = Behind(state)) look.Behind = behind->Id;
        look.Note = state.Note;
        return look;
    }

    void Rest(Motion& motion, const State& state)
    {
        for (auto& at : motion.At) at = Never; // long over on any clock
        motion.Waits = motion.Left = Never;
        motion.Was = Seen(state);
        motion.ScrollFrom = motion.ScrollTo = motion.Was.Scroll;
    }

    void Begin(Motion& motion, Moved move, double now) { motion.At[static_cast<int>(move)] = now; }

    void Opening(Motion& motion, double now) { motion.Waits = now; }

    void Fronted(Motion& motion, double now)
    {
        if (now < motion.Waits + WaitMs) Begin(motion, Moved::Open, now);
        motion.Waits = Never;
    }

    void Leave(Motion& motion, double now) { motion.Left = now; }

    float Leaving(const Motion& motion, double now)
    {
        return motion.Left <= Never ? 0 : static_cast<float>((std::min)(1.0, (std::max)(0.0, (now - motion.Left) / LeaveMs)));
    }

    float Progress(const Motion& motion, Moved move, double now, bool animate)
    {
        if (move == Moved::Open && now < motion.Waits + WaitMs) return 0; // in the dark until the window is in front
        if (!animate) return 1;
        const int i = static_cast<int>(move);
        return static_cast<float>((std::min)(1.0, (std::max)(0.0, (now - motion.At[i]) / MoveMs[i])));
    }

    float ScrollAt(const Motion& motion, double now, bool animate)
    {
        const float left = 1 - Progress(motion, Moved::Scroll, now, animate);
        return motion.ScrollFrom + (motion.ScrollTo - motion.ScrollFrom) * (1 - left * left * left); // ease out
    }

    void Follow(Motion& motion, const State& state, double now, bool animate)
    {
        const auto look = Seen(state);
        const auto& was = motion.Was;
        if (look.On != was.On)
        {
            motion.ScrollFrom = motion.ScrollTo = look.Scroll; // another page comes in at its own place, not pushed there from the last one's
            Begin(motion, Moved::Page, now);
        }
        else if (look.Scroll != motion.ScrollTo)
        {
            motion.ScrollFrom = ScrollAt(motion, now, animate); // from where the page is, also in the middle of a push
            motion.ScrollTo = look.Scroll;
            Begin(motion, Moved::Scroll, now);
        }
        if (look.Focus != was.Focus && (look.Note == Notice::None) == (was.Note == Notice::None)) Begin(motion, Moved::Focus, now);
        if (look.Behind != was.Behind || look.Glow != was.Glow)
        {
            // shortcut: a change in the middle of another starts from the picture that one was going to, whole (what was left of the
            // first is jumped); keep a third picture if holding a direction over the covers shows it
            motion.BehindFrom = was.Behind;
            motion.GlowFrom = was.Glow;
            Begin(motion, Moved::Tint, now);
        }
        if (look.Note != was.Note && look.Note != Notice::None) Begin(motion, Moved::Note, now);
        motion.Was = look;
    }

    bool Moving(const Motion& motion, double now, bool animate, bool front)
    {
        if (!animate || !front) return false;
        if (now < motion.Left + LeaveMs) return true;
        for (int i = 0; i < static_cast<int>(Moved::Count); i++)
            if (now < motion.At[i] + MoveMs[i]) return true;
        return false;
    }

    Step Feed(State& s, const std::wstring& line)
    {
        Step step;
        s.Sound = Cue::None; // a line is heard only as what it opens (couch mode, a notice) or as the button it carries (Press)
        if (line.size() > MaxLine) return step;
        const auto f = Split(line);
        const auto& what = f[0];
        const size_t n = f.size();
        const auto note = s.Note;
        long long v = 0;
        if (what == L"show" || what == L"hide") s.Dim = false; // a window that opens isn't dark, nor one that isn't seen
        if (what == L"show")
        {
            // With a game open behind: "playing now". After a game closed ("closed") the focus stays where it was; a new opening
            // starts on the first cover.
            s.Note = Notice::None;
            s.On = Screen::Games;
            s.Typing = false;
            if (n < 2 || f[1] != L"closed") s.Query.clear(); // a new opening starts with every game
            if (s.Running) { s.In = Zone::Hero; s.Hi = 0; }
            else if (n < 2 || f[1] != L"closed") { s.In = Zone::Grid; s.Gi = 0; }
            step.Show = true;
            s.Sound = Cue::Open;
        }
        else if (what == L"hide") { s.Note = Notice::None; s.Held = false; s.Typing = false; step.Hide = true; }
        else if (what == L"typed" && n == 3 && FieldOpen(s) && Number(f[1], 0, 1, v) && f[2].size() <= MaxQuery)
        {
            // from a paired phone, through the engine: the field's whole text, and Enter
            s.Dim = false;
            // Enter on the phone's untouched (empty) field confirms what is here: it erases nothing
            if (v == 0 || !f[2].empty()) SetQuery(s, f[2]);
            if (v == 1) { s.Keys = false; step.Do = Press(s, Button::A); }
            step.Changed = true;
        }
        else if (what == L"quit") step.Quit = true;
        else if (what == L"pad" && n == 2)
        {
            Button button;
            if (!ButtonOf(f[1], button)) return step;
            const bool typing = s.Typing;
            step.Do = Press(s, button);
            if (!typing && s.Typing) { s.Keys = true; s.Key = FirstLetter; } // the controller has no keys of its own
        }
        else if (what == L"sheet-begin" && n == 2) { s.PageIncoming = {}; s.PageIncoming.Id = f[1]; s.PageArriving = true; return step; }
        else if (what == L"session" && n == 7)
        {
            Session one;
            long long minutes = 0, fps = 0, low = 0, cpu = 0, gpu = 0;
            if (s.PageArriving && s.PageIncoming.Sessions.size() < MaxSessions && Number(f[1], 0, LLONG_MAX / 2, one.Start) && Number(f[2], 0, 99999, minutes)
                && Number(f[3], -1, 9999, fps) && Number(f[4], -1, 9999, low) && Number(f[5], -1, 200, cpu) && Number(f[6], -1, 200, gpu))
            {
                one.Minutes = static_cast<int>(minutes); one.Fps = static_cast<int>(fps); one.Low = static_cast<int>(low);
                one.Cpu = static_cast<int>(cpu); one.Gpu = static_cast<int>(gpu);
                s.PageIncoming.Sessions.push_back(one);
            }
            return step;
        }
        else if (what == L"sheet-settings" && n >= 7 && n <= 7 + MaxGpus)
        {
            // inside a block: the arriving page's; alone: the answer to a change, for the page that is open
            auto& page = s.PageArriving ? s.PageIncoming : s.Page;
            long long grey = 0, fps = 0, gpu = 0, hdr = 0, vibrance = 0, light = 0;
            if (!Number(f[1], 0, 63, grey) || !Number(f[2], 0, 1000, fps) || !Number(f[3], -1, static_cast<long long>(n) - 8, gpu) || !Number(f[4], -1, 1, hdr)
                || !Number(f[5], -1, 100, vibrance) || !Number(f[6], -1, LightColorCount - 1, light)) return step;
            page.Grey = static_cast<int>(grey); page.Fps = static_cast<int>(fps); page.Gpu = static_cast<int>(gpu);
            page.Hdr = static_cast<int>(hdr); page.Vibrance = static_cast<int>(vibrance); page.Light = static_cast<int>(light);
            page.Gpus.assign(f.begin() + 7, f.end());
            if (s.PageArriving) return step;
        }
        else if (what == L"sheet-end")
        {
            if (!s.PageArriving) return step;
            s.Page = std::move(s.PageIncoming);
            s.PageIncoming = {};
            s.PageArriving = false;
        }
        else if (what == L"games-begin") { s.Incoming.clear(); return step; }
        else if (what == L"game" && n == 10)
        {
            Game g{ f[1], f[2], f[3], f[4], f[5], f[6], f[9] };
            if (!g.Id.empty() && !g.Name.empty() && s.Incoming.size() < MaxGames && Number(f[7], 0, LLONG_MAX / 2, g.LastPlayed) && Number(f[8], 0, INT_MAX, v))
            {
                g.Minutes = static_cast<int>(v);
                s.Incoming.push_back(std::move(g));
            }
            return step;
        }
        else if (what == L"games-end") { s.Games = std::move(s.Incoming); s.Incoming.clear(); }
        else if (what == L"running" && n == 1)
        {
            if (s.Running && s.In == Zone::Hero) s.In = Zone::Grid; // the focus doesn't land on "Play" of the game that just closed
            if (s.Note == Notice::Stuck) s.Note = Notice::None; // it closed by itself: nothing left to force
            s.Running = false;
            s.Now = {};
            s.Since = 0;
        }
        else if (what == L"running" && n == 6 && Number(f[5], 0, LLONG_MAX / 2, v))
        {
            s.Running = true;
            s.Now = {};
            s.Now.Id = f[1]; s.Now.Name = f[2]; s.Now.Launcher = f[3]; s.Now.Profile = f[4];
            s.Since = v;
        }
        else if (what == L"gamemode" && n == 2 && Number(f[1], 0, 1, v)) s.Gamemode = v == 1;
        else if (what == L"profiles" && n >= 2 && Number(f[1], 0, 1000, v))
        {
            s.Profiles.assign(f.begin() + 2, f.end());
            s.Profile = static_cast<int>(v);
        }
        else if (what == L"audio" && n == 3 && Number(f[1], 0, 100, v))
        {
            long long muted = 0;
            if (!Number(f[2], 0, 1, muted)) return step;
            s.Volume = static_cast<int>(v);
            s.Muted = muted == 1;
        }
        else if (what == L"outputs" && n >= 2 && n % 2 == 0 && Number(f[1], 0, 1000, v))
        {
            s.Outputs.clear();
            for (size_t i = 2; i + 1 < n; i += 2) s.Outputs.push_back({ f[i], f[i + 1] });
            s.Out = static_cast<int>(v);
        }
        else if (what == L"battery" && (n == 2 || n == 3) && Number(f[1], -1, 3, v))
        {
            long long percent = -1;
            if (n == 3 && !Number(f[2], 0, 100, percent)) return step;
            s.Battery = static_cast<int>(v);
            s.Percent = static_cast<int>(percent);
        }
        else if (what == L"controller" && n == 2 && (f[1] == L"ps" || f[1] == L"xbox")) s.Icons = f[1] == L"ps" ? Pad::PlayStation : Pad::Xbox;
        else if (what == L"captures-begin") { s.Arriving.clear(); return step; }
        else if (what == L"capture" && n == 4)
        {
            if ((f[1] == L"c" || f[1] == L"s") && !f[3].empty() && s.Arriving.size() < MaxCaptures && Number(f[2], -1, 359999, v))
                s.Arriving.push_back({ f[3], f[1] == L"c", static_cast<int>(v) });
            return step;
        }
        else if (what == L"captures-end") { s.Captures = std::move(s.Arriving); s.Arriving.clear(); }
        else if (what == L"display" && n == 4 && Number(f[1], 0, 2, v))
        {
            long long screens = 0, hdr = 0;
            if (!Number(f[2], 1, 99, screens) || !Number(f[3], -1, 1, hdr)) return step;
            s.Where = static_cast<int>(v);
            s.Screens = static_cast<int>(screens);
            s.Hdr = static_cast<int>(hdr);
        }
        else if (what == L"tv" && n == 4 && Number(f[1], 0, 1, v))
        {
            long long configured = 0, atStart = 0;
            if (!Number(f[2], 0, 1, configured) || !Number(f[3], 0, 1, atStart)) return step;
            s.Tv = v == 1;
            s.TvConfigured = configured == 1;
            s.TvAtStart = atStart == 1;
        }
        else if (what == L"tv-screens" && n >= 4 && n <= 4 + 8 && Number(f[1], -1, 7, v))
        {
            long long output = 0, hdr = 0;
            if (!Number(f[2], -1, 15, output) || !Number(f[3], 0, 2, hdr)) return step;
            s.TvScreens.assign(f.begin() + 4, f.end());
            s.TvScreen = static_cast<int>(v);
            s.TvOutput = static_cast<int>(output);
            s.TvHdr = static_cast<int>(hdr);
        }
        else if (what == L"light" && n == 3 && Number(f[1], 0, LightModeCount - 1, v))
        {
            long long color = 0;
            if (!Number(f[2], 0, LightColorCount - 1, color)) return step;
            s.Light = static_cast<int>(v);
            s.LightColor = static_cast<int>(color);
        }
        // The controller test's lines count only while it is open: one that comes after it was left changes nothing.
        else if (what == L"padtest" && n == 8)
        {
            long long a[7]{};
            for (int i = 0; i < 7; i++) if (!Number(f[i + 1], i < 4 ? -1000 : 0, i < 6 ? 1000 : 0xFFFFFFFFLL, a[i])) return step;
            if (s.Note != Notice::PadTest) return step;
            auto& t = s.Test;
            t.Lx = static_cast<int>(a[0]); t.Ly = static_cast<int>(a[1]); t.Rx = static_cast<int>(a[2]); t.Ry = static_cast<int>(a[3]);
            t.L2 = static_cast<int>(a[4]); t.R2 = static_cast<int>(a[5]);
            t.Buttons = static_cast<unsigned>(a[6]);
            t.Seen |= t.Buttons;
            t.Live = true;
        }
        else if (what == L"padrest" && n == 9)
        {
            long long a[8]{};
            for (int i = 0; i < 8; i++) if (!Number(f[i + 1], -2000, 2000, a[i])) return step;
            if (s.Note != Notice::PadTest) return step;
            for (int i = 0; i < 8; i++) s.Test.Rest[i] = static_cast<int>(a[i]);
            s.Test.Rested = true;
        }
        else if (what == L"padtest-end")
        {
            if (s.Note != Notice::PadTest) return step;
            s.Note = Notice::Pads; // B was held on the controller, or couch mode left the front
        }
        else if (what == L"notice" && n == 4 && (f[1] == L"battery" || f[1] == L"crash" || f[1] == L"download") && Number(f[3], -1, 100, v))
        {
            const Alert alert{ f[1] == L"battery" ? AlertKind::Battery : f[1] == L"crash" ? AlertKind::Crash : AlertKind::Download, f[2].substr(0, 120), static_cast<int>(v) };
            if (alert.Kind != AlertKind::Battery && alert.Name.empty()) return step;
            s.Alerts.insert(s.Alerts.begin(), alert);
            if (s.Alerts.size() > MaxAlerts) s.Alerts.resize(MaxAlerts);
            step.Corner = AlertText(alert);
            s.Sound = Cue::Notice;
            step.Changed = true;
            return step; // in a corner: nothing of the focus or of an open notice changes
        }
        else if (what == L"done" && n == 3 && f[1] == L"tv-missed")
        {
            // each of the three names once, however often the line says it: the text below has a fixed size
            const std::wstring said = L"," + f[2] + L",";
            std::wstring missed;
            const std::pair<const wchar_t*, const wchar_t*> parts[] = { { L",screen,", Text::TvMissedScreen() }, { L",sound,", Text::TvMissedSound() }, { L",hdr,", Text::TvMissedHdr() } };
            for (const auto& [part, name] : parts)
                if (said.find(part) != std::wstring::npos) missed += (missed.empty() ? L"" : L", ") + std::wstring(name);
            if (missed.empty()) return step;
            wchar_t text[400]{};
            swprintf_s(text, Text::TvMissed(), missed.c_str());
            step.Said = text;
        }
        else if (what == L"note" && n == 2 && (f[1] == L"gamebar" || f[1] == L"stuck"))
        {
            if (s.Note == Notice::Display) return step; // the count's question stays up: its time is running
            if (s.Note == Notice::PadTest) step.Do = { Act::PadTest, {}, 0 }; // a question about the game comes first: the test ends
            s.Note = f[1] == L"gamebar" ? Notice::GameBar : Notice::Stuck;
            s.Ni = s.Note == Notice::GameBar ? 1 : 0; // on the recommended button; never on "Force"
        }
        else if (what == L"note" && n == 3 && f[1] == L"display" && Number(f[2], 0, 15, v))
        {
            // The seconds left of a switch of where the picture is shown; 0: it is over (kept, or put back).
            if (s.Note != Notice::None && s.Note != Notice::Display) return step;
            if (v > 0 && s.Note == Notice::None) s.Ni = 0; // on "Keep": A keeps it, as the question says
            s.Note = v > 0 ? Notice::Display : Notice::None;
            s.Seconds = static_cast<int>(v);
        }
        else if (what == L"done" && n == 2)
        {
            step.Toast = f[1] == L"closed" ? Text::GameClosed() : f[1] == L"force-refused" ? Text::ForceRefused() : f[1] == L"gamebar-closed" ? Text::GameBarClosed()
                : f[1] == L"play-failed" ? Text::PlayFailed() : f[1] == L"capture-failed" ? Text::CaptureFailed() : f[1] == L"display-back" ? Text::DisplayWentBack()
                : f[1] == L"hold-needs-game" ? Text::HoldNeedsGame() : f[1] == L"failed" ? Text::ActionFailed()
                : f[1] == L"tv-saved" ? Text::TvSaved() : f[1] == L"shot-saved" ? Text::ShotSaved() : f[1] == L"shot-failed" ? Text::ShotFailed()
                : f[1] == L"clip-saved" ? Text::ClipSaved() : f[1] == L"replay-off" ? Text::ReplayOff()
                : f[1] == L"replay-not-recording" || f[1] == L"replay-unavailable" ? Text::ReplayNotRecording() : nullptr;
            // The setup opened by TV mode's first press: saved, TV mode goes on (the engine reads the choice it just saved); not
            // saved, it doesn't.
            if (f[1] == L"tv-saved" && s.TvThen) step.Do = { Act::Tv, {}, 1 };
            if (f[1] == L"tv-saved" || f[1] == L"failed") s.TvThen = false;
            if (!step.Toast) return step;
        }
        else return step;
        Clamp(s);
        if (note == Notice::None && s.Note != Notice::None) s.Sound = Cue::Notice;
        step.Changed = true;
        return step;
    }

    std::wstring Verb(const Action& a)
    {
        switch (a.What)
        {
        case Act::Play: return L"play\t" + a.Text;
        case Act::Back: return L"back";
        case Act::CloseGame: return L"close-game";
        case Act::ForceClose: return L"force-close";
        case Act::Volume: return L"volume\t" + std::to_wstring(a.Value);
        case Act::Mute: return L"mute\t" + std::to_wstring(a.Value);
        case Act::Output: return L"output\t" + a.Text;
        case Act::Gamemode: return L"gamemode\t" + std::to_wstring(a.Value);
        case Act::Profile: return L"profile\t" + std::to_wstring(a.Value);
        case Act::Power: return L"power\t" + a.Text;
        case Act::GameBarClose: return L"gamebar-close";
        case Act::Captures: return L"captures";
        case Act::OpenCapture: return L"capture\t" + a.Text;
        case Act::Where: return L"display\t" + std::to_wstring(a.Value);
        case Act::Hdr: return L"hdr\t" + std::to_wstring(a.Value);
        case Act::DisplayKeep: return L"display-keep";
        case Act::DisplayBack: return L"display-back";
        case Act::Tv: return L"tv\t" + std::to_wstring(a.Value);
        case Act::TvScreens: return L"tv-screens";
        case Act::TvSetup: return L"tv-setup\t" + a.Text;
        case Act::Sheet: return L"sheet\t" + a.Text;
        case Act::GameSet: return L"game-set\t" + std::to_wstring(a.Value);
        case Act::GameCaptures: return L"game-captures\t" + std::to_wstring(a.Value);
        case Act::Light: return L"light\t" + std::to_wstring(a.Value);
        case Act::PadTest: return L"padtest\t" + std::to_wstring(a.Value);
        default: return {};
        }
    }

    std::wstring AlertText(const Alert& a)
    {
        wchar_t text[400]{};
        if (a.Kind == AlertKind::Battery)
        {
            if (a.Value >= 0) swprintf_s(text, Text::AlertBatteryPercent(), a.Value);
            else wcscpy_s(text, Text::AlertBattery());
        }
        else swprintf_s(text, a.Kind == AlertKind::Crash ? Text::AlertCrash() : Text::AlertDownload(), a.Name.c_str());
        return text;
    }

    bool Idle(State& state, long long idleMs, long long afterMs, bool front)
    {
        if (state.Dim || afterMs <= 0 || !front || idleMs < afterMs) return false;
        return state.Dim = true;
    }

    bool Wake(State& state)
    {
        if (!state.Dim) return false;
        state.Dim = false;
        return true;
    }

    long long DimAfterMs(int minutes, long long windowsSeconds)
    {
        const long long mine = minutes > 0 ? minutes * 60000LL : 0;
        const long long off = windowsSeconds > 0 ? windowsSeconds * 1000 : 0;
        const long long before = off > 0 ? (std::max)(1000LL, off - (std::min)(30000LL, off / 2)) : 0; // 30 s before, or halfway when that is sooner
        if (!mine) return 0; // the user turned it off: Windows' own time still applies to the screen
        return before && before < mine ? before : mine;
    }

    std::vector<std::wstring> FavoriteIds(const std::wstring& startConfig)
    {
        std::vector<std::wstring> ids;
        const size_t prefix = wcslen(KosStart::GamePrefix);
        for (const auto& pin : KosStart::ParseConfig(startConfig).Pins)
            if (pin.rfind(KosStart::GamePrefix, 0) == 0) ids.push_back(pin.substr(prefix));
        return ids;
    }

    bool PageOn(const State& s) { return !s.Page.Id.empty() && Same(s.Page.Id, s.Detail); }

    bool SettingGrey(const State& s, int setting)
    {
        constexpr int own[SheetSettings] = { GreyFpsHeld, GreyNoGpu, GreyNoHdr, GreyNoVibrance, GreyNoLight };
        return setting < 0 || setting >= SheetSettings || (s.Page.Grey & (GreyNoProgram | own[setting])) != 0;
    }

    std::wstring SettingText(const State& s, int setting)
    {
        const auto& p = s.Page;
        if (p.Grey & GreyNoProgram) return Text::GreyNoProgram();
        wchar_t text[64]{};
        switch (setting)
        {
        case 0:
            if (p.Grey & GreyFpsHeld) return Text::GreyFpsHeld();
            if (p.Fps <= 0) return Text::SettingDefault();
            swprintf_s(text, Text::SettingFps(), p.Fps);
            return text;
        case 1:
            if (p.Grey & GreyNoGpu) return Text::GreyNoGpu();
            return p.Gpu >= 0 && p.Gpu < Count(p.Gpus.size()) ? p.Gpus[p.Gpu] : std::wstring(Text::SettingDefault());
        case 2:
            if (p.Grey & GreyNoHdr) return Text::GreyNoHdr();
            return p.Hdr < 0 ? Text::SettingDefault() : p.Hdr ? Text::TvHdrOn() : Text::TvHdrOff();
        case 3:
            if (p.Grey & GreyNoVibrance) return Text::GreyNoVibrance();
            if (p.Vibrance < 0) return Text::SettingDefault();
            swprintf_s(text, L"%d%%", p.Vibrance);
            return text;
        default:
            if (p.Grey & GreyNoLight) return Text::GreyNoLight();
            return p.Light < 0 ? Text::SettingDefault() : LightColorName(p.Light);
        }
    }

    const wchar_t* LightColorName(int color)
    {
        const wchar_t* const names[LightColorCount] = { Text::ColorBlue(), Text::ColorRed(), Text::ColorGreen(), Text::ColorYellow(), Text::ColorPink(), Text::ColorCyan(),
            Text::ColorOrange(), Text::ColorWhite() };
        return color >= 0 && color < LightColorCount ? names[color] : L"";
    }

    std::wstring SessionText(const Session& one, int offsetMinutes)
    {
        // the local day and time from the seconds: the days since 1970 as a date of the calendar
        const long long local = one.Start + offsetMinutes * 60LL, z = local / 86400 + 719468, era = z / 146097, doe = z - era * 146097;
        const long long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365, doy = doe - (365 * yoe + yoe / 4 - yoe / 100), mp = (5 * doy + 2) / 153;
        const int day = static_cast<int>(doy - (153 * mp + 2) / 5 + 1), month = static_cast<int>(mp < 10 ? mp + 3 : mp - 9), minute = static_cast<int>(local % 86400 / 60);
        wchar_t text[96]{};
        swprintf_s(text, Text::SessionWhen(), Text::Portuguese ? day : month, Text::Portuguese ? month : day, minute / 60, minute % 60);
        const std::wstring dot = L"  \u00B7  ";
        std::wstring line = text + dot + Duration(one.Minutes);
        const auto add = [&](const wchar_t* format, int value)
        {
            if (value < 0) return; // not measured: not said
            swprintf_s(text, format, value);
            line += dot + text;
        };
        add(Text::SessionFps(), one.Fps);
        add(Text::SessionLow(), one.Low);
        add(Text::SessionCpu(), one.Cpu);
        add(Text::SessionGpu(), one.Gpu);
        return line;
    }

    std::vector<std::wstring> HiddenIds(const std::wstring& startConfig) { return KosStart::ParseConfig(startConfig).Hidden; }

    int ToggleHidden(std::wstring& startConfig, const std::wstring& id)
    {
        auto config = KosStart::ParseConfig(startConfig);
        auto& hidden = config.Hidden;
        const auto it = std::find_if(hidden.begin(), hidden.end(), [&](const std::wstring& h) { return Same(h, id); });
        const bool was = it != hidden.end();
        if (was) hidden.erase(it);
        else if (hidden.size() >= KosStart::MaxHidden || id.size() >= 1024 || !KosStart::GamePinOk(KosStart::GamePrefix + id)) return -1;
        else hidden.push_back(id);
        startConfig = KosStart::WriteConfig(config);
        return was ? 0 : 1;
    }

    int ToggleFavorite(std::wstring& startConfig, const std::wstring& id)
    {
        auto config = KosStart::ParseConfig(startConfig);
        auto& pins = config.Pins;
        const auto pin = KosStart::GamePrefix + id;
        const auto it = std::find_if(pins.begin(), pins.end(), [&](const std::wstring& p) { return Same(p, pin); });
        const bool pinned = it != pins.end();
        if (pinned) pins.erase(it);
        else if (pins.size() >= 24 || !KosStart::GamePinOk(pin)) return -1; // KOS Start's own limit and its own check of a game pin
        else pins.push_back(pin);
        startConfig = KosStart::WriteConfig(config);
        return pinned ? 0 : 1;
    }

    std::wstring When(long long played, long long now, int offsetMinutes)
    {
        if (played <= 0) return Text::Never();
        const long long local = played + offsetMinutes * 60LL, localNow = now + offsetMinutes * 60LL;
        const long long days = localNow / 86400 - local / 86400; // both after 1970: plain division is the calendar day
        const int minute = static_cast<int>(local % 86400 / 60);
        wchar_t text[64]{};
        if (days <= 0) swprintf_s(text, Text::Today(), minute / 60, minute % 60);
        else if (days == 1) swprintf_s(text, Text::Yesterday(), minute / 60, minute % 60);
        else if (days < 7) swprintf_s(text, Text::DaysAgo(), static_cast<int>(days));
        else if (days < 14) wcscpy_s(text, Text::WeekAgo());
        else if (days < 30) swprintf_s(text, Text::WeeksAgo(), static_cast<int>(days / 7));
        else if (days < 60) wcscpy_s(text, Text::MonthAgo());
        else if (days < 365) swprintf_s(text, Text::MonthsAgo(), static_cast<int>(days / 30));
        else wcscpy_s(text, Text::LongAgo());
        return text;
    }

    std::wstring Duration(int minutes)
    {
        wchar_t text[48]{};
        if (minutes < 60) swprintf_s(text, Text::Minutes(), (std::max)(0, minutes));
        else if (minutes >= 600 || minutes % 60 == 0) swprintf_s(text, Text::Hours(), minutes / 60);
        else swprintf_s(text, Text::HoursMinutes(), minutes / 60, minutes % 60);
        return text;
    }

    std::wstring Store(const std::wstring& launcher) { return launcher == L"Added" ? Text::StoreAdded() : launcher; }
}
