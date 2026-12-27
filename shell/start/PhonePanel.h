#pragma once
// The phone's panel, drawn in the quick panel's own window, beside it: one window, so both open, move, take the keyboard and close as one.
// Without a phone connected at the opening none of this is there and the window is the quick panel's alone. A click never waits for the
// phone: what is drawn is the last the engine said. Included by Panel.h, after its drawing helpers.

namespace
{
    const float PhoneGap = 12, PhoneAway = PanelW + PhoneGap;
    extern bool g_phoneShown;
    /// How much lower its parts stand as a page of the quick panel: under the page's head.
    float PhoneDown() { return g_phoneShown ? 0 : HeadH - 12; }
    struct PhoneCard { std::wstring Name; long long Size = 0, Moved = 0; bool On = false, Out = false; bool operator==(const PhoneCard&) const = default; };
    extern PhoneView g_phone;
    extern PhoneCard g_phoneMove;
    /// The call's card and the transfer's stand above the list while there is one.
    float PhoneCallH() { return g_phone.CallId.empty() ? 0.0f : g_phone.CallDecline || g_phone.CallSilence ? 100.0f : 68.0f; }
    float PhoneList() { return 160 + PhoneDown() + PhoneCallH() + (g_phoneMove.On ? 56 : 0); }
    PhoneCard g_phoneMove;              // the file going, else the picture coming
    PhoneView g_phone;                  // the menu thread's copy, with what was just asked already done
    unsigned g_phoneSeq;
    bool g_phoneWanted, g_phoneShown;   // a phone was there at the opening; and it stands beside the quick panel
    bool g_phonePage;                   // the screen has no room for both: a bar on the quick panel's main page opens it as a page
    bool g_phoneLeft = true;            // to the quick panel's left
    float g_quickX = Margin, g_hitX;    // where the quick panel starts in the window; what PHitAdd moves a part by
    float g_phoneScroll, g_phoneMax;
    std::map<std::wstring, int> g_noteNumbers; int g_noteNext; // a notification's Arg: it stays when others come above it
    std::wstring g_noteOpen, g_reply;   // the notification shown whole, and the answer being typed to it
    std::wstring g_said; ULONGLONG g_saidUntil;
    std::map<std::wstring, com_ptr<ID2D1Bitmap>> g_phoneIcons; ID2D1RenderTarget* g_phoneIconsFor;

    int NoteNumber(const std::wstring& id) { const auto [it, first] = g_noteNumbers.try_emplace(id, g_noteNext); if (first) g_noteNext++; return it->second; }
    const PhoneNote* NoteOf(int number)
    {
        for (const auto& n : g_phone.Notes) if (const auto it = g_noteNumbers.find(n.Id); it != g_noteNumbers.end() && it->second == number) return &n;
        return nullptr;
    }
    const UINT_PTR DropTick = 3;
    bool g_dropOver; // files are held over the phone's panel
    /// Files may be dropped: the phone takes them, and its panel is on screen.
    bool DropMay() { return g_phone.Files && (g_phoneShown || g_page == PPage::Phone); }

    void PhoneSay(const wchar_t* text) { g_said = text; g_saidUntil = GetTickCount64() + 3000; }

    /// The newest of what the engine said; true when it is something new. A phone that left takes its half of the panel with it; one that
    /// came shows at the next opening.
    bool TakePhone()
    {
        std::vector<std::pair<std::wstring, bool>> done;
        {
            std::lock_guard g(g_phoneLock);
            if (g_phoneShared.Seq == g_phoneSeq) return false;
            g_phoneSeq = g_phoneShared.Seq;
            g_phone = g_phoneShared.View;
            const auto& m = g_phoneShared.Out.On ? g_phoneShared.Out : g_phoneShared.In;
            g_phoneMove = { m.Name, m.Size, m.Moved, m.On && !m.Name.empty(), g_phoneShared.Out.On };
            done.swap(g_phoneShared.Done);
        }
        for (const auto& [what, ok] : done)
            if (what == L"file") PhoneSay(ok ? Text::PhoneFileSent() : Text::PhoneFileFailed());
            else if (what == L"big") PhoneSay(Text::PhoneFileBig());
            else if (what == L"photo") PhoneSay(ok ? Text::PhonePhotoSaved() : Text::PhonePhotoFailed());
            else if (what == L"text") PhoneSay(ok ? Text::PhoneTextHere() : Text::PhoneTextFailed());
            else if (what == L"clip") PhoneSay(ok ? Text::PhoneClipSent() : Text::PhoneFailed());
            else if (!ok) PhoneSay(what == L"dnd" && g_phone.Dnd == 1 ? Text::PhoneDndKept() : Text::PhoneFailed());
            else if (what == L"reply") PhoneSay(Text::PhoneSent());
        if (!g_noteOpen.empty() && std::none_of(g_phone.Notes.begin(), g_phone.Notes.end(), [](const PhoneNote& n) { return n.Id == g_noteOpen; })) { g_noteOpen.clear(); g_reply.clear(); if (g_panelFocus.What == PAct::PhReply) g_panelFocus = {}; } // its field is gone: the keys are the panel's again
        if (!g_phone.There)
        {
            g_phoneWanted = false;
            if (g_panelFocus.What >= PAct::PhRing && g_panelFocus.What <= PAct::PhDecline) g_panelFocus = {}; // it was on one of the phone's parts
            g_noteNumbers.clear(); g_phoneIcons.clear(); g_said.clear(); g_phoneScroll = 0;
            if (!IsWindowVisible(g_panel) && g_panelDib) // the last picture, with its notifications
            {
                DeleteDC(g_panelDc); g_panelDc = nullptr; // first: a bitmap in use isn't deleted
                DeleteObject(g_panelDib); g_panelDib = nullptr; g_panelDibSize = {};
            }
        }
        return true;
    }

    /// The app's icon (a PNG) or a picture's small copy (a JPEG), decoded once, small ones only; or null.
    ID2D1Bitmap* PhoneIcon(const std::wstring& id, bool photo = false)
    {
        if (id.empty() || g_dry) return nullptr;
        if (g_phoneIconsFor != g_rt.get()) { g_phoneIcons.clear(); g_phoneIconsFor = g_rt.get(); }
        if (const auto it = g_phoneIcons.find(id); it != g_phoneIcons.end()) return it->second.get();
        std::wstring text;
        { std::lock_guard g(g_phoneLock); const auto& from = photo ? g_phoneShared.Photos : g_phoneShared.Icons; if (const auto it = from.find(id); it != from.end()) text = it->second; }
        if (text.empty()) return nullptr; // it may still come
        com_ptr<ID2D1Bitmap> bitmap;
        BYTE png[MaxPhoneThumb + 3]; DWORD size = sizeof png;
        const UINT most = photo ? 320 : 96;
        com_ptr<IWICStream> stream; com_ptr<IWICBitmapDecoder> decoder; com_ptr<IWICBitmapFrameDecode> frame; com_ptr<IWICFormatConverter> converter;
        UINT w = 0, h = 0;
        if (g_wic && CryptStringToBinaryW(text.c_str(), static_cast<DWORD>(text.size()), CRYPT_STRING_BASE64, png, &size, nullptr, nullptr)
            && SUCCEEDED(g_wic->CreateStream(stream.put())) && SUCCEEDED(stream->InitializeFromMemory(png, size))
            && SUCCEEDED(g_wic->CreateDecoder(photo ? GUID_ContainerFormatJpeg : GUID_ContainerFormatPng, nullptr, decoder.put())) && SUCCEEDED(decoder->Initialize(stream.get(), WICDecodeMetadataCacheOnLoad)) // that kind only, whatever the bytes say
            && SUCCEEDED(decoder->GetFrame(0, frame.put())) && SUCCEEDED(frame->GetSize(&w, &h)) && w >= 1 && w <= most && h >= 1 && h <= most
            && SUCCEEDED(g_wic->CreateFormatConverter(converter.put())) && SUCCEEDED(converter->Initialize(frame.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
            g_rt->CreateBitmapFromWicBitmap(converter.get(), nullptr, bitmap.put());
        return (g_phoneIcons[id] = bitmap).get();
    }

    com_ptr<IDWriteTextLayout> Wrapped(const std::wstring& text, float width)
    {
        com_ptr<IDWriteTextLayout> layout;
        if (SUCCEEDED(g_dw->CreateTextLayout(text.c_str(), static_cast<UINT32>(text.size()), g_text[1][0].get(), width, 4000, layout.put())))
        {
            layout->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
            layout->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
            layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        }
        return layout;
    }

    std::wstring NoteTime(long long unixMs)
    {
        const ULONGLONG ticks = static_cast<ULONGLONG>(unixMs) * 10000 + 116444736000000000ull;
        const FILETIME utc{ static_cast<DWORD>(ticks), static_cast<DWORD>(ticks >> 32) };
        FILETIME local; SYSTEMTIME t, now;
        if (!FileTimeToLocalFileTime(&utc, &local) || !FileTimeToSystemTime(&local, &t)) return {};
        GetLocalTime(&now);
        wchar_t text[16];
        if (t.wYear == now.wYear && t.wMonth == now.wMonth && t.wDay == now.wDay) swprintf_s(text, L"%d:%02d", t.wHour, t.wMinute);
        else swprintf_s(text, L"%02d/%02d", Text::Portuguese ? t.wDay : t.wMonth, Text::Portuguese ? t.wMonth : t.wDay);
        return text;
    }

    void PhoneHit(const D2D1_RECT_F& r, PAct what, int arg = 0, bool list = true) { PHitAdd(r, what, arg); g_panelHits.back().Phone = true; g_panelHits.back().List = list; }

    std::wstring PhoneCallText()
    {
        wchar_t text[256];
        if (g_phone.Caller.empty()) return Text::PhoneCallNobody();
        _snwprintf_s(text, _TRUNCATE, Text::PhoneCallFormat(), g_phone.Caller.c_str());
        return text;
    }

    /// The battery as the wide bars are: light up to its charge, with the phone's name, what it is doing and the number over both sides.
    void DrawPhoneBattery(const D2D1_RECT_F& r)
    {
        if (g_dry) return;
        std::wstring state = g_phone.Charging ? Text::PhoneCharging() : Text::PhoneConnected();
        if (g_phone.Charging && g_phone.FullMin > 0) state = Counted(g_phone.FullMin >= 60 ? Text::PhoneFullHoursFormat : Text::PhoneFullFormat, g_phone.FullMin >= 60 ? (g_phone.FullMin + 30) / 60 : g_phone.FullMin);
        if (!g_phone.CallId.empty()) state = PhoneCallText(); // on a narrow screen this card is all the quick panel's own page shows of the phone
        const float edge = r.left + (r.right - r.left) * Moving(L"phone battery", static_cast<float>(g_phone.Battery), 100) / 100;
        const auto side = [&](float from, float to, UINT32 back, UINT32 front, UINT32 faint)
        {
            if (to <= from) return;
            g_rt->PushAxisAlignedClip({ from, r.top, to, r.bottom }, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
            Fill(r, back, 8);
            GlyphAt(g_phone.Charging ? 0xE945 : 0xE8EA, { r.left + 10, r.top, r.left + 34, r.bottom }, front, 16);
            Write(g_phone.Name, { r.left + 42, r.top + 9, r.right - 62, r.top + 29 }, Size::Normal, false, front);
            Write(state, { r.left + 42, r.top + 29, r.right - 62, r.top + 45 }, Size::Small, false, faint);
            Write(std::to_wstring(g_phone.Battery) + L"%", { r.right - 62, r.top, r.right - 14, r.bottom }, Size::Normal, true, front, DWRITE_TEXT_ALIGNMENT_TRAILING);
            g_rt->PopAxisAlignedClip();
        };
        side(edge, r.right, S2, Light, S3);
        side(r.left, edge, Light, Dark, 0x55555B);
    }

    void PhoneButton(float x, float y, float w, wchar_t glyph, const wchar_t* name, PAct what, bool on)
    {
        const D2D1_RECT_F box{ x, y, x + w, y + 44 };
        const float lit = Moving(L"phone on " + PKey(what, 0), on ? 1.0f : 0.0f, 100);
        Fill(box, Mix(Mix(S1, Light, lit), Mix(S2, 0xDCDCDE, lit), Hot(what, 0)), 8);
        GlyphAt(glyph, box, Mix(Light, Dark, lit), 18);
        Write(name, { x, y + 48, x + w, y + 64 }, Size::Small, false, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
        if (Focused(what, 0)) Outline(box, 8, Light, 2, 2);
        PhoneHit({ x, y, x + w, y + 64 }, what, 0, false);
    }

    /// A notification from y; the open one shows its whole text and, when its app takes one, the field for an answer. Returns its bottom.
    float DrawNote(const PhoneNote& n, float x, float y, float w, float bottom)
    {
        const int arg = NoteNumber(n.Id);
        const bool open = n.Id == g_noteOpen;
        const float left = x + 38, right = x + w - 40;
        com_ptr<IDWriteTextLayout> whole;
        float text = n.Text.empty() ? 0.0f : 20.0f;
        if (open && text > 0 && (whole = Wrapped(n.Text, right - left)))
        {
            DWRITE_TEXT_METRICS m{};
            whole->GetMetrics(&m);
            text = (std::max)(20.0f, m.height);
        }
        const float title = n.Title.empty() ? 0.0f : 20.0f, head = 10 + 16 + 2 + title + text + 10, height = head + (open && n.Reply ? 44.0f : 0.0f);
        const D2D1_RECT_F card{ x, y, x + w, y + height };
        if (y + height > PhoneList() && y < bottom) // on screen
        {
            Fill(card, S1, 8);
            Fill({ x, y, x + w, y + head }, S2, 8, 0.6f * Hot(PAct::PhNote, arg));
            const D2D1_RECT_F icon{ x + 12, y + 11, x + 28, y + 27 };
            if (const auto picture = PhoneIcon(n.Icon)) g_rt->DrawBitmap(picture, icon);
            else GlyphAt(0xE8BD, icon, Light, 16);
            const auto time = NoteTime(n.When);
            const float timeW = g_dry ? 0 : Width(time, Size::Small, false) + 1;
            Write(n.App, { left, y + 10, right - timeW - 8, y + 26 }, Size::Small, false, S3);
            Write(time, { right - timeW, y + 10, right, y + 26 }, Size::Small, false, S3);
            Write(n.Title, { left, y + 28, right, y + 28 + title }, Size::Normal, false, Light);
            if (whole) { if (!g_dry) { g_brush->SetColor(Color(S3)); g_rt->DrawTextLayout({ left, y + 28 + title }, whole.get(), g_brush.get()); } }
            else if (text > 0) { auto line = n.Text; std::replace(line.begin(), line.end(), L'\n', L' '); Write(line, { left, y + 28 + title, right, y + 28 + title + text }, Size::Normal, false, S3); }
            if (Focused(PAct::PhNote, arg)) Outline({ x, y, x + w, y + head }, 8, Light, 2, -1);
        }
        PhoneHit({ x, y, x + w, y + head }, PAct::PhNote, arg);
        if (n.Clear)
        {
            const D2D1_RECT_F cross{ x + w - 34, y + 6, x + w - 6, y + 34 };
            Fill(cross, 0x3A3A40, 6, Hot(PAct::PhX, arg));
            GlyphAt(0xE711, cross, Light, 10);
            if (Focused(PAct::PhX, arg)) Outline(cross, 6, Light, 2, -1);
            PhoneHit(cross, PAct::PhX, arg); // over the notification
        }
        if (open && n.Reply)
        {
            const std::wstring send = Text::PhoneSend();
            const float sendW = g_dry ? 60 : Width(send, Size::Normal, false) + 24;
            const D2D1_RECT_F button{ x + w - 12 - sendW, y + head, x + w - 12, y + head + 32 }, field{ left, y + head, button.left - 6, y + head + 32 };
            Fill(field, S2, 6);
            const bool typing = g_panelFocus == PTarget{ PAct::PhReply, arg };
            const D2D1_RECT_F room{ field.left + 10, field.top, field.right - 10, field.bottom };
            if (g_reply.empty()) Write(Text::PhoneReply(), room, Size::Normal, false, 0xA3A3AA);
            if (!g_dry && (typing || !g_reply.empty()))
            {
                const float full = g_reply.empty() ? 0 : Width(g_reply, Size::Normal, false), over = (std::max)(0.0f, full + 2 - (room.right - room.left)); // its end stays in sight
                g_rt->PushAxisAlignedClip(room, D2D1_ANTIALIAS_MODE_ALIASED);
                if (!g_reply.empty()) Write(g_reply, { room.left - over, room.top, room.left - over + full + 2, room.bottom }, Size::Normal, false, Light);
                if (typing) Fill({ room.left - over + full, room.top + 8, room.left - over + full + 1.5f, room.bottom - 8 }, Light, 0);
                g_rt->PopAxisAlignedClip();
            }
            if (typing) Outline(field, 6, S3, 1, 0);
            Fill(button, Mix(Light, 0xDCDCDE, Hot(PAct::PhSend, arg)), 6);
            Write(send, button, Size::Normal, false, Dark, DWRITE_TEXT_ALIGNMENT_CENTER);
            if (Focused(PAct::PhSend, arg)) Outline(button, 6, Light, 2, 2);
            PhoneHit(field, PAct::PhReply, arg);
            PhoneHit(button, PAct::PhSend, arg);
        }
        return y + height + 6;
    }

    /// On the quick panel's main page when both don't fit: the battery, which opens the phone's page.
    void DrawPhoneWay(const D2D1_RECT_F& r)
    {
        DrawPhoneBattery(r);
        Outline(r, 8, Mix(S3, Light, Hot(PAct::PhOpen, 0)), 1.5f, -1);
        if (Focused(PAct::PhOpen, 0)) Outline(r, 8, Light, 2, 2);
        PHitAdd(r, PAct::PhOpen);
    }

    void DrawDrop(float height);
    /// The phone's half, as high as the quick panel, or its page; its own coordinates start at its left.
    void DrawPhone(float height)
    {
        const float x = 16, w = PanelW - 32, top = PhoneDown();
        DrawPhoneBattery({ x, 16 + top, x + w, 72 + top });
        float at = 84 + top;
        if (!g_phone.CallId.empty())
        {
            const D2D1_RECT_F card{ x, at, x + w, at + PhoneCallH() - 12 };
            Fill(card, Light, 8);
            Write(PhoneCallText(), { x + 12, at + 8, x + w - 12, at + 28 }, Size::Normal, true, Dark);
            Write(Text::PhoneCallHow(), { x + 12, at + 28, x + w - 12, at + 46 }, Size::Small, false, 0x55555B);
            const int n = g_phone.CallDecline + g_phone.CallSilence;
            const float each = n ? (w - 24 - 8 * (n - 1)) / n : 0;
            const auto button = [&](float bx, const wchar_t* text, PAct what, UINT32 back, UINT32 front, bool on)
            {
                const D2D1_RECT_F r{ bx, at + 52, bx + each, at + 80 };
                Fill(r, on ? Mix(back, S3, 0.3f * Hot(what, 0)) : 0xDCDCDE, 6);
                Write(text, r, Size::Normal, false, on ? front : 0x55555B, DWRITE_TEXT_ALIGNMENT_CENTER);
                if (Focused(what, 0)) Outline(r, 6, Dark, 2, 1);
                if (on) PhoneHit(r, what, 0, false);
            };
            if (g_phone.CallSilence) button(x + 12, g_phone.CallSilenced ? Text::PhoneCallHushed() : Text::PhoneCallHush(), PAct::PhHush, Dark, Light, !g_phone.CallSilenced);
            if (g_phone.CallDecline) button(x + w - 12 - each, Text::PhoneCallDecline(), PAct::PhDecline, 0xDCDCDE, Dark, true);
            at += PhoneCallH();
        }
        const int buttons4 = 1 + (g_phone.Dnd >= 0) + g_phone.Files + g_phone.Clip;
        const float bw = (w - 8 * (buttons4 - 1)) / buttons4;
        float bx4 = x;
        const auto act = [&](wchar_t glyph, const wchar_t* name, PAct what, bool on) { PhoneButton(bx4, at, bw, glyph, name, what, on); bx4 += bw + 8; };
        act(0xE767, g_phone.Ring ? Text::PhoneStop() : Text::PhoneFind(), PAct::PhRing, g_phone.Ring);
        if (g_phone.Files) act(0xE8E5, Text::PhoneFile(), PAct::PhFile, false);
        if (g_phone.Clip) act(0xE77F, Text::PhonePaste(), PAct::PhClip, false);
        if (g_phone.Dnd >= 0) act(0xE708, Text::PhoneSilence(), PAct::PhDnd, g_phone.Dnd == 1);
        at += 76;
        if (g_phoneMove.On)
        {
            const D2D1_RECT_F card{ x, at, x + w, at + 48 };
            const int percent = g_phoneMove.Size > 0 ? static_cast<int>(100 * g_phoneMove.Moved / g_phoneMove.Size) : 0;
            Fill(card, S1, 8);
            GlyphAt(g_phoneMove.Out ? 0xE898 : 0xE896, { x + 10, at, x + 34, at + 40 }, Light, 16);
            Write(g_phoneMove.Name, { x + 42, at + 6, x + w - 88, at + 34 }, Size::Normal, false, Light);
            Write(std::to_wstring(percent) + L"%", { x + w - 88, at + 6, x + w - 40, at + 34 }, Size::Normal, true, Light, DWRITE_TEXT_ALIGNMENT_TRAILING);
            Fill({ x + 12, at + 38, x + w - 12, at + 41 }, S2, 1.5f);
            Fill({ x + 12, at + 38, x + 12 + (w - 24) * Moving(L"phone move", static_cast<float>(percent), 100) / 100, at + 41 }, Light, 1.5f);
            const D2D1_RECT_F cross{ x + w - 34, at + 6, x + w - 6, at + 34 };
            Fill(cross, 0x3A3A40, 6, Hot(PAct::PhStop, 0));
            GlyphAt(0xE711, cross, Light, 10);
            if (Focused(PAct::PhStop, 0)) Outline(cross, 6, Light, 2, -1);
            PhoneHit(cross, PAct::PhStop, 0, false);
        }

        g_rt->PushAxisAlignedClip({ 0, PhoneList(), PanelW, height }, D2D1_ANTIALIAS_MODE_ALIASED);
        float y = PhoneList() - g_phoneScroll;
        if (g_phone.NotesOn)
        {
            Write(Text::PhoneNotes(), { x, y + 6, x + w, y + 22 }, Size::Small, false, S3);
            if (std::any_of(g_phone.Notes.begin(), g_phone.Notes.end(), [](const PhoneNote& n) { return n.Clear; }))
            {
                const float cw = Width(Text::PhoneClear(), Size::Small, false);
                const D2D1_RECT_F clear{ x + w - cw - 12, y + 2, x + w, y + 26 };
                Fill(clear, S1, 6, Hot(PAct::PhClear, 0));
                Write(Text::PhoneClear(), clear, Size::Small, false, Mix(S3, Light, Hot(PAct::PhClear, 0)), DWRITE_TEXT_ALIGNMENT_CENTER);
                if (Focused(PAct::PhClear, 0)) Outline(clear, 6, Light, 2, -1);
                PhoneHit(clear, PAct::PhClear);
            }
            y += 30;
            if (g_phone.Held > 0)
            {
                Fill({ x, y, x + w, y + 64 }, S1, 8);
                Write(g_phone.Held == 1 ? std::wstring(Text::PhoneHeldOne()) : Counted(Text::PhoneHeldFormat, g_phone.Held), { x + 12, y + 12, x + w - 12, y + 32 }, Size::Normal, true, Light);
                Write(Text::PhoneHeldHow(), { x + 12, y + 34, x + w - 12, y + 52 }, Size::Small, false, S3);
                y += 70;
            }
            else if (g_phone.Notes.empty())
            {
                Fill({ x, y, x + w, y + 48 }, S1, 8);
                Write(Text::PhoneNoNotes(), { x + 12, y, x + w - 12, y + 48 }, Size::Normal, false, S3);
                y += 54;
            }
            for (const auto& n : g_phone.Notes) y = DrawNote(n, x, y, w, height);
        }
        if (g_phone.Media)
        {
            Write(Text::PhonePlaying(), { x, y + 10, x + w, y + 26 }, Size::Small, false, S3);
            y += 32;
            const float buttons = x + w - 8 - (g_phone.Next ? 72 : 36);
            Fill({ x, y, x + w, y + 54 }, S1, 8);
            const bool both = !g_phone.Title.empty() && !g_phone.Artist.empty();
            Write(g_phone.Title.empty() ? g_phone.Artist : g_phone.Title, { x + 12, y + (both ? 8 : 0), buttons - 8, y + (both ? 28 : 54) }, Size::Normal, false, Light);
            if (both) Write(g_phone.Artist, { x + 12, y + 28, buttons - 8, y + 45 }, Size::Small, false, S3);
            const auto button = [&](float bx, wchar_t glyph, PAct what)
            {
                const D2D1_RECT_F r{ bx, y + 9, bx + 36, y + 45 };
                Fill(r, S2, 8, Hot(what, 0));
                GlyphAt(glyph, r, Light, 16);
                if (Focused(what, 0)) Outline(r, 8, Light, 2, -1);
                PhoneHit(r, what);
            };
            button(buttons, g_phone.Playing ? 0xE769 : 0xE768, PAct::PhPlay);
            if (g_phone.Next) button(buttons + 36, 0xE893, PAct::PhNext);
            y += 60;
        }
        if (!g_phone.Photos.empty())
        {
            Write(Text::PhonePhotos(), { x, y + 10, x + w, y + 26 }, Size::Small, false, S3);
            y += 32;
            const float each = (w - 18) / 4;
            for (size_t i = 0; i < g_phone.Photos.size(); i++)
            {
                const int arg = NoteNumber(g_phone.Photos[i]);
                const D2D1_RECT_F r{ x + i * (each + 6), y, x + i * (each + 6) + each, y + each };
                Fill(r, S1, 6);
                com_ptr<ID2D1BitmapBrush> picture;
                if (const auto thumb = PhoneIcon(g_phone.Photos[i], true); thumb && SUCCEEDED(g_rt->CreateBitmapBrush(thumb, picture.put())))
                {
                    const auto size = thumb->GetSize(); // its middle square
                    const float scale = each / (std::min)(size.width, size.height);
                    picture->SetTransform(D2D1::Matrix3x2F::Scale(scale, scale) * D2D1::Matrix3x2F::Translation(r.left - (size.width * scale - each) / 2, r.top - (size.height * scale - each) / 2));
                    g_rt->FillRoundedRectangle(D2D1::RoundedRect(r, 6, 6), picture.get());
                }
                else GlyphAt(0xE91B, r, S3, 20);
                Fill(r, Light, 6, 0.15f * Hot(PAct::PhPhoto, arg));
                if (Focused(PAct::PhPhoto, arg)) Outline(r, 6, Light, 2, 1);
                PhoneHit(r, PAct::PhPhoto, arg);
            }
            y += each + 8;
        }
        g_rt->PopAxisAlignedClip();
        g_phoneMax = (std::max)(0.0f, y + g_phoneScroll + 8 - height);
        if (g_phoneMax > 0)
        {
            const float room = height - PhoneList() - 8, bar = (std::max)(24.0f, room * room / (room + g_phoneMax)), barY = PhoneList() + (room - bar) * (std::min)(1.0f, g_phoneScroll / g_phoneMax);
            Fill({ PanelW - 6, barY, PanelW - 3, barY + bar }, S2, 1.5f);
        }
        if (!g_said.empty() && GetTickCount64() < g_saidUntil)
        {
            const auto text = Wrapped(g_said, PanelW - 48);
            DWRITE_TEXT_METRICS m{};
            if (text) text->GetMetrics(&m);
            const D2D1_RECT_F r{ 12, height - 12 - m.height - 18, PanelW - 12, height - 12 };
            Fill(r, Light, 8);
            g_brush->SetColor(Color(Dark));
            if (text) g_rt->DrawTextLayout({ 24, r.top + 9 }, text.get(), g_brush.get());
        }
        DrawDrop(height);
    }

    void DrawDrop(float height)
    {
        if (!g_dropOver) return;
        const D2D1_RECT_F r{ 8, 8, PanelW - 8, height - 8 };
        Fill(r, Dark, 8, 0.94f);
        Outline(r, 8, S3, 2, -1);
        GlyphAt(0xE898, { 0, height / 2 - 40, PanelW, height / 2 - 8 }, Light, 24);
        Write(Text::PhoneDrop(), { 16, height / 2, PanelW - 16, height / 2 + 24 }, Size::Normal, true, Light, DWRITE_TEXT_ALIGNMENT_CENTER);
    }

    void PanelRedraw(bool place);
    bool TakeForeground(WPARAM reason, HWND window);

    /// Files dragged onto the phone's panel. Only files, only while the phone takes them, and only over its half.
    struct PhoneDrop : winrt::implements<PhoneDrop, IDropTarget>
    {
        bool Files = false;
        static FORMATETC Format() { return { CF_HDROP, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL }; }
        HRESULT Over(POINTL at, DWORD* effect)
        {
            RECT window{};
            GetWindowRect(g_panel, &window);
            const float x = (at.x - window.left) / g_panelScale - g_quickX;
            const bool over = Files && DropMay() && (g_page == PPage::Phone || (g_phoneLeft ? x < -PhoneGap : x >= PanelW + PhoneGap));
            *effect = over ? *effect & DROPEFFECT_COPY : DROPEFFECT_NONE;
            if (over != g_dropOver) { g_dropOver = over; PanelRedraw(false); }
            return S_OK;
        }
        HRESULT STDMETHODCALLTYPE DragEnter(IDataObject* data, DWORD, POINTL at, DWORD* effect) noexcept override
        {
            auto format = Format();
            Files = data && data->QueryGetData(&format) == S_OK;
            return Over(at, effect);
        }
        HRESULT STDMETHODCALLTYPE DragOver(DWORD, POINTL at, DWORD* effect) noexcept override { return Over(at, effect); }
        HRESULT STDMETHODCALLTYPE DragLeave() noexcept override { if (g_dropOver) { g_dropOver = false; PanelRedraw(false); } return S_OK; }
        HRESULT STDMETHODCALLTYPE Drop(IDataObject* data, DWORD, POINTL at, DWORD* effect) noexcept override
        {
            Over(at, effect);
            const bool over = g_dropOver;
            g_dropOver = false;
            PanelRedraw(false);
            auto format = Format();
            STGMEDIUM medium{};
            if (!over || !data || FAILED(data->GetData(&format, &medium))) { *effect = DROPEFFECT_NONE; return S_OK; }
            const auto drop = static_cast<HDROP>(medium.hGlobal);
            std::vector<std::wstring> paths;
            for (UINT i = 0, n = DragQueryFileW(drop, 0xFFFFFFFF, nullptr, 0); i < n; i++)
            {
                std::wstring path(DragQueryFileW(drop, i, nullptr, 0), L'\0');
                if (DragQueryFileW(drop, i, path.data(), static_cast<UINT>(path.size() + 1))) paths.push_back(path);
            }
            ReleaseStgMedium(&medium);
            SendFiles(paths);
            TakeForeground(3, g_panel); // it stays open, with the progress
            return S_OK;
        }
    };

    /// "File": Windows' own picker, on a worker; the panel closes for it, and what is chosen goes on its way.
    void PickFiles()
    {
#ifdef KOS_START_PROBE // --test-send=<path>: that file, without the dialog
        if (const auto at = wcsstr(GetCommandLineW(), L"--test-send=")) { SendFiles({ at + 12 }); return; }
#endif
        std::thread([]
        {
            const bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE));
            {
                com_ptr<IFileOpenDialog> dialog;
                com_ptr<IShellItemArray> items;
                FILEOPENDIALOGOPTIONS options = 0;
                DWORD n = 0;
                std::vector<std::wstring> paths;
                if (SUCCEEDED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(dialog.put()))) && SUCCEEDED(dialog->GetOptions(&options))
                    && SUCCEEDED(dialog->SetOptions(options | FOS_ALLOWMULTISELECT | FOS_FORCEFILESYSTEM | FOS_FILEMUSTEXIST)) && SUCCEEDED(dialog->SetTitle(Text::PhonePick()))
                    && SUCCEEDED(dialog->Show(nullptr)) && SUCCEEDED(dialog->GetResults(items.put())) && SUCCEEDED(items->GetCount(&n)))
                    for (DWORD i = 0; i < n; i++)
                    {
                        com_ptr<IShellItem> item;
                        wchar_t* path = nullptr;
                        if (SUCCEEDED(items->GetItemAt(i, item.put())) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path))) paths.push_back(path);
                        CoTaskMemFree(path);
                    }
                SendFiles(paths);
            }
            if (com) CoUninitialize();
        }).detach();
    }

    /// The part's own place in the phone's list, brought into sight.
    void PhoneIntoSight(const D2D1_RECT_F& r)
    {
        if (r.top < PhoneList()) g_phoneScroll += r.top - PhoneList();
        if (r.bottom > g_panelH - 8) g_phoneScroll += r.bottom - g_panelH + 8;
        g_phoneScroll = std::clamp(g_phoneScroll, 0.0f, g_phoneMax);
    }

    void PhoneSendReply()
    {
        const auto n = std::find_if(g_phone.Notes.begin(), g_phone.Notes.end(), [](const PhoneNote& x) { return x.Id == g_noteOpen; });
        if (n == g_phone.Notes.end() || g_reply.find_first_not_of(L' ') == std::wstring::npos) return;
        PhoneAsk(L"reply", false, n->Id, g_reply);
        g_reply.clear();
        g_panelFocus = { PAct::PhNote, NoteNumber(n->Id) };
    }

    /// What a click (or Enter) on a part of the phone does: shown at once, and asked of the phone. False: not one of its parts.
    bool PhoneDo(PTarget t)
    {
        const auto note = NoteOf(t.Arg);
        switch (t.What)
        {
        case PAct::PhRing: g_phone.Ring = !g_phone.Ring; PhoneAsk(L"ring", g_phone.Ring); break;
        case PAct::PhDnd: g_phone.Dnd = g_phone.Dnd == 1 ? 0 : 1; PhoneAsk(L"dnd", g_phone.Dnd == 1); break;
        case PAct::PhNote:
            if (!note) break;
            g_noteOpen = g_noteOpen == note->Id ? std::wstring() : note->Id;
            g_reply.clear();
            if (!g_noteOpen.empty() && note->Reply && !g_panelKeys) g_panelFocus = { PAct::PhReply, t.Arg }; // typing goes to the field at once
            break;
        case PAct::PhX:
            if (!note) break;
            PhoneAsk(L"dismiss", false, note->Id);
            std::erase_if(g_phone.Notes, [id = note->Id](const PhoneNote& n) { return n.Id == id; });
            break;
        case PAct::PhClear:
            PhoneAsk(L"clear");
            std::erase_if(g_phone.Notes, [](const PhoneNote& n) { return n.Clear; });
            g_phoneScroll = 0;
            break;
        case PAct::PhReply: break;
        case PAct::PhSend: PhoneSendReply(); break;
        case PAct::PhPlay: g_phone.Playing = !g_phone.Playing; PhoneAsk(L"media", false, L"", L"playpause"); break;
        case PAct::PhNext: PhoneAsk(L"media", false, L"", L"next"); break;
        case PAct::PhFile: PickFiles(); break;
        case PAct::PhStop: StopMoving(); break;
        case PAct::PhClip:
        {
            bool tooLong;
            const auto text = CopiedText(tooLong);
            if (text.empty()) PhoneSay(tooLong ? Text::PhoneClipLong() : Text::PhoneClipNone());
            else PhoneAsk(L"clip", false, L"", text);
            break;
        }
        case PAct::PhPhoto:
            for (const auto& id : g_phone.Photos)
                if (NoteNumber(id) == t.Arg)
                {
                    std::lock_guard g(g_phoneLock);
                    if (auto& m = g_phoneShared.In; m.On) // one at a time, but a phone that never answered the last one doesn't keep the rest waiting
                    {
                        if (!m.Name.empty() || GetTickCount64() - m.At < 30'000) break;
                        PhoneAsk(L"stop", false, L"", L"", m.N);
                    }
                    g_phoneShared.In = {};
                    g_phoneShared.In.On = true;
                    g_phoneShared.In.N = ++g_moveCount;
                    g_phoneShared.In.At = GetTickCount64();
                    PhoneAsk(L"photo", false, id, L"", g_phoneShared.In.N);
                    break;
                }
            break;
        case PAct::PhHush: g_phone.CallSilenced = true; PhoneAsk(L"call", false, L"", L"silence"); break;
        case PAct::PhDecline: PhoneAsk(L"call", false, L"", L"decline"); break;
        default: return false;
        }
        return true;
    }

    /// The keyboard while the answer's field has it: true when the key is the field's.
    // shortcut: the caret stays at the end, as in the menu's search box; a real edit control if answers get long.
    bool PhoneFieldKey(WPARAM key)
    {
        if (g_panelFocus.What != PAct::PhReply) return false;
        if (key == VK_RETURN) { PhoneSendReply(); return true; }
        if (key == 'V' && GetKeyState(VK_CONTROL) < 0 && OpenClipboard(g_panel))
        {
            if (const auto data = GetClipboardData(CF_UNICODETEXT))
                if (const auto text = static_cast<const wchar_t*>(GlobalLock(data)))
                {
                    for (size_t i = 0, n = GlobalSize(data) / sizeof(wchar_t); i < n && text[i] && g_reply.size() < MaxPhoneReply; i++) ReplyType(g_reply, text[i] == L'\n' ? L' ' : text[i] == 8 ? L' ' : text[i]);
                    GlobalUnlock(data);
                }
            CloseClipboard();
            return true;
        }
        return key != VK_TAB && key != VK_ESCAPE && key != VK_UP && key != VK_DOWN; // the rest is typing (WM_CHAR)
    }
}
