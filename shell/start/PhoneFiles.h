#pragma once
// What goes between this PC and the phone from the phone's panel: a file to the phone, one of its pictures here, and copied text both
// ways. Everything is opened and written here, as the user: KOS Engine, which is elevated, only passes parts on and never gets a path.
// One file and one picture at a time, in parts of 48 KB, at most eight ahead of what the other end has. Part of KosStart.cpp.
#include "PhoneData.h"

namespace
{
    std::condition_variable& g_phoneMoved = *new std::condition_variable; // with g_phoneLock: the phone took more, or it is over
    std::deque<std::wstring>& g_sendQueue = *new std::deque<std::wstring>; bool g_sending; // under g_phoneLock
    int g_phoneVisit = 0; // under g_phoneLock: one more each time a phone leaves; a file meant for it never goes to the next one

    void PhoneSaid(const std::wstring& what, bool ok) // under g_phoneLock
    {
        if (g_phoneShared.Done.size() < 8) g_phoneShared.Done.push_back({ what, ok });
        g_phoneShared.Seq++;
    }

    std::wstring Base64(const BYTE* data, DWORD size)
    {
        DWORD n = 0;
        if (!CryptBinaryToStringW(data, size, CRYPT_STRING_BASE64 | CRYPT_STRING_NOCRLF, nullptr, &n)) return {};
        std::wstring text(n, L'\0');
        if (!CryptBinaryToStringW(data, size, CRYPT_STRING_BASE64 | CRYPT_STRING_NOCRLF, text.data(), &n)) return {};
        text.resize(n);
        return text;
    }

    /// One file, on the sending thread. What it came to: "file" (sent or not), "big", "" (stopped here).
    std::pair<std::wstring, bool> SendOne(const std::wstring& path, int visit)
    {
        const auto failed = std::make_pair(std::wstring(L"file"), false);
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, nullptr); // a folder isn't opened
        if (file == INVALID_HANDLE_VALUE) return failed;
        struct Closer { HANDLE H; ~Closer() { CloseHandle(H); } } closer{ file };
        LARGE_INTEGER size{};
        if (GetFileType(file) != FILE_TYPE_DISK || !GetFileSizeEx(file, &size)) return failed;
        if (size.QuadPart > MaxPhoneFile) return { L"big", false };
        std::wstring name = path.substr(path.find_last_of(L'\\') + 1);
        if (name.size() > 120) { const auto dot = name.find_last_of(L'.'); const auto tail = dot != std::wstring::npos && name.size() - dot <= 12 ? name.substr(dot) : L""; name = name.substr(0, 120 - tail.size()) + tail; }
        std::unique_lock g(g_phoneLock);
        if (visit != g_phoneVisit) return failed;
        auto& m = g_phoneShared.Out;
        const int move = ++g_moveCount;
        m = { true, false, false, false, name, size.QuadPart, 0, false, move };
        g_phoneShared.Seq++;
        g.unlock();
        PanelChanged();
        const auto over = [&] { return !g_phoneShared.View.There || m.Ended || m.Stop; };
        const auto finish = [&]() -> std::pair<std::wstring, bool> // under the lock
        {
            const bool stopped = m.Stop, ok = m.Ended && m.Ok;
            m = {};
            g_phoneShared.Seq++;
            if (stopped && !ok) return { L"", false };
            return { L"file", ok };
        };
        // on this thread, before the next file's own line
        const auto stop = [&] { g.unlock(); PhoneSend(PhoneAskLine(L"stop", false, L"", L"", move)); g.lock(); };
        if (!PhoneSend(PhoneFileLine(name, size.QuadPart, move))) { g.lock(); finish(); return failed; }
        g.lock();
        if (!g_phoneMoved.wait_for(g, std::chrono::seconds(30), [&] { return m.Go || over(); })) { stop(); m = {}; g_phoneShared.Seq++; return failed; } // the phone says nothing: that is said here
        long long sent = 0;
        std::vector<BYTE> part(PhonePart);
        while (!over() && sent < size.QuadPart)
        {
            g_phoneMoved.wait(g, [&] { return over() || sent + PhonePart - m.Moved <= PhoneWindow; });
            if (over()) break;
            g.unlock();
            DWORD n = 0;
            const DWORD want = static_cast<DWORD>((std::min)(static_cast<long long>(PhonePart), size.QuadPart - sent));
            const bool read = ReadFile(file, part.data(), want, &n, nullptr) && n == want; // cut shorter meanwhile: stopped, never a wrong file
            const bool gone = !read || !PhoneSend(L"{\"t\":\"file-data\",\"move\":" + std::to_wstring(move) + L",\"data\":\"" + Base64(part.data(), n) + L"\"}");
            g.lock();
            if (gone) { if (!m.Ended) stop(); m = {}; g_phoneShared.Seq++; return failed; }
            sent += n;
        }
        g_phoneMoved.wait_for(g, std::chrono::seconds(60), over); // the phone puts it in its place
        if (!m.Ended && g_phoneShared.View.There) stop();
        return finish();
    }

    void SendFiles(const std::vector<std::wstring>& paths)
    {
        std::lock_guard g(g_phoneLock);
        g_sendQueue.insert(g_sendQueue.end(), paths.begin(), paths.end());
        if (g_sending || g_sendQueue.empty()) return;
        g_sending = true;
        std::thread([]
        {
            for (;;)
            {
                std::wstring path;
                int visit;
                {
                    std::lock_guard next(g_phoneLock);
                    if (!g_phoneShared.View.There) g_sendQueue.clear();
                    if (g_sendQueue.empty()) { g_sending = false; return; }
                    path = std::move(g_sendQueue.front()); g_sendQueue.pop_front(); visit = g_phoneVisit;
                }
                std::pair<std::wstring, bool> came{ L"file", false };
                try { came = SendOne(path, visit); }
                catch (...) { Log(L"phone panel: sending a file failed"); std::lock_guard bad(g_phoneLock); g_phoneShared.Out = {}; }
                { std::lock_guard said(g_phoneLock); if (!came.first.empty()) PhoneSaid(came.first, came.second); }
                PanelChanged();
            }
        }).detach();
    }

    void PictureDrop();
    /// The X on the transfer: the file under way, and those that wait, or the picture.
    void StopMoving()
    {
        std::lock_guard g(g_phoneLock);
        g_sendQueue.clear();
        if (g_phoneShared.Out.On) g_phoneShared.Out.Stop = true; // the sending thread tells the phone
        else if (g_phoneShared.In.On) { PhoneAsk(L"stop", false, L"", L"", g_phoneShared.In.N); g_phoneShared.In = {}; PictureDrop(); }
        g_phoneShared.Seq++;
        g_phoneMoved.notify_all();
    }

    // ---------- a picture of the phone (the reading thread's; under g_phoneLock) ----------
    HANDLE g_pictureFile = INVALID_HANDLE_VALUE; // its own file, not finished yet
    std::wstring& g_picturePath = *new std::wstring; // and where it is
    bool g_pictureShows; // it began to come soon after the click: opened when whole; a late one is only saved
    void PictureDrop()
    {
        if (g_pictureFile == INVALID_HANDLE_VALUE) return;
        FILE_DISPOSITION_INFO gone{ TRUE };
        SetFileInformationByHandle(g_pictureFile, FileDispositionInfo, &gone, sizeof gone);
        CloseHandle(g_pictureFile);
        g_pictureFile = INVALID_HANDLE_VALUE;
    }

    /// A new file in Pictures\KOS with that name, or "name (2)" and so on: nothing there is ever written over.
    bool PictureOpen(const std::wstring& asked)
    {
        PictureDrop();
        const auto name = PictureName(asked);
        wchar_t* pictures = nullptr;
        if (name.empty() || FAILED(SHGetKnownFolderPath(FOLDERID_Pictures, 0, nullptr, &pictures))) return false;
        const auto folder = std::wstring(pictures) + L"\\KOS";
        CoTaskMemFree(pictures);
        SHCreateDirectoryExW(nullptr, folder.c_str(), nullptr);
        const auto dot = name.find_last_of(L'.');
        for (int i = 1; i < 1000 && g_pictureFile == INVALID_HANDLE_VALUE; i++)
        {
            const auto path = folder + L"\\" + name.substr(0, dot) + (i > 1 ? L" (" + std::to_wstring(i) + L")" : L"") + name.substr(dot);
            g_pictureFile = CreateFileW(path.c_str(), GENERIC_WRITE | DELETE, FILE_SHARE_READ, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (g_pictureFile == INVALID_HANDLE_VALUE && GetLastError() != ERROR_FILE_EXISTS) return false;
            if (g_pictureFile == INVALID_HANDLE_VALUE) continue;
            g_picturePath = path;
            // the mark of a file from elsewhere, as a browser leaves it: its bytes are the phone's. A disk without streams (FAT) can't have it.
            const HANDLE mark = CreateFileW((path + L":Zone.Identifier").c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, CREATE_ALWAYS, 0, nullptr);
            if (mark == INVALID_HANDLE_VALUE) break;
            const char zone[] = "[ZoneTransfer]\r\nZoneId=3\r\n";
            DWORD n = 0;
            WriteFile(mark, zone, sizeof zone - 1, &n, nullptr);
            CloseHandle(mark);
        }
        return g_pictureFile != INVALID_HANDLE_VALUE;
    }

    void PictureFailed(bool tell) { if (tell) PhoneAsk(L"stop", false, L"", L"", g_phoneShared.In.N); PictureDrop(); g_phoneShared.In = {}; PhoneSaid(L"photo", false); }

    void PictureData(const std::wstring& data)
    {
        auto& m = g_phoneShared.In;
        if (!m.On || g_pictureFile == INVALID_HANDLE_VALUE) return; // stopped meanwhile
        std::vector<BYTE> part(PhonePart + 3);
        DWORD size = static_cast<DWORD>(part.size()), written = 0;
        if (!CryptStringToBinaryW(data.c_str(), static_cast<DWORD>(data.size()), CRYPT_STRING_BASE64, part.data(), &size, nullptr, nullptr) || m.Moved + size > m.Size
            || !WriteFile(g_pictureFile, part.data(), size, &written, nullptr) || written != size) { PictureFailed(true); return; }
        m.Moved += size;
        if (m.Moved < m.Size) return;
        CloseHandle(g_pictureFile);
        g_pictureFile = INVALID_HANDLE_VALUE;
        m = {};
        PhoneSaid(L"photo", true);
        // whole, and only because it was clicked here: opened by the person's own viewer (PictureName let no ending through that Windows would run)
        if (g_pictureShows) Launch([path = g_picturePath] { ShellExecuteW(nullptr, L"open", path.c_str(), nullptr, nullptr, SW_SHOWNORMAL); });
    }

    // ---------- copied text ----------
    bool CopyHere(const std::wstring& text)
    {
        const size_t bytes = (text.size() + 1) * sizeof(wchar_t);
        const HGLOBAL memory = GlobalAlloc(GMEM_MOVEABLE, bytes);
        if (!memory) return false;
        if (void* to = GlobalLock(memory)) { memcpy(to, text.c_str(), bytes); GlobalUnlock(memory); }
        bool ok = false;
        for (int i = 0; i < 10 && !ok; i++) // another program may hold it for a moment
        {
            if (!OpenClipboard(nullptr)) { Sleep(30); continue; }
            EmptyClipboard();
            ok = SetClipboardData(CF_UNICODETEXT, memory) != nullptr;
            CloseClipboard();
            if (!ok) break;
        }
        if (!ok) GlobalFree(memory);
        return ok;
    }

    /// The text the person shared on the phone (the reading thread's). The engine hears of it only once it is on the clipboard.
    void PhoneText(const std::wstring& text)
    {
        const bool ok = CopyHere(text);
        { std::lock_guard g(g_phoneLock); PhoneSaid(L"text", ok); }
        if (ok) PhoneAsk(L"copied", true);
    }

    /// The text copied on this PC, only when it is asked for: empty when there is none, long: too much for the phone.
    std::wstring CopiedText(bool& tooLong)
    {
        std::wstring text;
        tooLong = false;
        if (!OpenClipboard(g_panel)) return text;
        if (const auto data = GetClipboardData(CF_UNICODETEXT))
            if (const auto from = static_cast<const wchar_t*>(GlobalLock(data)))
            {
                const size_t n = wcsnlen(from, GlobalSize(data) / sizeof(wchar_t));
                if (n > MaxPhoneClip) tooLong = true; else text.assign(from, n);
                GlobalUnlock(data);
            }
        CloseClipboard();
        return text;
    }

    /// A line of the engine about a transfer, or what a request came to (the reading thread's, under g_phoneLock).
    void PhoneMovedLine(PhoneLine kind, const PhoneExtra& x)
    {
        auto& s = g_phoneShared;
        switch (kind)
        {
        case PhoneLine::FileGo: if (x.Move == s.Out.N) s.Out.Go = true; break;
        case PhoneLine::FileGot: if (x.Move == s.Out.N) s.Out.Moved = x.Size; break;
        case PhoneLine::PhotoSend: if (!s.In.On || x.Move != s.In.N) break; if (!PictureOpen(x.Id)) { PictureFailed(true); break; } s.In.Name = x.Id; s.In.Size = x.Size; g_pictureShows = GetTickCount64() - s.In.At < 30'000; break;
        case PhoneLine::PhotoData: if (x.Move == s.In.N) PictureData(x.Data); break;
        case PhoneLine::Done:
            if (x.Id == L"file") { if (s.Out.On && x.Move == s.Out.N) { s.Out.Ended = true; s.Out.Ok = x.Ok; } }
            else if (x.Id == L"photo") { if (!x.Ok && s.In.On && x.Move == s.In.N) PictureFailed(false); }
            else PhoneSaid(x.Id, x.Ok);
            break;
        default: break;
        }
        g_phoneMoved.notify_all();
    }
    /// The phone or the engine left (under g_phoneLock).
    void PhoneMovedOver()
    {
        PictureDrop();
        g_phoneShared.In = {};
        g_phoneVisit++;
        g_sendQueue.clear();
        if (g_phoneShared.Out.On) { g_phoneShared.Out.Ended = true; g_phoneShared.Out.Ok = false; }
        g_phoneMoved.notify_all();
    }
}
