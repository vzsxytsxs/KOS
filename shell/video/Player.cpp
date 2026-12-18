#include "Player.h"
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfmediaengine.h>
#include <mferror.h>
#include <wrl/client.h>
#include <atomic>
#include <utility>

using Microsoft::WRL::ComPtr;

namespace KosVideo
{
    namespace
    {
        /// The engine's events, turned into the few the window needs. The engine keeps this object alive as long as it may call it.
        class Listener final : public IMFMediaEngineNotify
        {
        public:
            explicit Listener(Player::Notify notify) : _notify(std::move(notify)) {}

            STDMETHODIMP QueryInterface(REFIID id, void** out) override
            {
                if (!out) return E_POINTER;
                if (id == __uuidof(IUnknown) || id == __uuidof(IMFMediaEngineNotify)) { *out = static_cast<IMFMediaEngineNotify*>(this); AddRef(); return S_OK; }
                *out = nullptr;
                return E_NOINTERFACE;
            }
            STDMETHODIMP_(ULONG) AddRef() override { return static_cast<ULONG>(++_references); }
            STDMETHODIMP_(ULONG) Release() override
            {
                const long left = --_references;
                if (left == 0) delete this;
                return static_cast<ULONG>(left);
            }
            STDMETHODIMP EventNotify(DWORD event, DWORD_PTR first, DWORD second) override
            {
                switch (event)
                {
                case MF_MEDIA_ENGINE_EVENT_LOADEDMETADATA: _notify(Player::Event::Ready, 0); break;
                case MF_MEDIA_ENGINE_EVENT_FIRSTFRAMEREADY: _notify(Player::Event::FirstFrame, 0); break;
                case MF_MEDIA_ENGINE_EVENT_ENDED: _notify(Player::Event::Ended, 0); break;
                // The second parameter is the HRESULT; the first, the engine's own error class, which is all there is when
                // the engine finds no reader for the file.
                case MF_MEDIA_ENGINE_EVENT_ERROR:
                    _notify(Player::Event::Failed, second ? static_cast<long>(second) : first == MF_MEDIA_ENGINE_ERR_SRC_NOT_SUPPORTED ? static_cast<long>(MF_E_UNSUPPORTED_BYTESTREAM_TYPE) : static_cast<long>(E_FAIL));
                    break;
                }
                return S_OK;
            }

        private:
            ~Listener() = default;
            std::atomic<long> _references{ 1 };
            Player::Notify _notify;
        };
    }

    bool Player::Open(const wchar_t* path, ID3D11Device* device, bool play, Notify notify, long& code)
    {
        Close();
        // A Windows without its media features (the N editions) has no Media Foundation: it says so, it does not fail to load it.
        if (!LoadLibraryExW(L"mfplat.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32)) { code = HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND); return false; }
        // Lite: without the sockets library. Nothing here opens a network address.
        HRESULT hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        _started = SUCCEEDED(hr);

        ComPtr<IMFByteStream> file;
        ComPtr<IMFAttributes> options;
        ComPtr<IMFMediaEngineClassFactory> factory;
        ComPtr<IMFMediaEngine> engine;
        ComPtr<Listener> listener;
        UINT token = 0;
        // The file first: a file that isn't there or can't be read says so with Windows' own error.
        if (SUCCEEDED(hr)) hr = MFCreateFile(MF_ACCESSMODE_READ, MF_OPENMODE_FAIL_IF_NOT_EXIST, MF_FILEFLAGS_NONE, path, &file);
        if (SUCCEEDED(hr)) hr = MFCreateDXGIDeviceManager(&token, &_manager);
        if (SUCCEEDED(hr)) hr = _manager->ResetDevice(device, token);
        if (SUCCEEDED(hr)) hr = MFCreateAttributes(&options, 3);
        if (SUCCEEDED(hr))
        {
            listener.Attach(new Listener(std::move(notify)));
            options->SetUnknown(MF_MEDIA_ENGINE_DXGI_MANAGER, _manager);
            options->SetUnknown(MF_MEDIA_ENGINE_CALLBACK, listener.Get());
            options->SetUINT32(MF_MEDIA_ENGINE_VIDEO_OUTPUT_FORMAT, DXGI_FORMAT_B8G8R8A8_UNORM);
            hr = CoCreateInstance(CLSID_MFMediaEngineClassFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory));
        }
        if (SUCCEEDED(hr)) hr = factory->CreateInstance(0, options.Get(), &engine);
        if (SUCCEEDED(hr)) hr = engine->QueryInterface(IID_PPV_ARGS(&_engine));
        if (SUCCEEDED(hr))
        {
            _engine->SetAutoPlay(play);
            // The name only tells the engine which reader to try first (by its extension); the bytes come from the open file.
            const BSTR name = SysAllocString(path);
            hr = name ? _engine->SetSourceFromByteStream(file.Get(), name) : E_OUTOFMEMORY;
            SysFreeString(name);
        }
        if (FAILED(hr)) Close();
        code = hr;
        return SUCCEEDED(hr);
    }

    void Player::Close()
    {
        if (_engine)
        {
            // After this the engine draws nothing and holds no file.
            _engine->Shutdown();
            _engine->Release();
            _engine = nullptr;
        }
        if (_manager) { _manager->Release(); _manager = nullptr; }
        if (_started) { MFShutdown(); _started = false; }
    }

    void Player::Play() { if (_engine) _engine->Play(); }
    void Player::Pause() { if (_engine) _engine->Pause(); }
    bool Player::Paused() const { return !_engine || _engine->IsPaused(); }
    bool Player::Ended() const { return _engine && _engine->IsEnded(); }

    double Player::Length() const
    {
        const double length = _engine ? _engine->GetDuration() : 0;
        // Not a number until the file is read; infinite for a stream without an end.
        return length > 0 && length < 1e9 ? length : 0;
    }
    double Player::Time() const { return _engine ? _engine->GetCurrentTime() : 0; }

    void Player::Seek(double seconds, bool exact)
    {
        if (_engine) _engine->SetCurrentTimeEx(seconds, exact ? MF_MEDIA_ENGINE_SEEK_MODE_NORMAL : MF_MEDIA_ENGINE_SEEK_MODE_APPROXIMATE);
    }
    void Player::Step(bool forward)
    {
        if (!_engine) return;
        _engine->Pause();
        _engine->FrameStep(forward);
    }
    void Player::Volume(double volume) { if (_engine) _engine->SetVolume(volume < 0 ? 0 : volume > 1 ? 1 : volume); }
    void Player::Mute(bool mute) { if (_engine) _engine->SetMuted(mute); }
    bool Player::HasVideo() const { return _engine && _engine->HasVideo(); }
    bool Player::HasSound() const { return _engine && _engine->HasAudio(); }

    bool Player::Size(unsigned& width, unsigned& height) const
    {
        DWORD w = 0, h = 0;
        if (!_engine || FAILED(_engine->GetNativeVideoSize(&w, &h)) || !w || !h) return false;
        width = w;
        height = h;
        return true;
    }

    bool Player::NewFrame()
    {
        LONGLONG time = 0;
        return _engine && _engine->OnVideoStreamTick(&time) == S_OK;
    }

    bool Player::Draw(ID3D11Texture2D* target, const RECT& where)
    {
        if (!_engine || where.right <= where.left || where.bottom <= where.top) return false;
        const MFVideoNormalizedRect whole{ 0, 0, 1, 1 };
        const MFARGB black{ 0, 0, 0, 255 };
        return SUCCEEDED(_engine->TransferVideoFrame(target, &whole, &where, &black));
    }

    SavedVolume ReadVolume(const wchar_t* key)
    {
        SavedVolume saved;
        DWORD value = 0, size = sizeof value;
        if (RegGetValueW(HKEY_CURRENT_USER, key, L"VideoVolume", RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value <= 100)
            saved.Volume = value / 100.0;
        size = sizeof value;
        saved.Muted = RegGetValueW(HKEY_CURRENT_USER, key, L"VideoMuted", RRF_RT_REG_DWORD, nullptr, &value, &size) == ERROR_SUCCESS && value == 1;
        return saved;
    }

    bool SaveVolume(const SavedVolume& saved, const wchar_t* key)
    {
        const double volume = saved.Volume > 1 ? 1 : saved.Volume > 0 ? saved.Volume : 0; // a NaN fails both: it is saved as 0
        const DWORD percent = static_cast<DWORD>(volume * 100 + 0.5), muted = saved.Muted ? 1 : 0;
        return RegSetKeyValueW(HKEY_CURRENT_USER, key, L"VideoVolume", REG_DWORD, &percent, sizeof percent) == ERROR_SUCCESS &&
               RegSetKeyValueW(HKEY_CURRENT_USER, key, L"VideoMuted", REG_DWORD, &muted, sizeof muted) == ERROR_SUCCESS;
    }
}

#ifdef KOS_VIDEO_EXPORTS
int KosVideoReadVolume(const wchar_t* key, int* muted)
{
    if (!key || !*key) return -1;
    const auto saved = KosVideo::ReadVolume(key);
    if (muted) *muted = saved.Muted ? 1 : 0;
    return static_cast<int>(saved.Volume * 100 + 0.5);
}

int KosVideoSaveVolume(const wchar_t* key, double volume, int muted)
{
    return key && *key && KosVideo::SaveVolume({ volume, muted != 0 }, key) ? 1 : 0;
}
#endif
