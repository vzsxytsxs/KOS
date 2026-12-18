// Test only (KosVideoCore.dll, never KosVideo.exe): opens a file the way KOS Video does and says what came of it, so a test can
// watch, with a listener of its own on this PC, whether anything inside a file (an MP4's external data reference, a playlist)
// makes Windows' readers go to the network. how 0: the player (Player.cpp, on a Direct3D 11 device of its own, as the window
// plays); how 1: a source reader on the open file (as the cut reads it, Edit.cpp); how 2, the test's control and never the app's
// way: a source reader given the path as an address, which does go to the network for an http:// one.
#define NOMINMAX
#include "Player.h"
#include <windows.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <atomic>
#include <cstdio>
#include <memory>
#include <string>
#include <thread>

#ifdef KOS_VIDEO_EXPORTS
using Microsoft::WRL::ComPtr;

namespace
{
    struct Outcome
    {
        HANDLE Done = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        std::atomic<int> Result{ -1 }; // 1 a frame (or a sample), 0 an error
        std::atomic<long> Code{ 0 };
        ~Outcome() { if (Done) CloseHandle(Done); }
        void Set(int result, long code) { Code = code; Result = result; SetEvent(Done); }
    };

    int Write(const char* text, wchar_t* out, int outLength)
    {
        const int length = static_cast<int>(strlen(text));
        if (!out || outLength <= length) return -2;
        for (int i = 0; i <= length; i++) out[i] = static_cast<wchar_t>(text[i]);
        return length;
    }

    /// The player, on a device made the way the window makes its own (video support, protected for the engine's threads).
    void PlayerProbe(const wchar_t* path, int waitMs, const std::shared_ptr<Outcome>& outcome)
    {
        ComPtr<ID3D11Device> device;
        const UINT flags = D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, nullptr, 0, D3D11_SDK_VERSION, &device, nullptr, nullptr);
        if (FAILED(hr)) hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, flags, nullptr, 0, D3D11_SDK_VERSION, &device, nullptr, nullptr);
        if (FAILED(hr)) { outcome->Set(0, hr); return; }
        ComPtr<ID3D10Multithread> protect;
        if (SUCCEEDED(device.As(&protect))) protect->SetMultithreadProtected(TRUE);
        KosVideo::Player player;
        long code = 0;
        const std::shared_ptr<Outcome> shared = outcome;
        if (!player.Open(path, device.Get(), true, [shared](KosVideo::Player::Event e, long c)
            {
                if (e == KosVideo::Player::Event::FirstFrame) shared->Set(1, 0);
                else if (e == KosVideo::Player::Event::Failed) shared->Set(0, c);
            }, code)) { outcome->Set(0, code); return; }
        WaitForSingleObject(outcome->Done, static_cast<DWORD>(waitMs));
        player.Close();
    }

    /// A source reader on the open file, reading one sample of the first video stream (or of any stream when there is none).
    void ReaderProbe(const std::wstring path, const std::shared_ptr<Outcome> outcome, bool address)
    {
        const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        HRESULT hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        const bool started = SUCCEEDED(hr);
        {
            ComPtr<IMFByteStream> bytes;
            ComPtr<IMFSourceReader> reader;
            if (SUCCEEDED(hr) && address) hr = MFCreateSourceReaderFromURL(path.c_str(), nullptr, &reader);
            else
            {
                if (SUCCEEDED(hr)) hr = MFCreateFile(MF_ACCESSMODE_READ, MF_OPENMODE_FAIL_IF_NOT_EXIST, MF_FILEFLAGS_NONE, path.c_str(), &bytes);
                if (SUCCEEDED(hr)) hr = MFCreateSourceReaderFromByteStream(bytes.Get(), nullptr, &reader);
            }
            DWORD flags = 0;
            ComPtr<IMFSample> sample;
            if (SUCCEEDED(hr)) hr = reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_ANY_STREAM), 0, nullptr, &flags, nullptr, &sample);
            if (SUCCEEDED(hr) && !sample) hr = MF_E_END_OF_STREAM;
            outcome->Set(SUCCEEDED(hr) ? 1 : 0, hr);
        }
        if (started) MFShutdown();
        if (SUCCEEDED(com)) CoUninitialize();
    }
}

/// Returns 1 when a frame (the player) or a sample (the reader) came, 0 on an error (out: "error=<HRESULT>"), -1 when neither came
/// within waitMs (out: "timeout").
extern "C" __declspec(dllexport) int KosVideoOpenProbe(const wchar_t* path, int how, int waitMs, wchar_t* out, int outLength)
{
    if (!path) return Write("error=80070057", out, outLength) < 0 ? -2 : 0;
    const auto outcome = std::make_shared<Outcome>();
    if (how == 0)
    {
        const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        PlayerProbe(path, waitMs, outcome);
        if (SUCCEEDED(com)) CoUninitialize();
    }
    else
    {
        // On its own thread: a reader that waits on something never comes back in time, and is left to finish on its own.
        std::thread(ReaderProbe, std::wstring(path), outcome, how == 2).detach();
        WaitForSingleObject(outcome->Done, static_cast<DWORD>(waitMs));
    }
    const int result = outcome->Result;
    char text[48];
    if (result == 1) strcpy_s(text, "ok");
    else if (result == 0) sprintf_s(text, "error=%08lX", static_cast<unsigned long>(outcome->Code.load()));
    else strcpy_s(text, "timeout");
    Write(text, out, outLength);
    return result;
}
#endif
