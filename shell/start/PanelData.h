#pragma once
// What the quick panel shows and changes, read and written on workers (the menu's thread never waits on a device): sound and media
// follow Windows' own events, the monitors' brightness is found out when KosStart.exe starts and when the monitors change, and the rest
// is read when the panel opens. The panel draws the last known values at once and again when newer ones arrive (WmPanelData).
// Part of KosStart.cpp (its log, radios and quick buttons are used here).
#include <deque>
#include <set>
#include <mutex>
#include <audiopolicy.h>
#include <devicetopology.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ks.h>
#include <ksproxy.h>
#include <ksmedia.h>
#include <physicalmonitorenumerationapi.h>
#include <lowlevelmonitorconfigurationapi.h>
#include <setupapi.h>
#include <comdef.h>
#include <wbemidl.h>
#include <ras.h>
#include <raserror.h>
#include <shcore.h>
#include <winrt/Windows.Devices.Enumeration.h>
#include <winrt/Windows.Media.Control.h>
#include <winrt/Windows.Storage.Streams.h>
#include "PanelCore.h"
#pragma comment(lib, "dxva2.lib")
#pragma comment(lib, "setupapi.lib")
#pragma comment(lib, "version.lib")
#pragma comment(lib, "wbemuuid.lib")
#pragma comment(lib, "comsuppw.lib") // _bstr_t, _variant_t
#pragma comment(lib, "shcore.lib") // CreateStreamOverRandomAccessStream

namespace
{
    HWND g_panel;
    const UINT WmPanelData = WM_APP + 1; // to the panel's window: g_shared has something newer

    struct PanelMedia { bool Present = false, Playing = false, Previous = false, Next = false, Toggle = false; std::wstring Title, Artist, App; std::vector<uint8_t> Cover; bool operator==(const PanelMedia&) const = default; };
    const int CoverPx = 112; // the cover's 56 at 200 %
    struct PanelApp { SoundApp Sound; std::wstring Name, Out; bool operator==(const PanelApp&) const = default; };
    /// A screen whose brightness can be set: the laptop's own panel (WMI) or a monitor (DDC/CI, 0 to Max). Name: the monitor's own; Path: which one it is, wherever it is plugged.
    struct PanelScreen { bool Internal = false; unsigned Max = 100; int Value = 0; std::wstring Name, Path; bool operator==(const PanelScreen&) const = default; };
    struct PanelData
    {
        bool HasVolume = false, Mute = false; int Volume = 0;
        std::vector<SoundOut> Outs; int Out = -1;
        std::vector<PanelApp> Apps; bool AppOutputs = false;
        bool HasMic = false, Mic = false;
        int Wifi = -1, Bluetooth = -1; std::wstring Ssid; bool BluetoothLocked = false;
        std::vector<BtDevice> Devices;
        bool Game = false, GameLocked = true;
        bool HasHdr = false, Hdr = false, HasVpn = false, Vpn = false, HasNight = false, Night = false;
        bool Battery = false, Plugged = false; int BatteryPercent = 0, BatterySeconds = -1;
        PanelMedia Media;
        std::map<std::wstring, PanelScreen> Screens; // by the screen's GDI name
        bool operator==(const PanelData&) const = default;
    };
    std::mutex g_sharedLock;
    PanelData& g_shared = *new PanelData; // never destroyed: the workers outlive wWinMain

    void PanelChanged() { if (g_panel) PostMessageW(g_panel, WmPanelData, 0, 0); }
    template <class F> void Share(F change) { { std::lock_guard g(g_sharedLock); change(g_shared); } PanelChanged(); }

    /// One thread, started at its first job, that runs its jobs in order and sleeps without any.
    struct Worker
    {
        std::mutex Lock; std::condition_variable Wake; std::deque<std::function<void()>> Jobs; bool Started = false;
        void Post(std::function<void()> job)
        {
            {
                std::lock_guard g(Lock);
                Jobs.push_back(std::move(job));
                if (!Started) { Started = true; std::thread([this] { Run(); }).detach(); }
            }
            Wake.notify_one();
        }
        void Run()
        {
            try { winrt::init_apartment(winrt::apartment_type::multi_threaded); } catch (...) { Log(L"quick panel: a worker has no COM"); } // its jobs then fail one by one, each logged
            for (;;)
            {
                std::function<void()> job;
                { std::unique_lock g(Lock); Wake.wait(g, [&] { return !Jobs.empty(); }); job = std::move(Jobs.front()); Jobs.pop_front(); }
                try { job(); }
                catch (...) { Log(L"quick panel: a read or a change failed"); }
            }
        }
    };
    Worker& g_soundWorker = *new Worker, & g_pcWorker = *new Worker, & g_lightWorker = *new Worker, & g_btWorker = *new Worker;

    /// Posts a read unless the same one already waits.
    void PostOnce(Worker& worker, std::atomic<bool>& waiting, void (*read)())
    {
        if (!waiting.exchange(true)) worker.Post([&waiting, read] { waiting = false; read(); });
    }

    // ---------- sound ----------
    // {8B0B2A57-3C5C-4E0E-9C1B-4B4F53534B50}: the mark of our own volume changes, so their events aren't taken for someone else's.
    const GUID OwnChange{ 0x8b0b2a57, 0x3c5c, 0x4e0e, { 0x9c, 0x1b, 0x4b, 0x4f, 0x53, 0x53, 0x4b, 0x50 } };

    /// Windows' own interface for the default device (undocumented, as the Sound settings use it): only slot 13 is called, as KOS
    /// Engine's EngineAudio and KOS Toolbox's AudioDevices do.
    struct __declspec(uuid("f8679f50-850a-41cf-9c72-430f290290c8")) IPolicyConfig : IUnknown
    {
        virtual HRESULT STDMETHODCALLTYPE S3() = 0; virtual HRESULT STDMETHODCALLTYPE S4() = 0; virtual HRESULT STDMETHODCALLTYPE S5() = 0;
        virtual HRESULT STDMETHODCALLTYPE S6() = 0; virtual HRESULT STDMETHODCALLTYPE S7() = 0; virtual HRESULT STDMETHODCALLTYPE S8() = 0;
        virtual HRESULT STDMETHODCALLTYPE S9() = 0; virtual HRESULT STDMETHODCALLTYPE S10() = 0; virtual HRESULT STDMETHODCALLTYPE S11() = 0;
        virtual HRESULT STDMETHODCALLTYPE S12() = 0;
        virtual HRESULT STDMETHODCALLTYPE SetDefaultEndpoint(PCWSTR id, ERole role) = 0;
    };
    const CLSID PolicyConfigClass{ 0x870af99c, 0x171d, 0x4f9e, { 0xaf, 0x0d, 0xe6, 0x3d, 0xf4, 0x0c, 0x2b, 0xc9 } };

    const PROPERTYKEY FormFactorKey{ { 0x1da5d803, 0xd492, 0x4edd, { 0x8c, 0x23, 0xe0, 0xc0, 0xff, 0xee, 0x7f, 0x0e } }, 0 }; // PKEY_AudioEndpoint_FormFactor

    int Percent(float scalar) { return static_cast<int>(std::lround(std::clamp(scalar, 0.0f, 1.0f) * 100)); }

    std::atomic<int> g_changing[static_cast<int>(Tile::Count)]; // changes of a block under way: what is read meanwhile doesn't undo its look
    void ReadSound();
    std::atomic<bool> g_soundWaits;
    void SoundSoon() { PostOnce(g_soundWorker, g_soundWaits, ReadSound); }

    struct VolumeEvents : winrt::implements<VolumeEvents, IAudioEndpointVolumeCallback>
    {
        HRESULT STDMETHODCALLTYPE OnNotify(AUDIO_VOLUME_NOTIFICATION_DATA* data) noexcept override
        {
            if (!data || data->guidEventContext == OwnChange) return S_OK;
            Share([&](PanelData& d) { d.Volume = Percent(data->fMasterVolume); d.Mute = data->bMuted != FALSE; });
            return S_OK;
        }
    };
    struct MicEvents : winrt::implements<MicEvents, IAudioEndpointVolumeCallback>
    {
        HRESULT STDMETHODCALLTYPE OnNotify(AUDIO_VOLUME_NOTIFICATION_DATA* data) noexcept override
        {
            if (data && data->guidEventContext != OwnChange) Share([&](PanelData& d) { d.Mic = !data->bMuted; });
            return S_OK;
        }
    };
    struct DeviceEvents : winrt::implements<DeviceEvents, IMMNotificationClient>
    {
        HRESULT STDMETHODCALLTYPE OnDeviceStateChanged(LPCWSTR, DWORD) noexcept override { SoundSoon(); return S_OK; }
        HRESULT STDMETHODCALLTYPE OnDeviceAdded(LPCWSTR) noexcept override { SoundSoon(); return S_OK; }
        HRESULT STDMETHODCALLTYPE OnDeviceRemoved(LPCWSTR) noexcept override { SoundSoon(); return S_OK; }
        HRESULT STDMETHODCALLTYPE OnDefaultDeviceChanged(EDataFlow, ERole, LPCWSTR) noexcept override { SoundSoon(); return S_OK; }
        HRESULT STDMETHODCALLTYPE OnPropertyValueChanged(LPCWSTR, const PROPERTYKEY) noexcept override { return S_OK; }
    };

    /// The device in use for one direction, watched. The sound worker's only.
    struct Endpoint { std::wstring Id; com_ptr<IMMDevice> Device; com_ptr<IAudioEndpointVolume> Volume; com_ptr<IAudioEndpointVolumeCallback> Events; };
    Endpoint& g_out = *new Endpoint, & g_mic = *new Endpoint;
    com_ptr<IMMDeviceEnumerator>& g_soundDevices = *new com_ptr<IMMDeviceEnumerator>;

    std::wstring DeviceId(IMMDevice* device)
    {
        wchar_t* id = nullptr;
        std::wstring r;
        if (SUCCEEDED(device->GetId(&id)) && id) r = id;
        CoTaskMemFree(id);
        return r;
    }

    std::wstring TextOf(IPropertyStore* store, const PROPERTYKEY& key)
    {
        PROPVARIANT v; PropVariantInit(&v);
        std::wstring r;
        if (SUCCEEDED(store->GetValue(key, &v)) && v.vt == VT_LPWSTR && v.pwszVal) r = v.pwszVal;
        PropVariantClear(&v);
        return r;
    }

    void Follow(Endpoint& e, EDataFlow flow)
    {
        com_ptr<IMMDevice> device;
        const bool there = SUCCEEDED(g_soundDevices->GetDefaultAudioEndpoint(flow, eConsole, device.put()));
        const auto id = there ? DeviceId(device.get()) : std::wstring();
        if (e.Volume && id == e.Id) return;
        if (e.Volume && e.Events) e.Volume->UnregisterControlChangeNotify(e.Events.get());
        e = { id, device };
        if (!there || FAILED(device->Activate(__uuidof(IAudioEndpointVolume), CLSCTX_ALL, nullptr, e.Volume.put_void()))) { e = {}; return; }
        e.Events = flow == eRender ? winrt::make<VolumeEvents>() : winrt::make<MicEvents>();
        e.Volume->RegisterControlChangeNotify(e.Events.get());
    }

    std::wstring ImageOf(DWORD pid)
    {
        wchar_t path[MAX_PATH * 2]; DWORD size = static_cast<DWORD>(std::size(path));
        std::wstring r;
        if (const auto process = pid ? OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid) : nullptr)
        {
            if (QueryFullProcessImageNameW(process, 0, path, &size)) r.assign(path, size);
            CloseHandle(process);
        }
        return r;
    }

    /// A program's name as its file says it (its description), else the file's name. The sound worker's only.
    std::wstring ProgramName(const std::wstring& path)
    {
        static auto& names = *new std::map<std::wstring, std::wstring>;
        if (const auto it = names.find(path); it != names.end()) return it->second;
        std::wstring name = FileName(path);
        if (name.size() > 4 && _wcsicmp(name.c_str() + name.size() - 4, L".exe") == 0) name.resize(name.size() - 4);
        DWORD handle;
        if (const DWORD size = GetFileVersionInfoSizeW(path.c_str(), &handle))
        {
            std::vector<BYTE> info(size);
            struct { WORD Language, Page; }* language = nullptr;
            wchar_t* text = nullptr; UINT n = 0;
            if (GetFileVersionInfoW(path.c_str(), 0, size, info.data()) && VerQueryValueW(info.data(), L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&language), &n) && n >= sizeof *language)
            {
                wchar_t block[64];
                swprintf_s(block, L"\\StringFileInfo\\%04x%04x\\FileDescription", language->Language, language->Page);
                if (VerQueryValueW(info.data(), block, reinterpret_cast<void**>(&text), &n) && n > 1 && n < 128 && *text) name.assign(text, wcsnlen(text, n));
            }
        }
        return names[path] = name;
    }

    /// Each playing session of one output, with its volume.
    void EachSessionOf(IMMDevice* output, const std::function<void(const SoundSession&, ISimpleAudioVolume*)>& each)
    {
        com_ptr<IAudioSessionManager2> manager;
        com_ptr<IAudioSessionEnumerator> list;
        int count = 0;
        if (FAILED(output->Activate(__uuidof(IAudioSessionManager2), CLSCTX_ALL, nullptr, manager.put_void()))
            || FAILED(manager->GetSessionEnumerator(list.put())) || FAILED(list->GetCount(&count))) return;
        for (int i = 0; i < count; i++)
        {
            com_ptr<IAudioSessionControl> control;
            if (FAILED(list->GetSession(i, control.put()))) continue;
            const auto more = control.try_as<IAudioSessionControl2>();
            const auto volume = control.try_as<ISimpleAudioVolume>();
            AudioSessionState state; DWORD pid = 0; float level = 0; BOOL mute = FALSE;
            if (!more || !volume || FAILED(control->GetState(&state)) || state != AudioSessionStateActive) continue;
            SoundSession s;
            s.Active = true;
            s.System = more->IsSystemSoundsSession() == S_OK;
            if (!s.System && SUCCEEDED(more->GetProcessId(&pid))) { s.Path = ImageOf(pid); s.Pid = pid; }
            if (FAILED(volume->GetMasterVolume(&level)) || FAILED(volume->GetMute(&mute))) continue;
            s.Volume = Percent(level); s.Mute = mute != FALSE;
            each(s, volume.get());
        }
    }

    /// Every output's playing sessions: an app may have an output of its own.
    void EachSession(const std::function<void(const SoundSession&, ISimpleAudioVolume*)>& each)
    {
        com_ptr<IMMDeviceCollection> all;
        UINT count = 0;
        if (!g_soundDevices || FAILED(g_soundDevices->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, all.put())) || FAILED(all->GetCount(&count))) return;
        for (UINT i = 0; i < count; i++)
            if (com_ptr<IMMDevice> device; SUCCEEDED(all->Item(i, device.put()))) EachSessionOf(device.get(), each);
    }

    /// Windows' per-app output (Settings > System > Sound > Volume mixer): undocumented, so only two of its calls are used, by their
    /// place in Windows 11's interface. Windows keeps the choice by program, also after it closes.
    struct __declspec(uuid("ab3d4648-e242-459f-b02f-541c70306324")) IAppOutputs : ::IInspectable
    {
        virtual HRESULT STDMETHODCALLTYPE P1() = 0; virtual HRESULT STDMETHODCALLTYPE P2() = 0; virtual HRESULT STDMETHODCALLTYPE P3() = 0; virtual HRESULT STDMETHODCALLTYPE P4() = 0;
        virtual HRESULT STDMETHODCALLTYPE P5() = 0; virtual HRESULT STDMETHODCALLTYPE P6() = 0; virtual HRESULT STDMETHODCALLTYPE P7() = 0; virtual HRESULT STDMETHODCALLTYPE P8() = 0;
        virtual HRESULT STDMETHODCALLTYPE P9() = 0; virtual HRESULT STDMETHODCALLTYPE P10() = 0; virtual HRESULT STDMETHODCALLTYPE P11() = 0; virtual HRESULT STDMETHODCALLTYPE P12() = 0;
        virtual HRESULT STDMETHODCALLTYPE P13() = 0; virtual HRESULT STDMETHODCALLTYPE P14() = 0; virtual HRESULT STDMETHODCALLTYPE P15() = 0; virtual HRESULT STDMETHODCALLTYPE P16() = 0;
        virtual HRESULT STDMETHODCALLTYPE P17() = 0; virtual HRESULT STDMETHODCALLTYPE P18() = 0; virtual HRESULT STDMETHODCALLTYPE P19() = 0;
        virtual HRESULT STDMETHODCALLTYPE Set(UINT pid, EDataFlow flow, ERole role, HSTRING name) = 0;
        virtual HRESULT STDMETHODCALLTYPE Get(UINT pid, EDataFlow flow, ERole role, HSTRING* name) = 0;
    };
    // Calls by place in an interface nobody documents: an access violation there (a Windows that changed it) ends in the call, not in
    // the only Start menu, and that part is off until KosStart.exe starts again. catch (...) can't see one with /EHsc, as KosStartHook.cpp's PinGuarded.
    std::atomic<bool> g_appOutputsOff, g_outputOff;
    int OnlyAccessViolation(DWORD code) { return code == EXCEPTION_ACCESS_VIOLATION ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH; }
    __declspec(noinline) HRESULT AppOutputCall(IAppOutputs* outputs, UINT pid, ERole role, HSTRING set, HSTRING* get)
    {
        __try { return get ? outputs->Get(pid, eRender, role, get) : outputs->Set(pid, eRender, role, set); }
        __except (OnlyAccessViolation(GetExceptionCode())) { g_appOutputsOff = true; return E_UNEXPECTED; }
    }
    __declspec(noinline) HRESULT DefaultOutputCall(IPolicyConfig* policy, PCWSTR id, ERole role)
    {
        __try { return policy->SetDefaultEndpoint(id, role); }
        __except (OnlyAccessViolation(GetExceptionCode())) { g_outputOff = true; return E_UNEXPECTED; }
    }
    /// Null on a Windows without this very interface: the apps' output buttons aren't shown then. The sound worker's only.
    IAppOutputs* AppOutputs()
    {
        static auto& outputs = *new com_ptr<IAppOutputs>;
        static bool tried;
        if (!tried)
        {
            tried = true;
            const winrt::hstring name = L"Windows.Media.Internal.AudioPolicyConfig";
            if (const HRESULT hr = RoGetActivationFactory(static_cast<HSTRING>(winrt::get_abi(name)), __uuidof(IAppOutputs), outputs.put_void()); FAILED(hr))
                Log(L"quick panel: no output by app on this Windows (" + std::to_wstring(hr) + L")");
        }
        return g_appOutputsOff ? nullptr : outputs.get();
    }
    std::wstring AppOutOf(unsigned pid)
    {
        winrt::hstring name;
        const auto outputs = AppOutputs();
        return outputs && SUCCEEDED(AppOutputCall(outputs, pid, eMultimedia, nullptr, reinterpret_cast<HSTRING*>(winrt::put_abi(name)))) ? AppOutId(std::wstring(name)) : std::wstring();
    }

    /// The output and the microphone in use, the outputs, and the apps playing now.
    void ReadSound()
    {
        if (!g_soundDevices)
        {
            if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(g_soundDevices.put())))) return;
            static auto& events = *new com_ptr<IMMNotificationClient>(winrt::make<DeviceEvents>());
            g_soundDevices->RegisterEndpointNotificationCallback(events.get());
        }
        Follow(g_out, eRender);
        Follow(g_mic, eCapture);
        PanelData now;
        float level = 0; BOOL mute = FALSE;
        now.HasVolume = g_out.Volume && SUCCEEDED(g_out.Volume->GetMasterVolumeLevelScalar(&level)) && SUCCEEDED(g_out.Volume->GetMute(&mute));
        now.Volume = Percent(level); now.Mute = mute != FALSE;
        now.HasMic = g_mic.Volume && SUCCEEDED(g_mic.Volume->GetMute(&mute));
        now.Mic = !mute;
        com_ptr<IMMDeviceCollection> all;
        UINT count = 0;
        if (SUCCEEDED(g_soundDevices->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, all.put()))) all->GetCount(&count);
        for (UINT i = 0; i < count; i++)
        {
            com_ptr<IMMDevice> device; com_ptr<IPropertyStore> store;
            if (FAILED(all->Item(i, device.put())) || FAILED(device->OpenPropertyStore(STGM_READ, store.put()))) continue;
            SoundOut o{ DeviceId(device.get()), TextOf(store.get(), PKEY_Device_DeviceDesc), TextOf(store.get(), PKEY_DeviceInterface_FriendlyName) };
            PROPVARIANT form; PropVariantInit(&form);
            if (SUCCEEDED(store->GetValue(FormFactorKey, &form)) && form.vt == VT_UI4) o.Form = static_cast<int>(form.ulVal);
            PropVariantClear(&form);
            now.Outs.push_back(o);
        }
        now.Out = DefaultOut(now.Outs, g_out.Id);
        std::vector<SoundSession> sessions;
        EachSession([&](const SoundSession& s, ISimpleAudioVolume*) { sessions.push_back(s); });
        for (const auto& a : SoundApps(sessions)) now.Apps.push_back({ a, ProgramName(a.Path), AppOutOf(a.Pid) });
        now.AppOutputs = AppOutputs() != nullptr;
        Share([&](PanelData& d)
        {
            d.HasVolume = now.HasVolume; d.Volume = now.Volume; d.Mute = now.Mute; d.HasMic = now.HasMic;
            if (g_changing[static_cast<int>(Tile::Mic)] == 0) d.Mic = now.Mic;
            d.Outs = std::move(now.Outs); d.Out = now.Out; d.Apps = std::move(now.Apps); d.AppOutputs = now.AppOutputs;
        });
    }

    /// A volume asked for: the newest one per bar ("" the output, else a program's path); a drag's values in between are skipped.
    std::mutex g_wantLock;
    std::map<std::wstring, int>& g_wantVolume = *new std::map<std::wstring, int>;
    void SetVolume(const std::wstring& path, int value)
    {
        { std::lock_guard g(g_wantLock); if (!g_wantVolume.insert_or_assign(path, value).second) return; } // its job already waits
        g_soundWorker.Post([path]
        {
            int v;
            { std::lock_guard g(g_wantLock); v = g_wantVolume[path]; g_wantVolume.erase(path); }
            if (path.empty())
            {
                if (!g_out.Volume) return;
                g_out.Volume->SetMasterVolumeLevelScalar(v / 100.0f, &OwnChange);
                BOOL mute = FALSE;
                if (SUCCEEDED(g_out.Volume->GetMute(&mute)) && mute) g_out.Volume->SetMute(FALSE, &OwnChange);
                Share([&](PanelData& d) { d.Volume = v; d.Mute = false; });
                return;
            }
            EachSession([&](const SoundSession& s, ISimpleAudioVolume* volume)
            {
                if (SameText(s.Path, path)) { volume->SetMasterVolume(v / 100.0f, &OwnChange); if (s.Mute) volume->SetMute(FALSE, &OwnChange); }
            });
            Share([&](PanelData& d) { for (auto& a : d.Apps) if (SameText(a.Sound.Path, path)) { a.Sound.Volume = v; a.Sound.Mute = false; } });
        });
    }
    void SetMute(const std::wstring& path, bool mute)
    {
        g_soundWorker.Post([path, mute]
        {
            if (path.empty()) { if (g_out.Volume) g_out.Volume->SetMute(mute, &OwnChange); }
            else EachSession([&](const SoundSession& s, ISimpleAudioVolume* volume) { if (SameText(s.Path, path)) volume->SetMute(mute, &OwnChange); });
            ReadSound();
        });
    }
    void SetOutput(const std::wstring& id)
    {
        { std::lock_guard g(g_sharedLock); g_shared.Out = DefaultOut(g_shared.Outs, id); }
        g_soundWorker.Post([id]
        {
            com_ptr<IPolicyConfig> policy;
            HRESULT hr = g_outputOff ? E_UNEXPECTED : CoCreateInstance(PolicyConfigClass, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(policy.put()));
            for (int role = 0; role <= 2 && SUCCEEDED(hr); role++) hr = DefaultOutputCall(policy.get(), id.c_str(), static_cast<ERole>(role)); // console, multimedia, communications
            if (FAILED(hr)) Log(L"quick panel: the output wasn't changed (" + std::to_wstring(hr) + L")");
            ReadSound(); // what Windows says now
        });
    }

    /// An app's own output ("" gives it back to Windows' default), for the roles programs play with; then what Windows says now.
    void SetAppOutput(const std::wstring& path, unsigned pid, const std::wstring& id)
    {
        g_soundWorker.Post([path, pid, id]
        {
            const auto outputs = AppOutputs();
            if (!outputs || !SameText(ImageOf(pid), path)) return; // that process is gone (its number may be another program's)
            const winrt::hstring name(AppOutName(id));
            for (const auto role : { eConsole, eMultimedia })
                if (const HRESULT hr = AppOutputCall(outputs, pid, role, static_cast<HSTRING>(winrt::get_abi(name)), nullptr); FAILED(hr))
                    Log(L"quick panel: the output of " + FileName(path) + L" wasn't changed (" + std::to_wstring(hr) + L")");
            const auto now = AppOutOf(pid);
            if (!SameText(now, id)) Log(L"quick panel: the output of " + FileName(path) + L" reads back as another one");
            Share([&](PanelData& d) { for (auto& a : d.Apps) if (SameText(a.Sound.Path, path)) a.Out = now; });
            Sleep(300); // the program moves its sound over
            ReadSound();
        });
    }

    // ---------- media ----------
    namespace MediaControl = winrt::Windows::Media::Control;
    std::mutex g_sessionLock;
    struct SessionNow { MediaControl::GlobalSystemMediaTransportControlsSession Session{ nullptr }; };
    SessionNow& g_session = *new SessionNow;

    /// Windows' own decoder for a picture, by its first bytes: JPEG, PNG or BMP. Any program can offer a picture, so no other codec
    /// installed on the PC ever sees it, nor one over 16 MB.
    com_ptr<IWICBitmapDecoder> CoverDecoder(IStream* stream)
    {
        com_ptr<IWICBitmapDecoder> decoder;
        STATSTG stat{};
        BYTE head[8]{}; ULONG read = 0;
        if (FAILED(stream->Stat(&stat, STATFLAG_NONAME)) || stat.cbSize.QuadPart > 16u << 20 || FAILED(stream->Read(head, sizeof head, &read)) || read < sizeof head
            || FAILED(stream->Seek({}, STREAM_SEEK_SET, nullptr))) return decoder;
        const auto kind = PictureKind(head);
        const CLSID* codec = kind == Picture::Jpeg ? &CLSID_WICJpegDecoder : kind == Picture::Png ? &CLSID_WICPngDecoder : kind == Picture::Bmp ? &CLSID_WICBmpDecoder : nullptr;
        if (!codec || FAILED(CoCreateInstance(*codec, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(decoder.put()))) || FAILED(decoder->Initialize(stream, WICDecodeMetadataCacheOnDemand))) decoder = nullptr;
        return decoder;
    }

    /// The session's picture, its middle square at CoverPx (premultiplied BGRA); empty without one.
    std::vector<uint8_t> ReadCover(const MediaControl::GlobalSystemMediaTransportControlsSessionMediaProperties& props)
    {
        std::vector<uint8_t> pixels;
        try
        {
            const auto reference = props.Thumbnail();
            if (!reference) return pixels;
            const auto stream = reference.OpenReadAsync().get();
            com_ptr<IStream> native;
            com_ptr<IWICImagingFactory> wic;
            com_ptr<IWICBitmapDecoder> decoder;
            com_ptr<IWICBitmapFrameDecode> frame;
            com_ptr<IWICBitmapClipper> clipper;
            com_ptr<IWICBitmapScaler> scaler;
            com_ptr<IWICFormatConverter> converter;
            UINT w = 0, h = 0;
            if (FAILED(CreateStreamOverRandomAccessStream(winrt::get_unknown(stream), IID_PPV_ARGS(native.put())))
                || FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put())))
                || !(decoder = CoverDecoder(native.get())) || FAILED(decoder->GetFrame(0, frame.put()))
                || FAILED(frame->GetSize(&w, &h)) || !w || !h || w > 8192 || h > 8192) return pixels;
            const UINT side = (std::min)(w, h);
            const WICRect square{ static_cast<INT>((w - side) / 2), static_cast<INT>((h - side) / 2), static_cast<INT>(side), static_cast<INT>(side) };
            if (FAILED(wic->CreateBitmapClipper(clipper.put())) || FAILED(clipper->Initialize(frame.get(), &square))
                || FAILED(wic->CreateBitmapScaler(scaler.put())) || FAILED(scaler->Initialize(clipper.get(), CoverPx, CoverPx, WICBitmapInterpolationModeFant))
                || FAILED(wic->CreateFormatConverter(converter.put()))
                || FAILED(converter->Initialize(scaler.get(), GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom))) return pixels;
            pixels.resize(CoverPx * CoverPx * 4);
            if (FAILED(converter->CopyPixels(nullptr, CoverPx * 4, static_cast<UINT>(pixels.size()), pixels.data()))) pixels.clear();
        }
        catch (...) { pixels.clear(); } // a picture the player took back: no cover
        return pixels;
    }

    /// The app's name as the Start menu shows it, else its id without ".exe".
    std::wstring MediaApp(std::wstring id)
    {
        com_ptr<IShellItem> item;
        wchar_t* name = nullptr;
        if (SUCCEEDED(SHCreateItemFromParsingName((L"shell:AppsFolder\\" + id).c_str(), nullptr, IID_PPV_ARGS(item.put()))) && SUCCEEDED(item->GetDisplayName(SIGDN_NORMALDISPLAY, &name))) id = name;
        CoTaskMemFree(name);
        if (id.size() > 4 && _wcsicmp(id.c_str() + id.size() - 4, L".exe") == 0) id.resize(id.size() - 4);
        return id;
    }

    /// Windows' current media session, as KOS Bar reads it (bar\KosBar.cpp's ReadSession and MediaThread).
    void ReadMedia(const MediaControl::GlobalSystemMediaTransportControlsSessionManager& manager)
    {
        PanelMedia next;
        try
        {
            const auto session = manager.GetCurrentSession();
            { std::lock_guard g(g_sessionLock); g_session.Session = session; }
            if (session)
            {
                const auto info = session.GetPlaybackInfo();
                const auto controls = info.Controls();
                next.Playing = info.PlaybackStatus() == MediaControl::GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing;
                next.Previous = controls.IsPreviousEnabled();
                next.Next = controls.IsNextEnabled();
                next.Toggle = controls.IsPlayPauseToggleEnabled() || (next.Playing ? controls.IsPauseEnabled() : controls.IsPlayEnabled());
                const auto props = session.TryGetMediaPropertiesAsync().get();
                next.Title = props.Title().c_str();
                next.Artist = props.Artist().c_str();
                next.Present = !next.Title.empty() || !next.Artist.empty(); // a session with nothing to show (a paused tab): hidden
                if (next.Present) { next.App = MediaApp(session.SourceAppUserModelId().c_str()); next.Cover = ReadCover(props); }
            }
        }
        catch (...) { next = {}; }
        Share([&](PanelData& d) { d.Media = std::move(next); });
    }

    void MediaThread()
    {
        try
        {
            winrt::init_apartment(winrt::apartment_type::multi_threaded);
            const auto manager = MediaControl::GlobalSystemMediaTransportControlsSessionManager::RequestAsync().get();
            const auto wake = CreateEventW(nullptr, FALSE, TRUE, nullptr);
            winrt::event_token propsToken{}, playToken{};
            MediaControl::GlobalSystemMediaTransportControlsSession watched{ nullptr };
            manager.CurrentSessionChanged([wake](auto&&, auto&&) { SetEvent(wake); });
            while (WaitForSingleObject(wake, INFINITE) == WAIT_OBJECT_0)
            {
                const auto current = manager.GetCurrentSession();
                if (current != watched)
                {
                    if (watched) { watched.MediaPropertiesChanged(propsToken); watched.PlaybackInfoChanged(playToken); }
                    watched = current;
                    if (watched)
                    {
                        propsToken = watched.MediaPropertiesChanged([wake](auto&&, auto&&) { SetEvent(wake); });
                        playToken = watched.PlaybackInfoChanged([wake](auto&&, auto&&) { SetEvent(wake); });
                    }
                }
                ReadMedia(manager);
            }
        }
        catch (...) { Log(L"quick panel: no media session on this Windows"); }
    }

    /// -1 the previous track, 0 play or pause, 1 the next one.
    void MediaCommand(int what)
    {
        MediaControl::GlobalSystemMediaTransportControlsSession session{ nullptr };
        { std::lock_guard g(g_sessionLock); session = g_session.Session; }
        if (session) std::thread([session, what]
        {
            try
            {
                winrt::init_apartment(winrt::apartment_type::multi_threaded);
                if (what < 0) session.TrySkipPreviousAsync().get();
                else if (what > 0) session.TrySkipNextAsync().get();
                else session.TryTogglePlayPauseAsync().get();
            }
            catch (...) {} // the player went away or refused: the next media event redraws the buttons as they are
        }).detach();
    }

    // ---------- brightness ----------
    // A laptop's own panel through WMI (WmiMonitorBrightness and WmiSetBrightness, as a standard user); any other monitor through
    // DDC/CI (dxva2), with KOS Toolbox's rules (Ddc.cs): only when its capabilities list code 10h, and the last value written is read
    // back. Nothing is saved in the monitor's own memory (SaveCurrentMonitorSettings is never called).
    std::map<std::wstring, LatestWrite>& g_lightWrites = *new std::map<std::wstring, LatestWrite>; // under g_wantLock

    /// WMI's root\WMI; null when it isn't there.
    com_ptr<IWbemServices> Wmi()
    {
        com_ptr<IWbemLocator> locator;
        com_ptr<IWbemServices> services;
        if (FAILED(CoCreateInstance(CLSID_WbemLocator, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(locator.put())))
            || FAILED(locator->ConnectServer(_bstr_t(L"ROOT\\WMI"), nullptr, nullptr, nullptr, WBEM_FLAG_CONNECT_USE_MAX_WAIT, nullptr, nullptr, services.put()))
            || FAILED(CoSetProxyBlanket(services.get(), RPC_C_AUTHN_WINNT, RPC_C_AUTHZ_NONE, nullptr, RPC_C_AUTHN_LEVEL_CALL, RPC_C_IMP_LEVEL_IMPERSONATE, nullptr, EOAC_NONE))) return nullptr;
        return services;
    }
    com_ptr<IWbemClassObject> WmiFirst(IWbemServices* services, const wchar_t* query)
    {
        com_ptr<IEnumWbemClassObject> found;
        com_ptr<IWbemClassObject> object;
        ULONG n = 0;
        if (SUCCEEDED(services->ExecQuery(_bstr_t(L"WQL"), _bstr_t(query), WBEM_FLAG_FORWARD_ONLY | WBEM_FLAG_RETURN_IMMEDIATELY, nullptr, found.put()))) found->Next(3000, 1, object.put(), &n);
        return object;
    }
    bool PanelLight(int& percent)
    {
        const auto services = Wmi();
        const auto object = services ? WmiFirst(services.get(), L"SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE") : nullptr;
        _variant_t v;
        if (!object || FAILED(object->Get(L"CurrentBrightness", 0, &v, nullptr, nullptr)) || v.vt == VT_NULL) return false;
        percent = std::clamp(static_cast<int>(static_cast<long>(v)), 0, 100);
        return true;
    }
    bool SetPanelLight(int percent)
    {
        const auto services = Wmi();
        const auto object = services ? WmiFirst(services.get(), L"SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE") : nullptr;
        com_ptr<IWbemClassObject> type, method, in;
        _variant_t path;
        if (!object || FAILED(object->Get(L"__PATH", 0, &path, nullptr, nullptr)) || path.vt != VT_BSTR
            || FAILED(services->GetObject(_bstr_t(L"WmiMonitorBrightnessMethods"), 0, nullptr, type.put(), nullptr))
            || FAILED(type->GetMethod(L"WmiSetBrightness", 0, method.put(), nullptr)) || FAILED(method->SpawnInstance(0, in.put()))) return false;
        _variant_t timeout(0L, VT_I4), value(static_cast<BYTE>(percent));
        return SUCCEEDED(in->Put(L"Timeout", 0, &timeout, 0)) && SUCCEEDED(in->Put(L"Brightness", 0, &value, 0))
            && SUCCEEDED(services->ExecMethod(path.bstrVal, _bstr_t(L"WmiSetBrightness"), 0, nullptr, in.get(), nullptr, nullptr));
    }

    /// The physical monitor behind a screen (the first one, when the desktop is duplicated: the toolbox's choice too).
    bool WithMonitor(const std::wstring& device, const std::function<bool(HANDLE)>& work)
    {
        struct Find { const std::wstring& Device; HMONITOR Monitor; } find{ device, nullptr };
        EnumDisplayMonitors(nullptr, nullptr, [](HMONITOR m, HDC, LPRECT, LPARAM p) -> BOOL
        {
            auto& f = *reinterpret_cast<Find*>(p);
            MONITORINFOEXW info{}; info.cbSize = sizeof info;
            if (GetMonitorInfoW(m, &info) && f.Device == info.szDevice) { f.Monitor = m; return FALSE; }
            return TRUE;
        }, reinterpret_cast<LPARAM>(&find));
        DWORD count = 0;
        if (!find.Monitor || !GetNumberOfPhysicalMonitorsFromHMONITOR(find.Monitor, &count) || !count) return false;
        std::vector<PHYSICAL_MONITOR> monitors(count);
        if (!GetPhysicalMonitorsFromHMONITOR(find.Monitor, count, monitors.data())) return false;
        const bool ok = work(monitors[0].hPhysicalMonitor);
        DestroyPhysicalMonitors(count, monitors.data());
        return ok;
    }
    const BYTE LightCode = 0x10;
    bool ReadMonitor(HANDLE monitor, DWORD& value, DWORD& max)
    {
        for (int i = 0; i < 2; i++) // a monitor may miss one request
        {
            if (GetVCPFeatureAndVCPFeatureReply(monitor, LightCode, nullptr, &value, &max)) return true;
            Sleep(100);
        }
        return false;
    }

    /// The screens now, by GDI name (a duplicated desktop is one, named after its first monitor).
    std::map<std::wstring, PanelScreen> ScreensNow()
    {
        std::map<std::wstring, PanelScreen> r;
        UINT32 paths = 0, modes = 0;
        if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &paths, &modes) != ERROR_SUCCESS) return r;
        std::vector<DISPLAYCONFIG_PATH_INFO> path(paths);
        std::vector<DISPLAYCONFIG_MODE_INFO> mode(modes);
        if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, &paths, path.data(), &modes, mode.data(), nullptr) != ERROR_SUCCESS) return r;
        path.resize(paths);
        for (const auto& p : path)
        {
            DISPLAYCONFIG_SOURCE_DEVICE_NAME name{};
            name.header = { DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, sizeof name, p.sourceInfo.adapterId, p.sourceInfo.id };
            if (DisplayConfigGetDeviceInfo(&name.header) != ERROR_SUCCESS) continue;
            const auto by = p.targetInfo.outputTechnology;
            auto& s = r[name.viewGdiDeviceName];
            if (s.Path.empty())
            {
                DISPLAYCONFIG_TARGET_DEVICE_NAME target{};
                target.header = { DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME, sizeof target, p.targetInfo.adapterId, p.targetInfo.id };
                if (DisplayConfigGetDeviceInfo(&target.header) == ERROR_SUCCESS) { s.Name = target.monitorFriendlyDeviceName; s.Path = target.monitorDevicePath; }
                if (s.Path.empty()) s.Path = name.viewGdiDeviceName;
            }
            s.Internal |= by == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL || by == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
                || by == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED || by == DISPLAYCONFIG_OUTPUT_TECHNOLOGY_LVDS;
        }
        return r;
    }

    // Monitors that take a brightness but always answer the same number (SilentMonitor): the value last set is the one shown, kept in
    // brightness.txt beside the config ("the monitor's device path" TAB "percent" TAB "the answer it always gives"). The light worker's only.
    struct Silent { int Asked, Answer; };
    std::map<std::wstring, Silent>& SilentScreens()
    {
        static auto& known = *new std::map<std::wstring, Silent>;
        static bool read;
        if (read) return known;
        read = true;
        const auto text = ReadText(Folder() + L"\\brightness.txt", 4096);
        for (size_t at = 0; at < text.size();)
        {
            const auto end = (std::min)(text.find(L'\n', at), text.size());
            const auto line = text.substr(at, end - at);
            at = end + 1;
            wchar_t name[256]; int asked, answer;
            if (swscanf_s(line.c_str(), L"%255[^\t]\t%d\t%d", name, 256, &asked, &answer) == 3 && asked >= 0 && asked <= 100) known[name] = { asked, answer };
        }
        return known;
    }
    /// What to show for a monitor that says `read` now; before: what it said before `asked` was written (-1: nothing was).
    int LightShown(const std::wstring& device, int read, int asked = -1, int before = -1)
    {
        auto& known = SilentScreens();
        const auto old = known.find(device);
        const auto save = [&]
        {
            std::wstring text;
            for (const auto& [name, s] : known) text += name + L"\t" + std::to_wstring(s.Asked) + L"\t" + std::to_wstring(s.Answer) + L"\n";
            WriteText(Folder() + L"\\brightness.txt", text);
        };
        if (asked >= 0 && (SilentMonitor(asked, read, before) || (old != known.end() && read == old->second.Answer))) { known[device] = { asked, read }; save(); return asked; }
        if (old == known.end()) return read;
        if (read == old->second.Answer) return old->second.Asked;
        known.erase(old); save(); // it answers after all
        return read;
    }

    /// Which screens take a brightness, asked once per change of the monitors (a monitor's list of codes can take seconds).
    std::atomic<bool> g_screensWait;
    void FindScreens()
    {
        Sleep(1500); // a change of monitors comes as several messages, and a monitor that just woke up doesn't answer yet
        std::map<std::wstring, PanelScreen> found;
        for (const auto& [device, screen] : ScreensNow())
        {
            PanelScreen s = screen;
            const bool internal = s.Internal;
            bool listed = false, answered = false;
            if (internal) answered = PanelLight(s.Value);
            else WithMonitor(device, [&](HANDLE monitor)
            {
                DWORD length = 0, value = 0, max = 0;
                if (!GetCapabilitiesStringLength(monitor, &length) || !length || length > 65536) return false;
                std::string caps(length, '\0');
                if (!CapabilitiesRequestAndCapabilitiesReply(monitor, caps.data(), length)) return false;
                listed = ListsVcp(caps, LightCode);
                if (listed && ReadMonitor(monitor, value, max)) { answered = max > 0; s.Max = max; s.Value = LightShown(s.Path, FromMonitor(value, max)); }
                return true;
            });
            if (BrightnessShown(internal, listed, answered, s.Max)) found[device] = s;
            if (g_perf) Log(L"quick panel: " + device + (internal ? L" own panel" : L" monitor") + (listed ? L", lists brightness" : L"") + (answered ? L", at " + std::to_wstring(s.Value) + L"% of " + std::to_wstring(s.Max) : L", no answer"));
        }
#ifdef KOS_START_PROBE
        if (g_testBar) // a second screen that isn't there, for the look of two bars: nothing is written to it
        {
            PanelScreen fake; fake.Name = L"Test 24"; fake.Path = L"test"; fake.Value = 40;
            found[L"test"] = fake;
        }
#endif
        Share([&](PanelData& d) { d.Screens = std::move(found); });
    }
    void FindScreensSoon() { PostOnce(g_lightWorker, g_screensWait, FindScreens); }

    bool ReadLight(const std::wstring& device, PanelScreen& s)
    {
        if (s.Internal) return PanelLight(s.Value);
#ifdef KOS_START_PROBE
        if (device == L"test") return true;
#endif
        return WithMonitor(device, [&](HANDLE monitor)
        {
            DWORD value = 0, max = 0;
            if (!ReadMonitor(monitor, value, max) || !max) return false;
            s.Max = max; s.Value = FromMonitor(value, max);
            return true;
        });
    }
    /// The value now, when the panel opens; a screen that stopped answering loses its bar.
    void ReadLightSoon(const std::wstring& device)
    {
        PanelScreen s;
        { std::lock_guard g(g_sharedLock); const auto it = g_shared.Screens.find(device); if (it == g_shared.Screens.end()) return; s = it->second; }
        g_lightWorker.Post([device, s]() mutable
        {
            const bool ok = ReadLight(device, s);
            if (ok && !s.Internal) s.Value = LightShown(s.Path, s.Value);
            { std::lock_guard g(g_wantLock); if (g_lightWrites[device].Waiting) return; } // the user already moved it
            Share([&](PanelData& d) { if (ok) d.Screens[device] = s; else d.Screens.erase(device); });
        });
    }
    void WriteLights(const std::wstring& device)
    {
        PanelScreen s;
        bool there;
        { std::lock_guard g(g_sharedLock); const auto it = g_shared.Screens.find(device); there = it != g_shared.Screens.end(); if (there) s = it->second; }
        if (!there) { std::lock_guard g(g_wantLock); g_lightWrites.erase(device); return; }
        int value, before = -1;
        if (PanelScreen now = s; !s.Internal && ReadLight(device, now)) before = now.Value;
        for (;;)
        {
            { std::lock_guard g(g_wantLock); if (!g_lightWrites[device].Next(value)) return; }
#ifdef KOS_START_PROBE
            if (device == L"test")
            {
                Log(L"test screen: " + std::to_wstring(value));
                s.Value = value;
                Share([&](PanelData& d) { d.Screens[device] = s; });
                std::lock_guard g(g_wantLock); g_lightWrites[device].Done();
                continue;
            }
#endif
            const bool ok = s.Internal ? SetPanelLight(value) : WithMonitor(device, [&](HANDLE monitor) { return SetVCPFeature(monitor, LightCode, ToMonitor(value, s.Max)) != FALSE; });
            if (!ok) Log(L"quick panel: " + device + L" refused brightness " + std::to_wstring(value) + L"% (" + std::to_wstring(GetLastError()) + L")");
            if (!s.Internal) Sleep(100); // MCCS asks for a pause before the next request
            { std::lock_guard g(g_wantLock); if (!g_lightWrites[device].Done()) continue; }
            const bool read = ReadLight(device, s); // the last one: what the screen says now
            if (g_perf) Log(L"quick panel: " + device + L" set to " + std::to_wstring(value) + L"%, reads back " + (read ? std::to_wstring(s.Value) + L"%" : L"nothing"));
            if (read && ok && !s.Internal) { const int says = s.Value; s.Value = LightShown(s.Path, says, value, before); before = says; }
            { std::lock_guard g(g_wantLock); if (g_lightWrites[device].Waiting) continue; }
            Share([&](PanelData& d) { if (const auto it = d.Screens.find(device); read && it != d.Screens.end()) it->second = s; });
        }
    }
    void SetLight(const std::wstring& device, int value)
    {
        { std::lock_guard g(g_wantLock); auto& w = g_lightWrites[device]; const bool waits = w.Waiting; w.Want(value); if (waits) return; }
        g_lightWorker.Post([device] { WriteLights(device); });
    }

    // ---------- HDR ----------
    /// The screens that can show HDR, and whether it is on in any.
    std::vector<DISPLAYCONFIG_DEVICE_INFO_HEADER> HdrScreens(bool& on)
    {
        std::vector<DISPLAYCONFIG_DEVICE_INFO_HEADER> r;
        on = false;
        UINT32 paths = 0, modes = 0;
        if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &paths, &modes) != ERROR_SUCCESS) return r;
        std::vector<DISPLAYCONFIG_PATH_INFO> path(paths);
        std::vector<DISPLAYCONFIG_MODE_INFO> mode(modes);
        if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, &paths, path.data(), &modes, mode.data(), nullptr) != ERROR_SUCCESS) return r;
        path.resize(paths);
        for (const auto& p : path)
        {
            DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2 info{};
            info.header = { DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2, sizeof info, p.targetInfo.adapterId, p.targetInfo.id };
            if (DisplayConfigGetDeviceInfo(&info.header) != ERROR_SUCCESS || !info.highDynamicRangeSupported) continue;
            on |= info.activeColorMode == DISPLAYCONFIG_ADVANCED_COLOR_MODE_HDR;
            r.push_back(info.header);
        }
        return r;
    }
    void SetHdr(bool on)
    {
        bool now;
        for (const auto& screen : HdrScreens(now))
        {
            DISPLAYCONFIG_SET_HDR_STATE set{};
            set.header = { DISPLAYCONFIG_DEVICE_INFO_SET_HDR_STATE, sizeof set, screen.adapterId, screen.id };
            set.enableHdr = on;
            if (const LONG error = DisplayConfigSetDeviceInfo(&set.header)) Log(L"quick panel: HDR wasn't changed (" + std::to_wstring(error) + L")");
        }
    }

    // ---------- VPN (Windows' own, RAS) ----------
    // rasapi32.dll brings Windows' network modules with it, so it is loaded only on a PC whose phone books have an entry.
    struct Ras
    {
        decltype(&RasEnumEntriesW) Entries; decltype(&RasGetEntryPropertiesW) Properties; decltype(&RasEnumConnectionsW) Connections;
        decltype(&RasGetEntryDialParamsW) Params; decltype(&RasGetCredentialsW) Credentials; decltype(&RasDialW) Dial; decltype(&RasHangUpW) HangUp;
    };
    bool PhoneBook(REFKNOWNFOLDERID folder)
    {
        wchar_t* base = nullptr;
        WIN32_FILE_ATTRIBUTE_DATA a{};
        const bool there = SUCCEEDED(SHGetKnownFolderPath(folder, 0, nullptr, &base))
            && GetFileAttributesExW((std::wstring(base) + L"\\Microsoft\\Network\\Connections\\Pbk\\rasphone.pbk").c_str(), GetFileExInfoStandard, &a) && a.nFileSizeLow > 0;
        CoTaskMemFree(base);
        return there;
    }
    const Ras* LoadRas()
    {
        if (!PhoneBook(FOLDERID_RoamingAppData) && !PhoneBook(FOLDERID_ProgramData)) return nullptr;
        static const auto ras = []() -> const Ras*
        {
            const auto dll = LoadLibraryExW(L"rasapi32.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
            if (!dll) return nullptr;
            auto r = new Ras{};
            const auto get = [&](auto& f, const char* name) { f = reinterpret_cast<std::remove_reference_t<decltype(f)>>(reinterpret_cast<void*>(GetProcAddress(dll, name))); return f != nullptr; };
            return get(r->Entries, "RasEnumEntriesW") && get(r->Properties, "RasGetEntryPropertiesW") && get(r->Connections, "RasEnumConnectionsW") && get(r->Params, "RasGetEntryDialParamsW")
                && get(r->Credentials, "RasGetCredentialsW") && get(r->Dial, "RasDialW") && get(r->HangUp, "RasHangUpW") ? r : nullptr;
        }();
        return ras;
    }
    struct Vpn { std::wstring Name, Book; HRASCONN Connection = nullptr; };
    std::vector<Vpn> Vpns()
    {
        std::vector<Vpn> r;
        const auto ras = LoadRas();
        if (!ras) return r;
        std::vector<RASENTRYNAMEW> entries(1);
        entries[0].dwSize = sizeof(RASENTRYNAMEW);
        DWORD size = sizeof(RASENTRYNAMEW), count = 0;
        if (ras->Entries(nullptr, nullptr, entries.data(), &size, &count) == ERROR_BUFFER_TOO_SMALL)
        {
            entries.resize(size / sizeof(RASENTRYNAMEW) + 1);
            entries[0].dwSize = sizeof(RASENTRYNAMEW);
            size = static_cast<DWORD>(entries.size() * sizeof(RASENTRYNAMEW));
            if (ras->Entries(nullptr, nullptr, entries.data(), &size, &count) != ERROR_SUCCESS) return r;
        }
        std::vector<RASCONNW> up(16);
        up[0].dwSize = sizeof(RASCONNW);
        DWORD upSize = static_cast<DWORD>(up.size() * sizeof(RASCONNW)), upCount = 0;
        if (ras->Connections(up.data(), &upSize, &upCount) != ERROR_SUCCESS) upCount = 0;
        for (DWORD i = 0; i < count && i < entries.size(); i++)
        {
            DWORD need = 0;
            ras->Properties(entries[i].szPhonebookPath, entries[i].szEntryName, nullptr, &need, nullptr, nullptr);
            if (need < sizeof(RASENTRYW)) need = sizeof(RASENTRYW);
            std::vector<BYTE> buffer(need);
            const auto entry = reinterpret_cast<RASENTRYW*>(buffer.data());
            entry->dwSize = sizeof(RASENTRYW);
            if (ras->Properties(entries[i].szPhonebookPath, entries[i].szEntryName, entry, &need, nullptr, nullptr) != ERROR_SUCCESS || _wcsicmp(entry->szDeviceType, RASDT_Vpn) != 0) continue;
            Vpn v{ entries[i].szEntryName, entries[i].szPhonebookPath };
            for (DWORD c = 0; c < upCount; c++) if (v.Name == up[c].szEntryName) v.Connection = up[c].hrasconn;
            r.push_back(v);
        }
        return r;
    }
    /// On: the only VPN is dialed with what Windows keeps for it. With several, or when Windows has to ask for something, its own page
    /// opens. Off: the connected one hangs up.
    void SetVpn(bool on)
    {
        const auto all = Vpns();
        const auto ras = LoadRas();
        if (!ras) return;
        if (!on) { for (const auto& v : all) if (v.Connection) ras->HangUp(v.Connection); Sleep(500); return; }
        if (all.size() != 1) { OpenUri(L"ms-settings:network-vpn"); return; }
        RASDIALPARAMSW p{ sizeof p };
        wcscpy_s(p.szEntryName, all[0].Name.c_str());
        BOOL kept = FALSE;
        ras->Params(all[0].Book.c_str(), &p, &kept);
        RASCREDENTIALSW c{ sizeof c, RASCM_UserName | RASCM_Password | RASCM_Domain };
        if (ras->Credentials(all[0].Book.c_str(), all[0].Name.c_str(), &c) == ERROR_SUCCESS)
        {
            if (c.dwMask & RASCM_UserName) wcscpy_s(p.szUserName, c.szUserName);
            if (c.dwMask & RASCM_Password) wcscpy_s(p.szPassword, c.szPassword); // Windows' stand-in for the kept password, not the password
            if (c.dwMask & RASCM_Domain) wcscpy_s(p.szDomain, c.szDomain);
        }
        HRASCONN connection = nullptr;
        const DWORD error = ras->Dial(nullptr, all[0].Book.c_str(), &p, 0, nullptr, &connection); // waits for the answer (this is a worker)
        SecureZeroMemory(&p, sizeof p); SecureZeroMemory(&c, sizeof c);
        if (!error) return;
        if (connection) ras->HangUp(connection);
        Log(L"quick panel: the VPN didn't connect (" + std::to_wstring(error) + L"): Windows' page");
        OpenUri(L"ms-settings:network-vpn");
    }

    // ---------- night light ----------
    const wchar_t* const NightKey = L"Software\\Microsoft\\Windows\\CurrentVersion\\CloudStore\\Store\\DefaultAccount\\Current\\"
        L"default$windows.data.bluelightreduction.bluelightreductionstate\\windows.data.bluelightreduction.bluelightreductionstate";
    Night NightNow(unsigned long long& stamp)
    {
        std::vector<uint8_t> data(512);
        DWORD size = static_cast<DWORD>(data.size());
        stamp = 0;
        if (RegGetValueW(HKEY_CURRENT_USER, NightKey, L"Data", RRF_RT_REG_BINARY, nullptr, data.data(), &size) != ERROR_SUCCESS) return Night::Unknown;
        data.resize(size);
        return ReadNight(data, stamp);
    }
    bool g_nightRefused; // a write Windows didn't keep: no block any more (the pc worker's only)
    void SetNight(bool on)
    {
        unsigned long long stamp;
        if (NightNow(stamp) == Night::Unknown) return;
        FILETIME file; GetSystemTimeAsFileTime(&file);
        const auto ticks = static_cast<unsigned long long>(file.dwHighDateTime) << 32 | file.dwLowDateTime;
        const auto data = WriteNight(on, ticks / 10000000 - 11644473600ull, stamp, ticks);
        const LONG error = RegSetKeyValueW(HKEY_CURRENT_USER, NightKey, L"Data", REG_BINARY, data.data(), static_cast<DWORD>(data.size()));
        Sleep(300);
        if (error || NightNow(stamp) != (on ? Night::On : Night::Off)) { g_nightRefused = true; Log(L"quick panel: Windows didn't keep the night light's state: no block for it"); }
    }

    // ---------- Bluetooth devices ----------
    std::wstring GuidText(const GUID& id) { wchar_t t[40]; return StringFromGUID2(id, t, 40) ? t : L""; }

    /// By container id, what the present Bluetooth nodes say: the battery percent (as KOS Toolbox's BluetoothBattery.cs reads it: what
    /// Windows' own Settings shows; -1 when none) and the device's class (0 when none).
    struct BtNode { int Battery = -1; UINT32 Class = 0; };
    std::map<std::wstring, BtNode> BtNodes()
    {
        static const DEVPROPKEY deviceClass{ { 0x2bd67d8b, 0x8beb, 0x48d5, { 0x87, 0xe0, 0x6c, 0xda, 0x34, 0x28, 0x04, 0x0a } }, 4 }; // DEVPKEY_Bluetooth_ClassOfDevice
        static const DEVPROPKEY battery{ { 0x104ea319, 0x6ee2, 0x4701, { 0xbd, 0x47, 0x8d, 0xdb, 0xf4, 0x25, 0xbb, 0xe5 } }, 2 };
        static const DEVPROPKEY container{ { 0x8c7ed206, 0x3f8a, 0x4827, { 0xb3, 0xab, 0xae, 0x9e, 0x1f, 0xae, 0xfc, 0x6c } }, 2 };
        std::map<std::wstring, BtNode> r;
        for (const auto by : { L"BTHENUM", L"BTHLE", L"BTHLEDEVICE" })
        {
            const auto set = SetupDiGetClassDevsW(nullptr, by, nullptr, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (set == INVALID_HANDLE_VALUE) continue;
            SP_DEVINFO_DATA node{ sizeof node };
            for (DWORD i = 0; SetupDiEnumDeviceInfo(set, i, &node); i++)
            {
                BYTE percent = 0; UINT32 kind = 0; GUID id{}; DEVPROPTYPE type; DWORD used;
                if (!SetupDiGetDevicePropertyW(set, &node, &container, &type, reinterpret_cast<BYTE*>(&id), sizeof id, &used, 0)) continue;
                if (SetupDiGetDevicePropertyW(set, &node, &battery, &type, &percent, 1, &used, 0) && percent <= 100) r[GuidText(id)].Battery = percent;
                if (SetupDiGetDevicePropertyW(set, &node, &deviceClass, &type, reinterpret_cast<BYTE*>(&kind), sizeof kind, &used, 0) && kind) r[GuidText(id)].Class = kind;
            }
            SetupDiDestroyDeviceInfoList(set);
        }
        return r;
    }

    /// Every sound endpoint with its device's container, connected or not.
    void EachContainerEndpoint(const std::function<void(const std::wstring&, IMMDevice*)>& each)
    {
        com_ptr<IMMDeviceEnumerator> devices;
        com_ptr<IMMDeviceCollection> all;
        UINT count = 0;
        if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(devices.put())))
            || FAILED(devices->EnumAudioEndpoints(eAll, DEVICE_STATE_ACTIVE | DEVICE_STATE_UNPLUGGED, all.put())) || FAILED(all->GetCount(&count))) return;
        for (UINT i = 0; i < count; i++)
        {
            com_ptr<IMMDevice> device; com_ptr<IPropertyStore> store;
            if (FAILED(all->Item(i, device.put())) || FAILED(device->OpenPropertyStore(STGM_READ, store.put()))) continue;
            PROPVARIANT v; PropVariantInit(&v);
            if (SUCCEEDED(store->GetValue(PKEY_Device_ContainerId, &v)) && v.vt == VT_CLSID && v.puuid) each(GuidText(*v.puuid), device.get());
            PropVariantClear(&v);
        }
    }

    /// The Bluetooth audio driver's own switch behind an endpoint (IKsControl of the filter it is connected to); null for any other.
    com_ptr<IKsControl> BtSwitch(IMMDevice* endpoint)
    {
        com_ptr<IDeviceTopology> topology;
        com_ptr<IConnector> connector;
        com_ptr<IMMDeviceEnumerator> devices;
        com_ptr<IMMDevice> filter;
        com_ptr<IKsControl> control;
        wchar_t* id = nullptr;
        if (SUCCEEDED(endpoint->Activate(__uuidof(IDeviceTopology), CLSCTX_ALL, nullptr, topology.put_void())) && SUCCEEDED(topology->GetConnector(0, connector.put()))
            && SUCCEEDED(connector->GetDeviceIdConnectedTo(&id)) && id && SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(devices.put())))
            && SUCCEEDED(devices->GetDevice(id, filter.put()))) filter->Activate(__uuidof(IKsControl), CLSCTX_ALL, nullptr, control.put_void());
        CoTaskMemFree(id);
        return control;
    }

    std::vector<BtDevice> FindBluetooth()
    {
        namespace En = winrt::Windows::Devices::Enumeration;
        const auto wanted = winrt::single_threaded_vector<winrt::hstring>({ L"System.Devices.Aep.IsConnected", L"System.Devices.Aep.ContainerId", L"System.Devices.Aep.IsPaired" });
        std::vector<BtDevice> found;
        // Paired classic and low energy devices (the documented protocol ids), asked for as BluetoothDevice's own pairing selector does:
        // without IssueInquiry off, Windows searches the air for half a minute first.
        for (const auto protocol : { L"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}", L"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}" })
        {
            const std::wstring query = std::wstring(L"System.Devices.Aep.ProtocolId:=\"") + protocol + L"\" AND (System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True OR System.Devices.Aep.Bluetooth.IssueInquiry:=System.StructuredQueryType.Boolean#False)";
            for (const auto& d : En::DeviceInformation::FindAllAsync(query, wanted, En::DeviceInformationKind::AssociationEndpoint).get())
            {
                const auto props = d.Properties();
                if (!winrt::unbox_value_or<bool>(props.TryLookup(L"System.Devices.Aep.IsPaired"), false)) continue;
                BtDevice b;
                b.Name = d.Name().c_str();
                b.On = winrt::unbox_value_or<bool>(props.TryLookup(L"System.Devices.Aep.IsConnected"), false);
                const auto id = props.TryLookup(L"System.Devices.Aep.ContainerId").try_as<winrt::Windows::Foundation::IReference<winrt::guid>>();
                b.Key = id ? GuidText(id.Value()) : std::wstring(d.Id());
                found.push_back(b);
            }
        }
        const auto nodes = BtNodes();
        std::set<std::wstring> sound;
        EachContainerEndpoint([&](const std::wstring& container, IMMDevice* device) { if (!sound.count(container) && BtSwitch(device)) sound.insert(container); });
        for (auto& b : found)
        {
            if (const auto it = nodes.find(b.Key); it != nodes.end())
            {
                if (b.On) b.Battery = it->second.Battery;
                b.Major = it->second.Class >> 8 & 31; b.Minor = it->second.Class >> 2 & 63;
            }
            b.Audio = sound.count(b.Key) != 0;
        }
        return BtList(found);
    }

    std::mutex g_btLock;
    std::set<std::wstring>& g_btBusy = *new std::set<std::wstring>; // being connected or disconnected
    std::atomic<bool> g_devicesWait;
    void ReadDevices()
    {
        std::vector<BtDevice> list;
        if (g_bluetooth == 1) list = FindBluetooth();
        { std::lock_guard g(g_btLock); for (auto& d : list) d.Busy = g_btBusy.count(d.Key) != 0; }
        Share([&](PanelData& d) { d.Devices = std::move(list); });
    }
    void DevicesSoon() { PostOnce(g_btWorker, g_devicesWait, ReadDevices); }

    /// Connects or disconnects a classic headset or speaker: the Bluetooth audio driver's documented one-shot properties
    /// (KSPROPSETID_BtAudio), sent to each of the device's endpoints. A thread of its own: a device that is off takes seconds to fail.
    void ConnectBluetooth(const std::wstring& key, bool connect)
    {
        { std::lock_guard g(g_btLock); if (!g_btBusy.insert(key).second) return; }
        { std::lock_guard g(g_sharedLock); for (auto& d : g_shared.Devices) if (d.Key == key) d.Busy = true; }
        std::thread([key, connect]
        {
            try
            {
                winrt::init_apartment(winrt::apartment_type::multi_threaded);
                int sent = 0;
                EachContainerEndpoint([&](const std::wstring& container, IMMDevice* device)
                {
                    const auto control = container == key ? BtSwitch(device) : nullptr;
                    if (!control) return;
                    KSPROPERTY ask{};
                    ask.Set = KSPROPSETID_BtAudio;
                    ask.Id = connect ? KSPROPERTY_ONESHOT_RECONNECT : KSPROPERTY_ONESHOT_DISCONNECT;
                    ask.Flags = KSPROPERTY_TYPE_GET;
                    ULONG bytes = 0;
                    const HRESULT hr = control->KsProperty(&ask, sizeof ask, nullptr, 0, &bytes);
                    if (SUCCEEDED(hr)) sent++; else Log(L"quick panel: Bluetooth " + std::wstring(connect ? L"connect" : L"disconnect") + L" refused (" + std::to_wstring(hr) + L")");
                });
                bool done = false;
                for (int i = 0; i < 20 && sent && !done; i++)
                {
                    Sleep(500);
                    for (const auto& d : FindBluetooth()) if (d.Key == key && d.On == connect) done = true;
                }
                Log(L"quick panel: Bluetooth " + std::wstring(connect ? L"connect: " : L"disconnect: ") + (done ? L"done" : L"the device didn't answer"));
            }
            catch (...) { Log(L"quick panel: Bluetooth connection failed"); }
            { std::lock_guard g(g_btLock); g_btBusy.erase(key); }
            DevicesSoon();
        }).detach();
    }

    // ---------- the rest, read when the panel opens ----------
    std::atomic<bool> g_pcWait;

    void ReadPc()
    {
        ReadRadios();
        PanelData now;
        now.BluetoothLocked = BluetoothServiceDisabled();
        const auto game = Quick(L"gamemode");
        const auto hdr = !HdrScreens(now.Hdr).empty();
        const auto vpns = Vpns();
        for (const auto& v : vpns) now.Vpn |= v.Connection != nullptr;
        unsigned long long stamp;
        const Night night = g_nightRefused ? Night::Unknown : NightNow(stamp);
        SYSTEM_POWER_STATUS power{};
        const bool battery = GetSystemPowerStatus(&power) && !(power.BatteryFlag & 128) && power.BatteryLifePercent <= 100;
        std::wstring ssid;
        { std::lock_guard g(g_radioLock); ssid = g_ssid; }
        Share([&](PanelData& d)
        {
            const auto free = [](Tile t) { return g_changing[static_cast<int>(t)] == 0; };
            if (free(Tile::Wifi)) d.Wifi = g_wifi;
            if (free(Tile::Bluetooth)) d.Bluetooth = g_bluetooth;
            d.Ssid = ssid; d.BluetoothLocked = now.BluetoothLocked;
            if (free(Tile::Game)) d.Game = game.On;
            d.GameLocked = game.Locked;
            d.HasHdr = hdr; if (free(Tile::Hdr)) d.Hdr = now.Hdr;
            d.HasVpn = !vpns.empty(); if (free(Tile::Vpn)) d.Vpn = now.Vpn;
            d.HasNight = night != Night::Unknown; if (free(Tile::Night)) d.Night = night == Night::On;
            d.Battery = battery; d.Plugged = power.ACLineStatus == 1; d.BatteryPercent = power.BatteryLifePercent;
            d.BatterySeconds = power.BatteryLifeTime == static_cast<DWORD>(-1) ? -1 : static_cast<int>(power.BatteryLifeTime);
        });
    }
    void PcSoon() { PostOnce(g_pcWorker, g_pcWait, ReadPc); }

    void SetRadio(bool wifi, bool on)
    {
        using namespace winrt::Windows::Devices::Radios;
        if (Radio::RequestAccessAsync().get() != RadioAccessStatus::Allowed) { Log(L"quick panel: Windows refused the radio switch"); return; }
        for (const auto& radio : Radio::GetRadiosAsync().get())
            if (radio.Kind() == (wifi ? RadioKind::WiFi : RadioKind::Bluetooth)) radio.SetStateAsync(on ? RadioState::On : RadioState::Off).get();
    }

    /// A click on a block: its new state is on screen already; this makes it so and reads back what it is.
    void SetTile(Tile tile, bool on)
    {
        g_changing[static_cast<int>(tile)]++;
        {
            std::lock_guard g(g_sharedLock); // the state on screen, until it is read back
            if (tile == Tile::Wifi) g_shared.Wifi = on; else if (tile == Tile::Bluetooth) g_shared.Bluetooth = on; else if (tile == Tile::Game) g_shared.Game = on;
            else if (tile == Tile::Mic) g_shared.Mic = on; else if (tile == Tile::Hdr) g_shared.Hdr = on; else if (tile == Tile::Vpn) g_shared.Vpn = on; else g_shared.Night = on;
        }
        if (tile == Tile::Mic)
        {
            g_soundWorker.Post([on] { if (g_mic.Volume) g_mic.Volume->SetMute(!on, &OwnChange); g_changing[static_cast<int>(Tile::Mic)]--; ReadSound(); });
            return;
        }
        const auto work = [tile, on]
        {
            try
            {
                if (tile == Tile::Wifi || tile == Tile::Bluetooth) SetRadio(tile == Tile::Wifi, on);
                else if (tile == Tile::Hdr) SetHdr(on);
                else if (tile == Tile::Vpn) SetVpn(on);
                else if (tile == Tile::Night) SetNight(on);
                else if (tile == Tile::Game && Quick(L"gamemode").On != on)
                {
                    QuickClick(L"gamemode");
                    for (int i = 0; i < 30 && Quick(L"gamemode").On != on; i++) Sleep(100); // KOS Engine switches it on its own thread
                }
            }
            catch (...) { Log(L"quick panel: a block's change failed"); }
            g_changing[static_cast<int>(tile)]--;
            PcSoon();
            if (tile == Tile::Bluetooth) { ReadRadios(); DevicesSoon(); } // the list is read only with the radio on
        };
        if (tile == Tile::Vpn) std::thread(work).detach(); // dialing takes as long as the server does: the other blocks don't wait
        else g_pcWorker.Post(work);
    }

    /// Before the first click: everything the panel shows, and the monitors.
    void PanelWarm()
    {
        SoundSoon(); PcSoon(); DevicesSoon(); FindScreensSoon();
        std::thread(MediaThread).detach();
    }
}
