// KOS Replay: the instant replay of KOS Engine, in a process of its own that the engine starts only while the replay is on (off: this
// process doesn't exist). Nothing is injected into a game: the picture comes from Windows' capture API (Windows.Graphics.Capture,
// the monitor or one window), stays on the GPU (a GPU video processor scales it and turns it into NV12) and goes to the GPU's own
// hardware encoder through Media Foundation (NVIDIA, AMD or Intel; never a CPU encoder: without a hardware one the replay is
// unavailable and says why). The encoded frames wait in a ring in memory; "save" writes the last N seconds to an MP4. The sound
// (Windows' audio engine: the whole output, or only chosen programs, and a microphone) is kept as PCM and encoded to AAC by
// Windows' AAC encoder only when a clip is saved. No network: this program opens no socket and makes no network call.
// Talks to the engine through two named pipes the engine made (their names on the command line): commands in, one line each
// ("save", "save <an automatic clip's label>", "stats", "quit"); replies out ("ready ...", "saved ...", "error ...", "unavailable ...", "ended ...").
// "KosReplay.exe --probe" prints the hardware encoders, the microphones and the programs playing sound, for KOS Governor's settings.
#define NOMINMAX
#include <unknwn.h>
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mftransform.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <strmif.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <audioclientactivationparams.h>
#include <audiopolicy.h>
#include <functiondiscoverykeys_devpkey.h>
#include <propvarutil.h>
#include <tlhelp32.h>
#include <shlobj.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <initguid.h>
#include <codecapi.h>
#include <atomic>
#include <condition_variable>
#include <map>
#include <mutex>
#include <set>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>
#include "ReplayCore.h"

using namespace KosReplay;
using winrt::com_ptr;
namespace wgc = winrt::Windows::Graphics::Capture;
namespace wd3d = winrt::Windows::Graphics::DirectX::Direct3D11;

namespace
{
    /// A failure with the short code the engine shows ("no-encoder", "capture", ...) and the details for its log.
    struct Failure : std::runtime_error
    {
        std::string Code;
        Failure(const char* code, const std::string& what) : std::runtime_error(what), Code(code) {}
    };

    std::string Utf8(const std::wstring& w)
    {
        if (w.empty()) return {};
        const int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), nullptr, 0, nullptr, nullptr);
        std::string s(static_cast<size_t>(n), '\0');
        WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), s.data(), n, nullptr, nullptr);
        return s;
    }

    std::wstring Wide(const std::string& s)
    {
        if (s.empty()) return {};
        const int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), nullptr, 0);
        std::wstring w(static_cast<size_t>(n), L'\0');
        MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), w.data(), n);
        return w;
    }

    std::string Hex(HRESULT hr) { char b[16]; sprintf_s(b, "0x%08X", static_cast<unsigned>(hr)); return b; }

    void Check(HRESULT hr, const char* code, const char* what) { if (FAILED(hr)) throw Failure(code, std::string(what) + " failed: " + Hex(hr)); }

    // ---------- the engine's pipes ----------
    HANDLE g_in = INVALID_HANDLE_VALUE, g_out = INVALID_HANDLE_VALUE;
    std::mutex g_sendLock;
    std::atomic<bool> g_quit{ false };
    bool g_probe = false;

    void Send(const std::string& line)
    {
        std::lock_guard lock(g_sendLock);
        const auto text = line + "\n";
        const HANDLE h = g_out != INVALID_HANDLE_VALUE || !g_probe ? g_out : GetStdHandle(STD_OUTPUT_HANDLE); // the probe: its pipe, or stdout by hand
        DWORD written = 0;
        if (h != INVALID_HANDLE_VALUE && h) WriteFile(h, text.data(), static_cast<DWORD>(text.size()), &written, nullptr);
    }

    HANDLE OpenPipe(const std::wstring& name, DWORD access)
    {
        const auto path = L"\\\\.\\pipe\\" + name;
        for (int i = 0; i < 50; i++)
        {
            const HANDLE h = CreateFileW(path.c_str(), access, 0, nullptr, OPEN_EXISTING, 0, nullptr);
            if (h != INVALID_HANDLE_VALUE) return h;
            if (GetLastError() != ERROR_PIPE_BUSY && GetLastError() != ERROR_FILE_NOT_FOUND) break;
            Sleep(100);
        }
        throw Failure("pipe", "the engine's pipe can't be opened");
    }

    // ---------- clock: the performance counter, 100 ns since the start ----------
    int64_t g_qpcStart = 0, g_qpcFrequency = 1, g_startHns = 0;

    int64_t Now()
    {
        LARGE_INTEGER c;
        QueryPerformanceCounter(&c);
        return HnsSince(c.QuadPart, g_qpcStart, g_qpcFrequency);
    }

    Options g_options;

    // ---------- Direct3D 11 on the adapter that shows the captured monitor ----------
    com_ptr<ID3D11Device> g_device;
    com_ptr<ID3D11DeviceContext> g_context;
    com_ptr<ID3D11VideoDevice> g_videoDevice;
    com_ptr<ID3D11VideoContext> g_videoContext;
    com_ptr<IMFDXGIDeviceManager> g_manager;
    LUID g_luid{};

    com_ptr<IDXGIAdapter1> AdapterFor(HMONITOR monitor)
    {
        com_ptr<IDXGIFactory1> factory;
        Check(CreateDXGIFactory1(IID_PPV_ARGS(factory.put())), "gpu", "CreateDXGIFactory1");
        com_ptr<IDXGIAdapter1> first;
        for (UINT a = 0;; a++)
        {
            com_ptr<IDXGIAdapter1> adapter;
            if (factory->EnumAdapters1(a, adapter.put()) == DXGI_ERROR_NOT_FOUND) break;
            if (!first) first = adapter;
            for (UINT o = 0;; o++)
            {
                com_ptr<IDXGIOutput> output;
                if (adapter->EnumOutputs(o, output.put()) == DXGI_ERROR_NOT_FOUND) break;
                DXGI_OUTPUT_DESC d{};
                if (SUCCEEDED(output->GetDesc(&d)) && d.Monitor == monitor) return adapter;
            }
        }
        if (!first) throw Failure("gpu", "no GPU");
        return first;
    }

    void CreateDevice(HMONITOR monitor)
    {
        const auto adapter = AdapterFor(monitor);
        DXGI_ADAPTER_DESC1 desc{};
        adapter->GetDesc1(&desc);
        g_luid = desc.AdapterLuid;
        const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
        Check(D3D11CreateDevice(adapter.get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT,
            levels, 2, D3D11_SDK_VERSION, g_device.put(), nullptr, g_context.put()), "gpu", "D3D11CreateDevice");
        // The capture thread, the pacing loop and the encoder use the one device: Direct3D serializes them.
        g_device.as<ID3D10Multithread>()->SetMultithreadProtected(TRUE);
        g_videoDevice = g_device.as<ID3D11VideoDevice>();
        g_videoContext = g_context.as<ID3D11VideoContext>();
        UINT token = 0;
        Check(MFCreateDXGIDeviceManager(&token, g_manager.put()), "gpu", "MFCreateDXGIDeviceManager");
        Check(g_manager->ResetDevice(g_device.get(), token), "gpu", "ResetDevice");
    }

    // ---------- the hardware encoders on that adapter ----------
    struct EncoderChoice { Codec Kind; std::wstring Name; com_ptr<IMFActivate> Activate; };

    GUID Subtype(Codec c) { return c == Codec::H264 ? MFVideoFormat_H264 : c == Codec::Hevc ? MFVideoFormat_HEVC : MFVideoFormat_AV1; }

    std::vector<EncoderChoice> FindEncoders(const LUID& luid)
    {
        std::vector<EncoderChoice> found;
        for (auto kind : { Codec::H264, Codec::Hevc, Codec::Av1 })
        {
            MFT_REGISTER_TYPE_INFO in{ MFMediaType_Video, MFVideoFormat_NV12 }, out{ MFMediaType_Video, Subtype(kind) };
            IMFActivate** list = nullptr;
            UINT32 count = 0;
            // Hardware only: Windows' own software encoder is never a candidate.
            if (FAILED(MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SORTANDFILTER, &in, &out, &list, &count))) continue;
            for (UINT32 i = 0; i < count; i++)
            {
                com_ptr<IMFActivate> a;
                a.attach(list[i]);
                LUID l{};
                const bool sameGpu = FAILED(a->GetBlob(MFT_ENUM_ADAPTER_LUID, reinterpret_cast<UINT8*>(&l), sizeof l, nullptr))
                    || (l.LowPart == luid.LowPart && l.HighPart == luid.HighPart);
                if (!sameGpu) continue;
                wchar_t* name = nullptr;
                UINT32 length = 0;
                std::wstring n = SUCCEEDED(a->GetAllocatedString(MFT_FRIENDLY_NAME_Attribute, &name, &length)) ? name : L"hardware encoder";
                CoTaskMemFree(name);
                if (found.empty() || found.back().Kind != kind) found.push_back({ kind, n, a });
            }
            CoTaskMemFree(list);
        }
        return found;
    }

    // ---------- the encoder (an asynchronous hardware transform) ----------
    com_ptr<IMFTransform> g_encoder;
    com_ptr<IMFMediaEventGenerator> g_events;
    std::mutex g_encoderLock;
    DWORD g_inId = 0, g_outId = 0;
    std::atomic<int> g_needInput{ 0 };
    com_ptr<IMFMediaType> g_outputType;
    UINT32 g_width = 0, g_height = 0;
    std::wstring g_encoderName;

    std::mutex g_ringLock;
    VideoRing* g_ring = nullptr;
    std::atomic<int64_t> g_encoded{ 0 }, g_dropped{ 0 }, g_captured{ 0 };

    void SetCodecValue(ICodecAPI* api, const GUID& what, UINT32 value)
    {
        VARIANT v{};
        v.vt = VT_UI4;
        v.ulVal = value;
        api->SetValue(&what, &v); // a value this encoder doesn't take keeps its own default
    }

    void CreateEncoder(const EncoderChoice& choice)
    {
        Check(choice.Activate->ActivateObject(IID_PPV_ARGS(g_encoder.put())), "encoder", "activating the encoder");
        g_encoderName = choice.Name;
        com_ptr<IMFAttributes> attributes;
        Check(g_encoder->GetAttributes(attributes.put()), "encoder", "GetAttributes");
        Check(attributes->SetUINT32(MF_TRANSFORM_ASYNC_UNLOCK, TRUE), "encoder", "unlocking the encoder");
        Check(g_encoder->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER, reinterpret_cast<ULONG_PTR>(g_manager.get())), "encoder", "giving the encoder the GPU");
        if (g_encoder->GetStreamIDs(1, &g_inId, 1, &g_outId) == E_NOTIMPL) g_inId = g_outId = 0;

        if (auto api = g_encoder.try_as<ICodecAPI>())
        {
            SetCodecValue(api.get(), CODECAPI_AVEncCommonRateControlMode, eAVEncCommonRateControlMode_CBR);
            SetCodecValue(api.get(), CODECAPI_AVEncCommonMeanBitRate, static_cast<UINT32>(g_options.Kbps) * 1000);
            // One key frame a second: a clip starts at most a second before the asked length; no B-frames (times stay in order).
            SetCodecValue(api.get(), CODECAPI_AVEncMPVGOPSize, static_cast<UINT32>(g_options.Fps));
            SetCodecValue(api.get(), CODECAPI_AVEncMPVDefaultBPictureCount, 0);
            SetCodecValue(api.get(), CODECAPI_AVLowLatencyMode, 1);
        }

        com_ptr<IMFMediaType> out;
        Check(MFCreateMediaType(out.put()), "encoder", "MFCreateMediaType");
        out->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
        out->SetGUID(MF_MT_SUBTYPE, Subtype(g_options.Video));
        out->SetUINT32(MF_MT_AVG_BITRATE, static_cast<UINT32>(g_options.Kbps) * 1000);
        MFSetAttributeSize(out.get(), MF_MT_FRAME_SIZE, g_width, g_height);
        MFSetAttributeRatio(out.get(), MF_MT_FRAME_RATE, static_cast<UINT32>(g_options.Fps), 1);
        MFSetAttributeRatio(out.get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
        out->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
        if (g_options.Video == Codec::H264) out->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_High);
        if (g_options.Video == Codec::Hevc) out->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH265VProfile_Main_420_8);
        out->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709);
        out->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235);
        out->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709);
        out->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709);
        Check(g_encoder->SetOutputType(g_outId, out.get(), 0), "encoder", "the encoder's output type");

        com_ptr<IMFMediaType> in;
        Check(MFCreateMediaType(in.put()), "encoder", "MFCreateMediaType");
        in->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
        in->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
        MFSetAttributeSize(in.get(), MF_MT_FRAME_SIZE, g_width, g_height);
        MFSetAttributeRatio(in.get(), MF_MT_FRAME_RATE, static_cast<UINT32>(g_options.Fps), 1);
        MFSetAttributeRatio(in.get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
        in->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
        Check(g_encoder->SetInputType(g_inId, in.get(), 0), "encoder", "the encoder's input type");
        Check(g_encoder->GetOutputCurrentType(g_outId, g_outputType.put()), "encoder", "GetOutputCurrentType");
        g_events = g_encoder.as<IMFMediaEventGenerator>();
        Check(g_encoder->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0), "encoder", "starting the encoder");
        Check(g_encoder->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0), "encoder", "starting the stream");
    }

    void TakeOutput()
    {
        MFT_OUTPUT_DATA_BUFFER out{};
        out.dwStreamID = g_outId;
        DWORD status = 0;
        HRESULT hr;
        {
            std::lock_guard lock(g_encoderLock);
            hr = g_encoder->ProcessOutput(0, 1, &out, &status);
            if (hr == MF_E_TRANSFORM_STREAM_CHANGE)
            {
                com_ptr<IMFMediaType> type;
                if (SUCCEEDED(g_encoder->GetOutputAvailableType(g_outId, 0, type.put())) && SUCCEEDED(g_encoder->SetOutputType(g_outId, type.get(), 0)))
                    g_encoder->GetOutputCurrentType(g_outId, g_outputType.put());
                return;
            }
        }
        if (out.pEvents) out.pEvents->Release();
        com_ptr<IMFSample> sample;
        sample.attach(out.pSample);
        if (FAILED(hr) || !sample) return;
        com_ptr<IMFMediaBuffer> buffer;
        if (FAILED(sample->ConvertToContiguousBuffer(buffer.put()))) return;
        BYTE* data = nullptr;
        DWORD length = 0;
        if (FAILED(buffer->Lock(&data, nullptr, &length))) return;
        auto frame = std::make_shared<Frame>();
        frame->Data.assign(data, data + length);
        buffer->Unlock();
        LONGLONG time = 0, duration = 0;
        sample->GetSampleTime(&time);
        sample->GetSampleDuration(&duration);
        frame->Pts = time;
        frame->Duration = duration > 0 ? duration : Hns / g_options.Fps;
        frame->Key = MFGetAttributeUINT32(sample.get(), MFSampleExtension_CleanPoint, FALSE) != 0;
        std::lock_guard lock(g_ringLock);
        g_ring->Push(std::move(frame));
        g_encoded++;
    }

    void EncoderEvents()
    {
        while (!g_quit)
        {
            com_ptr<IMFMediaEvent> e;
            if (FAILED(g_events->GetEvent(0, e.put()))) { if (!g_quit) Send("ended encoder\tThe encoder stopped."); g_quit = true; return; }
            MediaEventType type = MEUnknown;
            e->GetType(&type);
            if (type == METransformNeedInput) g_needInput++;
            else if (type == METransformHaveOutput) TakeOutput();
        }
    }

    // ---------- the picture: Windows' capture, the latest frame kept on the GPU ----------
    std::mutex g_frameLock;
    com_ptr<ID3D11Texture2D> g_latest;
    UINT g_latestWidth = 0, g_latestHeight = 0, g_contentWidth = 0, g_contentHeight = 0;
    bool g_latestChanged = false;
    wgc::GraphicsCaptureItem g_item{ nullptr };
    wgc::Direct3D11CaptureFramePool g_pool{ nullptr };
    wgc::GraphicsCaptureSession g_session{ nullptr };
    wd3d::IDirect3DDevice g_winrtDevice{ nullptr };

    void OnFrame(const wgc::Direct3D11CaptureFramePool& pool)
    {
        auto frame = pool.TryGetNextFrame();
        if (!frame) return;
        const auto content = frame.ContentSize();
        com_ptr<ID3D11Texture2D> texture;
        auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        if (FAILED(access->GetInterface(IID_PPV_ARGS(texture.put())))) return;
        D3D11_TEXTURE2D_DESC d{};
        texture->GetDesc(&d);
        bool resize = false;
        {
            std::lock_guard lock(g_frameLock);
            if (!g_latest || d.Width != g_latestWidth || d.Height != g_latestHeight)
            {
                D3D11_TEXTURE2D_DESC copy = d;
                copy.Usage = D3D11_USAGE_DEFAULT;
                copy.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET;
                copy.CPUAccessFlags = 0;
                copy.MiscFlags = 0;
                g_latest = nullptr;
                if (FAILED(g_device->CreateTexture2D(&copy, nullptr, g_latest.put()))) return;
                g_latestWidth = d.Width;
                g_latestHeight = d.Height;
                g_latestChanged = true;
            }
            g_context->CopyResource(g_latest.get(), texture.get());
            g_contentWidth = std::min<UINT>(static_cast<UINT>(content.Width), d.Width);
            g_contentHeight = std::min<UINT>(static_cast<UINT>(content.Height), d.Height);
            resize = static_cast<UINT>(content.Width) != d.Width || static_cast<UINT>(content.Height) != d.Height;
        }
        g_captured++;
        frame.Close();
        if (resize && content.Width > 0 && content.Height > 0)
            pool.Recreate(g_winrtDevice, winrt::Windows::Graphics::DirectX::DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, content);
    }

    void StartCapture(HMONITOR monitor, HWND window)
    {
        auto interop = winrt::get_activation_factory<wgc::GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        if (window) Check(interop->CreateForWindow(window, winrt::guid_of<wgc::GraphicsCaptureItem>(), winrt::put_abi(g_item)), "capture", "capturing the window");
        else Check(interop->CreateForMonitor(monitor, winrt::guid_of<wgc::GraphicsCaptureItem>(), winrt::put_abi(g_item)), "capture", "capturing the monitor");
        winrt::com_ptr<::IInspectable> inspectable;
        Check(CreateDirect3D11DeviceFromDXGIDevice(g_device.as<IDXGIDevice>().get(), inspectable.put()), "capture", "CreateDirect3D11DeviceFromDXGIDevice");
        g_winrtDevice = inspectable.as<wd3d::IDirect3DDevice>();
        g_pool = wgc::Direct3D11CaptureFramePool::CreateFreeThreaded(g_winrtDevice, winrt::Windows::Graphics::DirectX::DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, g_item.Size());
        g_session = g_pool.CreateCaptureSession(g_item);
        try { g_session.IsBorderRequired(false); } catch (...) {} // a Windows without the switch shows its yellow border
        try { g_session.MinUpdateInterval(winrt::Windows::Foundation::TimeSpan{ Hns / g_options.Fps }); } catch (...) {} // Windows 11 24H2+: no more frames than recorded
        g_pool.FrameArrived([](const wgc::Direct3D11CaptureFramePool& pool, const auto&) { OnFrame(pool); });
        g_item.Closed([](const auto&, const auto&) { if (!g_quit.exchange(true)) Send("ended target-closed\tThe captured window closed."); });
        g_session.StartCapture();
    }

    // ---------- GPU scaling and colour conversion into NV12, then to the encoder ----------
    com_ptr<ID3D11VideoProcessorEnumerator> g_vpEnum;
    com_ptr<ID3D11VideoProcessor> g_vp;
    com_ptr<ID3D11VideoProcessorInputView> g_inputView;
    struct Slot { com_ptr<ID3D11Texture2D> Texture; com_ptr<ID3D11VideoProcessorOutputView> View; com_ptr<IMFSample> Sample; };
    std::vector<Slot> g_slots;

    void CreateProcessor(UINT inWidth, UINT inHeight)
    {
        D3D11_VIDEO_PROCESSOR_CONTENT_DESC c{};
        c.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
        c.InputFrameRate = { static_cast<UINT>(g_options.Fps), 1 };
        c.InputWidth = inWidth;
        c.InputHeight = inHeight;
        c.OutputFrameRate = { static_cast<UINT>(g_options.Fps), 1 };
        c.OutputWidth = g_width;
        c.OutputHeight = g_height;
        c.Usage = D3D11_VIDEO_USAGE_OPTIMAL_SPEED;
        g_vpEnum = nullptr;
        g_vp = nullptr;
        Check(g_videoDevice->CreateVideoProcessorEnumerator(&c, g_vpEnum.put()), "gpu", "CreateVideoProcessorEnumerator");
        Check(g_videoDevice->CreateVideoProcessor(g_vpEnum.get(), 0, g_vp.put()), "gpu", "CreateVideoProcessor");
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE input{};
        input.RGB_Range = 0; // full range RGB from the desktop
        g_videoContext->VideoProcessorSetStreamColorSpace(g_vp.get(), 0, &input);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE output{};
        output.YCbCr_Matrix = 1; // BT.709
        output.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235;
        g_videoContext->VideoProcessorSetOutputColorSpace(g_vp.get(), &output);
        g_videoContext->VideoProcessorSetStreamFrameFormat(g_vp.get(), 0, D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
        g_videoContext->VideoProcessorSetStreamAutoProcessingMode(g_vp.get(), 0, FALSE);
        D3D11_VIDEO_COLOR black{};
        black.YCbCr = { 16.0f / 255, 128.0f / 255, 128.0f / 255, 1.0f };
        g_videoContext->VideoProcessorSetOutputBackgroundColor(g_vp.get(), TRUE, &black);
        for (auto& s : g_slots)
        {
            s.View = nullptr;
            D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC v{ D3D11_VPOV_DIMENSION_TEXTURE2D };
            Check(g_videoDevice->CreateVideoProcessorOutputView(s.Texture.get(), g_vpEnum.get(), &v, s.View.put()), "gpu", "CreateVideoProcessorOutputView");
        }
    }

    void CreateSlots()
    {
        g_slots.resize(6);
        for (auto& s : g_slots)
        {
            D3D11_TEXTURE2D_DESC d{};
            d.Width = g_width;
            d.Height = g_height;
            d.MipLevels = 1;
            d.ArraySize = 1;
            d.Format = DXGI_FORMAT_NV12;
            d.SampleDesc.Count = 1;
            d.Usage = D3D11_USAGE_DEFAULT;
            d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_VIDEO_ENCODER;
            if (FAILED(g_device->CreateTexture2D(&d, nullptr, s.Texture.put())))
            {
                d.BindFlags = D3D11_BIND_RENDER_TARGET;
                Check(g_device->CreateTexture2D(&d, nullptr, s.Texture.put()), "gpu", "creating the NV12 frames");
            }
            com_ptr<IMFMediaBuffer> buffer;
            Check(MFCreateDXGISurfaceBuffer(__uuidof(ID3D11Texture2D), s.Texture.get(), 0, FALSE, buffer.put()), "gpu", "MFCreateDXGISurfaceBuffer");
            DWORD length = 0;
            if (auto b2 = buffer.try_as<IMF2DBuffer>()) b2->GetContiguousLength(&length);
            buffer->SetCurrentLength(length);
            Check(MFCreateSample(s.Sample.put()), "gpu", "MFCreateSample");
            s.Sample->AddBuffer(buffer.get());
        }
    }

    /// A slot whose sample only this program holds (the encoder released it): its texture may be written again.
    Slot* FreeSlot()
    {
        for (auto& s : g_slots)
        {
            s.Sample->AddRef();
            if (s.Sample->Release() == 1) return &s;
        }
        return nullptr;
    }

    void EncodeFrame(int64_t time)
    {
        if (g_needInput <= 0) { g_dropped++; return; } // the encoder is still busy: this frame is skipped, the clip stays in time
        Slot* slot = FreeSlot();
        if (!slot) { g_dropped++; return; }
        {
            std::lock_guard lock(g_frameLock);
            if (!g_latest) return; // nothing captured yet
            if (g_latestChanged || !g_vp)
            {
                CreateProcessor(g_latestWidth, g_latestHeight);
                g_inputView = nullptr;
                D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC v{};
                v.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
                Check(g_videoDevice->CreateVideoProcessorInputView(g_latest.get(), g_vpEnum.get(), &v, g_inputView.put()), "gpu", "CreateVideoProcessorInputView");
                g_latestChanged = false;
            }
            // The content keeps its shape inside the output (a window that changed size gets black bars).
            const auto cw = std::max<UINT>(g_contentWidth, 1), ch = std::max<UINT>(g_contentHeight, 1);
            UINT w = g_width, h = static_cast<UINT>(static_cast<uint64_t>(g_width) * ch / cw);
            if (h > g_height) { h = g_height; w = static_cast<UINT>(static_cast<uint64_t>(g_height) * cw / ch); }
            const RECT source{ 0, 0, static_cast<LONG>(cw), static_cast<LONG>(ch) };
            const RECT target{ static_cast<LONG>((g_width - w) / 2), static_cast<LONG>((g_height - h) / 2), static_cast<LONG>((g_width - w) / 2 + w), static_cast<LONG>((g_height - h) / 2 + h) };
            g_videoContext->VideoProcessorSetStreamSourceRect(g_vp.get(), 0, TRUE, &source);
            g_videoContext->VideoProcessorSetStreamDestRect(g_vp.get(), 0, TRUE, &target);
            g_videoContext->VideoProcessorSetOutputTargetRect(g_vp.get(), TRUE, nullptr);
            D3D11_VIDEO_PROCESSOR_STREAM stream{};
            stream.Enable = TRUE;
            stream.pInputSurface = g_inputView.get();
            Check(g_videoContext->VideoProcessorBlt(g_vp.get(), slot->View.get(), 0, 1, &stream), "gpu", "VideoProcessorBlt");
        }
        slot->Sample->SetSampleTime(time);
        slot->Sample->SetSampleDuration(Hns / g_options.Fps);
        std::lock_guard lock(g_encoderLock);
        g_needInput--;
        Check(g_encoder->ProcessInput(g_inId, slot->Sample.get(), 0), "encoder", "ProcessInput");
    }

    // ---------- sound: Windows' audio engine converts every source to 48 kHz float stereo ----------
    struct Source
    {
        com_ptr<IAudioClient> Client;
        com_ptr<IAudioCaptureClient> Capture;
        bool Mic = false;
        DWORD Pid = 0;
        int64_t Next = -1;
        std::vector<float> Pending;
        int64_t PendingStart = 0;
        std::wstring Device; // for the output loopback: reopened when the default output changes
    };
    std::vector<std::unique_ptr<Source>> g_sources;
    std::mutex g_audioLock;
    std::vector<std::unique_ptr<AudioRing>> g_tracks;
    int64_t g_committed = 0;
    bool g_micOn = false;
    constexpr int64_t LatencyFrames = SampleRate / 5; // 200 ms: what the sources may be late by
    constexpr int64_t Tolerance = SampleRate / 50;    // 20 ms of jitter is just followed

    WAVEFORMATEX* Format()
    {
        static WAVEFORMATEXTENSIBLE f{};
        f.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE;
        f.Format.nChannels = Channels;
        f.Format.nSamplesPerSec = static_cast<DWORD>(SampleRate);
        f.Format.wBitsPerSample = 32;
        f.Format.nBlockAlign = Channels * 4;
        f.Format.nAvgBytesPerSec = f.Format.nSamplesPerSec * f.Format.nBlockAlign;
        f.Format.cbSize = sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX);
        f.Samples.wValidBitsPerSample = 32;
        f.dwChannelMask = SPEAKER_FRONT_LEFT | SPEAKER_FRONT_RIGHT;
        f.SubFormat = KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
        return &f.Format;
    }

    std::unique_ptr<Source> OpenDevice(IMMDevice* device, bool loopback, bool mic)
    {
        auto s = std::make_unique<Source>();
        s->Mic = mic;
        Check(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, s->Client.put_void()), "audio", "opening the sound device");
        const DWORD flags = (loopback ? AUDCLNT_STREAMFLAGS_LOOPBACK : 0) | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
        Check(s->Client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, Hns, 0, Format(), nullptr), "audio", "starting the sound capture");
        Check(s->Client->GetService(IID_PPV_ARGS(s->Capture.put())), "audio", "GetService");
        Check(s->Client->Start(), "audio", "starting the sound capture");
        return s;
    }

    struct Activation : winrt::implements<Activation, IActivateAudioInterfaceCompletionHandler>
    {
        HANDLE Done = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        ~Activation() { CloseHandle(Done); }
        HRESULT __stdcall ActivateCompleted(IActivateAudioInterfaceAsyncOperation*) override { SetEvent(Done); return S_OK; }
    };

    /// Only this program's sound (and the programs it started): Windows' per-process loopback.
    std::unique_ptr<Source> OpenProcess(DWORD pid)
    {
        AUDIOCLIENT_ACTIVATION_PARAMS p{};
        p.ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK;
        p.ProcessLoopbackParams.TargetProcessId = pid;
        p.ProcessLoopbackParams.ProcessLoopbackMode = PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE;
        PROPVARIANT v{};
        v.vt = VT_BLOB;
        v.blob.cbSize = sizeof p;
        v.blob.pBlobData = reinterpret_cast<BYTE*>(&p);
        auto handler = winrt::make_self<Activation>();
        com_ptr<IActivateAudioInterfaceAsyncOperation> op;
        Check(ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, __uuidof(IAudioClient), &v, handler.get(), op.put()), "audio", "a program's sound");
        if (WaitForSingleObject(handler->Done, 5000) != WAIT_OBJECT_0) throw Failure("audio", "a program's sound didn't open");
        HRESULT result = E_FAIL;
        com_ptr<::IUnknown> unknown;
        Check(op->GetActivateResult(&result, unknown.put()), "audio", "a program's sound");
        Check(result, "audio", "a program's sound");
        auto s = std::make_unique<Source>();
        s->Pid = pid;
        s->Client = unknown.as<IAudioClient>();
        Check(s->Client->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM, Hns, 0, Format(), nullptr), "audio", "a program's sound");
        Check(s->Client->GetService(IID_PPV_ARGS(s->Capture.put())), "audio", "GetService");
        Check(s->Client->Start(), "audio", "a program's sound");
        return s;
    }

    com_ptr<IMMDeviceEnumerator> Devices()
    {
        com_ptr<IMMDeviceEnumerator> e;
        Check(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(e.put())), "audio", "the sound devices");
        return e;
    }

    std::unique_ptr<Source> OpenOutput()
    {
        com_ptr<IMMDevice> device;
        Check(Devices()->GetDefaultAudioEndpoint(eRender, eConsole, device.put()), "audio", "the default output");
        auto s = OpenDevice(device.get(), true, false);
        LPWSTR id = nullptr;
        if (SUCCEEDED(device->GetId(&id))) { s->Device = id; CoTaskMemFree(id); }
        return s;
    }

    std::unique_ptr<Source> OpenMic()
    {
        com_ptr<IMMDevice> device;
        if (g_options.Mic == L"default") Check(Devices()->GetDefaultAudioEndpoint(eCapture, eConsole, device.put()), "audio", "the default microphone");
        else Check(Devices()->GetDevice(g_options.Mic.c_str(), device.put()), "audio", "the chosen microphone");
        return OpenDevice(device.get(), false, true);
    }

    std::wstring Lower(std::wstring s) { for (auto& c : s) c = static_cast<wchar_t>(towlower(c)); return s; }

    /// The running programs with a chosen name (not one started by another of them: its tree is already captured).
    std::set<DWORD> ChosenPids()
    {
        std::set<std::wstring> names;
        for (auto& a : g_options.Apps) names.insert(Lower(a));
        std::map<DWORD, DWORD> parent;
        std::set<DWORD> pids;
        const HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == INVALID_HANDLE_VALUE) return pids;
        PROCESSENTRY32W e{ sizeof e };
        for (BOOL ok = Process32FirstW(snap, &e); ok; ok = Process32NextW(snap, &e))
            if (names.count(Lower(e.szExeFile))) { pids.insert(e.th32ProcessID); parent[e.th32ProcessID] = e.th32ParentProcessID; }
        CloseHandle(snap);
        std::set<DWORD> roots;
        for (auto pid : pids) if (!pids.count(parent[pid])) roots.insert(pid);
        return roots;
    }

    void SyncApps()
    {
        const auto wanted = ChosenPids();
        std::lock_guard lock(g_audioLock);
        std::erase_if(g_sources, [&](const std::unique_ptr<Source>& s) { return s->Pid != 0 && !wanted.count(s->Pid); });
        for (auto pid : wanted)
        {
            if (std::any_of(g_sources.begin(), g_sources.end(), [&](auto& s) { return s->Pid == pid; })) continue;
            try { g_sources.push_back(OpenProcess(pid)); }
            catch (const Failure&) {} // a program that ended meanwhile, or one this account can't reach: the others still record
        }
    }

    /// Reads what a source captured onto its own timeline (frames since the start).
    bool Drain(Source& s)
    {
        UINT32 packet = 0;
        while (true)
        {
            HRESULT hr = s.Capture->GetNextPacketSize(&packet);
            if (FAILED(hr)) return false;
            if (packet == 0) return true;
            BYTE* data = nullptr;
            UINT32 frames = 0;
            DWORD flags = 0;
            UINT64 position = 0, qpc = 0;
            hr = s.Capture->GetBuffer(&data, &frames, &flags, &position, &qpc);
            if (FAILED(hr)) return false;
            const int64_t at = qpc ? FrameAt(static_cast<int64_t>(qpc) - g_startHns) : (s.Next >= 0 ? s.Next : g_committed);
            if (s.Next < 0) { s.Next = std::max(at, g_committed); s.PendingStart = s.Next; s.Pending.clear(); }
            const auto place = Place(s.Next, at, frames, Tolerance);
            if (place.Silence > 0 && place.Silence < SampleRate * 10) { s.Pending.insert(s.Pending.end(), static_cast<size_t>(place.Silence) * Channels, 0.0f); s.Next += place.Silence; }
            else if (place.Silence > 0) { s.Next = at; s.PendingStart = at; s.Pending.clear(); } // a long gap: start again there
            const auto keep = static_cast<int64_t>(frames) - place.Skip;
            if (keep > 0)
            {
                const auto* f = reinterpret_cast<const float*>(data) + place.Skip * Channels;
                if (flags & AUDCLNT_BUFFERFLAGS_SILENT) s.Pending.insert(s.Pending.end(), static_cast<size_t>(keep) * Channels, 0.0f);
                else s.Pending.insert(s.Pending.end(), f, f + keep * Channels);
                s.Next += keep;
            }
            s.Capture->ReleaseBuffer(frames);
        }
    }

    /// Moves everything older than the latency into the tracks: the mix, and with separate tracks the output and the microphone alone.
    void Commit()
    {
        const int64_t to = FrameAt(Now()) - LatencyFrames;
        if (to <= g_committed) return;
        const auto n = static_cast<size_t>(to - g_committed) * Channels;
        std::vector<float> mix(n, 0.0f), out(n, 0.0f), mic(n, 0.0f);
        const float outGain = g_options.OutVolume / 100.0f, micGain = g_options.MicVolume / 100.0f;
        for (auto& s : g_sources)
        {
            // Frames before the committed point arrived too late: dropped.
            if (s->PendingStart < g_committed)
            {
                const auto late = std::min<int64_t>(g_committed - s->PendingStart, static_cast<int64_t>(s->Pending.size() / Channels));
                s->Pending.erase(s->Pending.begin(), s->Pending.begin() + late * Channels);
                s->PendingStart += late;
                if (s->PendingStart < g_committed) s->PendingStart = g_committed;
            }
            const auto offset = static_cast<size_t>(s->PendingStart - g_committed) * Channels;
            const auto available = std::min(s->Pending.size(), offset < n ? n - offset : 0);
            const float gain = s->Mic ? micGain : outGain;
            auto& alone = s->Mic ? mic : out;
            for (size_t i = 0; i < available; i++)
            {
                const float v = s->Pending[i] * gain;
                mix[offset + i] += v;
                alone[offset + i] += v;
            }
            s->Pending.erase(s->Pending.begin(), s->Pending.begin() + available);
            s->PendingStart += static_cast<int64_t>(available / Channels);
            if (s->Next >= 0 && s->Next < to) { s->Next = -1; } // nothing came: the source starts again where its next packet says
        }
        std::vector<int16_t> pcm(n);
        const std::vector<float>* parts[] = { &mix, &out, &mic };
        for (size_t t = 0; t < g_tracks.size(); t++)
        {
            ToPcm16(parts[t]->data(), pcm.data(), n);
            g_tracks[t]->Append(pcm.data(), static_cast<int64_t>(n / Channels));
        }
        g_committed = to;
    }

    void AudioLoop()
    {
        int64_t lastApps = -Hns * 10, lastRetry = 0;
        while (!g_quit)
        {
            Sleep(10);
            if (g_options.Sound == Audio::Apps && Now() - lastApps >= Hns * 3) { SyncApps(); lastApps = Now(); }
            std::lock_guard lock(g_audioLock);
            for (auto& s : g_sources)
                if (!Drain(*s) && !s->Mic && s->Pid == 0) s->Client = nullptr; // the default output went away: reopened below
            const bool outputLost = std::any_of(g_sources.begin(), g_sources.end(), [](auto& s) { return !s->Client; });
            if (outputLost && Now() - lastRetry >= Hns)
            {
                lastRetry = Now();
                std::erase_if(g_sources, [](auto& s) { return !s->Client; });
                try { g_sources.push_back(OpenOutput()); } catch (const Failure&) {} // no output right now: tried again in a second
            }
            Commit();
        }
    }

    void StartAudio()
    {
        const int64_t capacity = (g_options.Seconds + 10) * SampleRate;
        g_micOn = !g_options.Mic.empty();
        const size_t tracks = g_options.Split ? (g_micOn ? 3 : 2) : 1;
        if (g_options.Sound == Audio::None && !g_micOn) return;
        for (size_t t = 0; t < tracks; t++) g_tracks.push_back(std::make_unique<AudioRing>(capacity));
        if (g_options.Sound == Audio::System) g_sources.push_back(OpenOutput());
        if (g_micOn)
        {
            try { g_sources.push_back(OpenMic()); }
            catch (const Failure& f) { Send(std::string("error mic\tThe microphone couldn't be opened: ") + f.what()); }
        }
        std::thread(AudioLoop).detach();
    }

    // ---------- saving a clip ----------
    std::atomic<bool> g_saving{ false };

    com_ptr<IMFMediaType> AudioType(bool aac)
    {
        com_ptr<IMFMediaType> t;
        Check(MFCreateMediaType(t.put()), "save", "MFCreateMediaType");
        t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio);
        t->SetGUID(MF_MT_SUBTYPE, aac ? MFAudioFormat_AAC : MFAudioFormat_PCM);
        t->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
        t->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, static_cast<UINT32>(SampleRate));
        t->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, Channels);
        if (aac) t->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 24'000); // 192 kbit/s
        else
        {
            t->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, Channels * 2);
            t->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, static_cast<UINT32>(SampleRate) * Channels * 2);
        }
        return t;
    }

    void WriteSample(IMFSinkWriter* w, DWORD stream, const void* data, size_t size, int64_t time, int64_t duration, bool key)
    {
        com_ptr<IMFMediaBuffer> buffer;
        Check(MFCreateMemoryBuffer(static_cast<DWORD>(size), buffer.put()), "save", "MFCreateMemoryBuffer");
        BYTE* p = nullptr;
        buffer->Lock(&p, nullptr, nullptr);
        memcpy(p, data, size);
        buffer->Unlock();
        buffer->SetCurrentLength(static_cast<DWORD>(size));
        com_ptr<IMFSample> sample;
        Check(MFCreateSample(sample.put()), "save", "MFCreateSample");
        sample->AddBuffer(buffer.get());
        sample->SetSampleTime(time);
        sample->SetSampleDuration(duration);
        if (key) sample->SetUINT32(MFSampleExtension_CleanPoint, TRUE);
        Check(w->WriteSample(stream, sample.get()), "save", "writing the clip");
    }

    std::wstring NewPath(const std::wstring& label)
    {
        SYSTEMTIME t;
        GetLocalTime(&t);
        const auto base = ClipName(t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, label);
        auto folder = g_options.Folder;
        if (folder.back() != L'\\') folder += L'\\';
        auto path = folder + base;
        for (int n = 2; GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES && n < 1000; n++)
            path = folder + base.substr(0, base.size() - 4) + L" (" + std::to_wstring(n) + L").mp4";
        return path;
    }

    /// The oldest clips go while the folder's clips are over the limit (only files named like this program's clips, never a link).
    void Prune(const std::wstring& keep)
    {
        if (g_options.MaxMb <= 0) return;
        std::vector<ClipFile> files;
        auto folder = g_options.Folder;
        if (folder.back() != L'\\') folder += L'\\';
        WIN32_FIND_DATAW f;
        const HANDLE find = FindFirstFileW((folder + L"KOS Replay *.mp4").c_str(), &f);
        if (find == INVALID_HANDLE_VALUE) return;
        do
        {
            if (f.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) continue;
            if (!IsClipName(f.cFileName)) continue;
            files.push_back({ f.cFileName, (static_cast<uint64_t>(f.nFileSizeHigh) << 32) | f.nFileSizeLow,
                (static_cast<uint64_t>(f.ftLastWriteTime.dwHighDateTime) << 32) | f.ftLastWriteTime.dwLowDateTime });
        } while (FindNextFileW(find, &f));
        FindClose(find);
        for (auto& name : ToDelete(files, static_cast<uint64_t>(g_options.MaxMb) * 1024 * 1024, keep)) DeleteFileW((folder + name).c_str());
    }

    /// The answer for the engine.
    std::string Save(const std::wstring& label)
    {
        Sleep(300); // the sound is committed 200 ms late: the clip's last moment has its sound
        std::vector<std::shared_ptr<const Frame>> frames;
        com_ptr<IMFMediaType> videoType;
        {
            std::lock_guard lock(g_ringLock);
            frames = g_ring->Snapshot();
            Check(MFCreateMediaType(videoType.put()), "save", "MFCreateMediaType");
            std::lock_guard enc(g_encoderLock);
            g_outputType->CopyAllItems(videoType.get());
        }
        if (frames.empty()) throw Failure("empty", "Nothing is recorded yet.");
        const int64_t start = frames.front()->Pts, end = frames.back()->Pts + frames.back()->Duration;
        std::vector<std::vector<int16_t>> audio;
        const int64_t from = FrameAt(start), to = FrameAt(end);
        {
            std::lock_guard lock(g_audioLock);
            for (auto& t : g_tracks)
            {
                std::vector<int16_t> pcm(static_cast<size_t>(to - from) * Channels);
                t->Copy(from, to, pcm.data());
                audio.push_back(std::move(pcm));
            }
        }
        UINT32 header = 0;
        if (FAILED(videoType->GetBlobSize(MF_MT_MPEG_SEQUENCE_HEADER, &header)) || header == 0)
        {
            const auto sets = ParameterSets(frames.front()->Data.data(), frames.front()->Data.size(), g_options.Video);
            if (!sets.empty()) videoType->SetBlob(MF_MT_MPEG_SEQUENCE_HEADER, sets.data(), static_cast<UINT32>(sets.size()));
        }

        SHCreateDirectoryExW(nullptr, g_options.Folder.c_str(), nullptr);
        const auto path = NewPath(label);
        const auto part = path + L".part";
        com_ptr<IMFAttributes> attributes;
        Check(MFCreateAttributes(attributes.put(), 2), "save", "MFCreateAttributes");
        attributes->SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MPEG4);
        attributes->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING, TRUE);
        com_ptr<IMFSinkWriter> w;
        Check(MFCreateSinkWriterFromURL(part.c_str(), nullptr, attributes.get(), w.put()), "save", "creating the clip file");
        DWORD video = 0;
        Check(w->AddStream(videoType.get(), &video), "save", "the clip's video stream");
        Check(w->SetInputMediaType(video, videoType.get(), nullptr), "save", "the clip's video stream");
        std::vector<DWORD> tracks;
        for (size_t t = 0; t < audio.size(); t++)
        {
            DWORD s = 0;
            Check(w->AddStream(AudioType(true).get(), &s), "save", "the clip's sound");
            Check(w->SetInputMediaType(s, AudioType(false).get(), nullptr), "save", "the clip's sound");
            tracks.push_back(s);
        }
        Check(w->BeginWriting(), "save", "BeginWriting");
        // Interleaved by time: each 100 ms of sound right after the frames it goes with.
        constexpr int64_t Chunk = SampleRate / 10;
        int64_t sound = 0;
        const int64_t soundFrames = to - from;
        auto writeSound = [&](int64_t until) {
            while (sound < soundFrames && sound * Hns / SampleRate <= until)
            {
                const auto n = std::min(Chunk, soundFrames - sound);
                for (size_t t = 0; t < tracks.size(); t++)
                    WriteSample(w.get(), tracks[t], audio[t].data() + sound * Channels, static_cast<size_t>(n) * Channels * 2, sound * Hns / SampleRate, n * Hns / SampleRate, true);
                sound += n;
            }
        };
        for (auto& f : frames)
        {
            WriteSample(w.get(), video, f->Data.data(), f->Data.size(), f->Pts - start, f->Duration, f->Key);
            if (!tracks.empty()) writeSound(f->Pts - start);
        }
        if (!tracks.empty()) writeSound(INT64_MAX);
        Check(w->Finalize(), "save", "finishing the clip");
        w = nullptr;
        if (!MoveFileExW(part.c_str(), path.c_str(), 0)) { DeleteFileW(part.c_str()); throw Failure("save", "the clip couldn't be renamed: " + Hex(HRESULT_FROM_WIN32(GetLastError()))); }
        auto name = path.substr(path.find_last_of(L'\\') + 1);
        Prune(name);
        char seconds[32];
        sprintf_s(seconds, "%.1f", static_cast<double>(end - start) / Hns);
        return std::string("saved ") + seconds + "\t" + Utf8(path);
    }

    void SaveAsync(const std::wstring& label)
    {
        if (g_saving.exchange(true)) { Send("error busy\tA clip is being saved."); return; }
        std::thread([label] {
            winrt::init_apartment(winrt::apartment_type::multi_threaded);
            std::string answer;
            try { answer = Save(label); }
            catch (const Failure& f) { answer = "error " + f.Code + "\t" + f.what(); }
            catch (const std::exception& e) { answer = std::string("error save\t") + e.what(); }
            catch (const winrt::hresult_error& e) { answer = "error save\t" + Hex(e.code()); }
            g_saving = false; // before the answer: the engine may send the next save as soon as it reads it
            Send(answer);
        }).detach();
    }

    void Commands()
    {
        std::string line;
        char buffer[256];
        DWORD read = 0;
        while (ReadFile(g_in, buffer, sizeof buffer, &read, nullptr) && read > 0)
        {
            for (DWORD i = 0; i < read; i++)
            {
                if (buffer[i] == '\r') continue;
                if (buffer[i] != '\n') { if (line.size() < 64) line += buffer[i]; continue; }
                if (line == "save") SaveAsync(L"");
                else if (line.rfind("save ", 0) == 0) SaveAsync(Wide(line.substr(5)));
                else if (line == "quit") { g_quit = true; return; }
                else if (line == "stats")
                {
                    int64_t bytes = 0;
                    { std::lock_guard lock(g_ringLock); bytes = g_ring->Bytes(); }
                    char s[160];
                    sprintf_s(s, "stats captured=%lld encoded=%lld dropped=%lld ring-kb=%lld", static_cast<long long>(g_captured.load()),
                        static_cast<long long>(g_encoded.load()), static_cast<long long>(g_dropped.load()), static_cast<long long>(bytes / 1024));
                    Send(s);
                }
                line.clear();
            }
        }
        g_quit = true; // the engine closed its end (it stopped, or turned the replay off)
    }

    // ---------- --probe ----------
    void Probe()
    {
        try
        {
            CreateDevice(MonitorFromPoint({ 0, 0 }, MONITOR_DEFAULTTOPRIMARY));
            for (auto& e : FindEncoders(g_luid)) Send(std::string("encoder ") + Utf8(CodecName(e.Kind)) + "\t" + Utf8(e.Name));
        }
        catch (const Failure& f) { Send(std::string("error ") + f.Code + "\t" + f.what()); }
        try
        {
            auto devices = Devices();
            com_ptr<IMMDeviceCollection> mics;
            if (SUCCEEDED(devices->EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, mics.put())))
            {
                UINT n = 0;
                mics->GetCount(&n);
                for (UINT i = 0; i < n; i++)
                {
                    com_ptr<IMMDevice> d;
                    if (FAILED(mics->Item(i, d.put()))) continue;
                    LPWSTR id = nullptr;
                    if (FAILED(d->GetId(&id))) continue;
                    std::wstring name = L"Microphone";
                    com_ptr<IPropertyStore> props;
                    PROPVARIANT v;
                    PropVariantInit(&v);
                    if (SUCCEEDED(d->OpenPropertyStore(STGM_READ, props.put())) && SUCCEEDED(props->GetValue(PKEY_Device_FriendlyName, &v)) && v.vt == VT_LPWSTR) name = v.pwszVal;
                    PropVariantClear(&v);
                    Send("mic " + Utf8(id) + "\t" + Utf8(name));
                    CoTaskMemFree(id);
                }
            }
            com_ptr<IMMDevice> output;
            if (SUCCEEDED(devices->GetDefaultAudioEndpoint(eRender, eConsole, output.put())))
            {
                com_ptr<IAudioSessionManager2> manager;
                com_ptr<IAudioSessionEnumerator> sessions;
                if (SUCCEEDED(output->Activate(__uuidof(IAudioSessionManager2), CLSCTX_ALL, nullptr, manager.put_void())) && SUCCEEDED(manager->GetSessionEnumerator(sessions.put())))
                {
                    int n = 0;
                    sessions->GetCount(&n);
                    std::set<std::wstring> seen;
                    for (int i = 0; i < n; i++)
                    {
                        com_ptr<IAudioSessionControl> c;
                        if (FAILED(sessions->GetSession(i, c.put()))) continue;
                        DWORD pid = 0;
                        if (FAILED(c.as<IAudioSessionControl2>()->GetProcessId(&pid)) || pid == 0) continue;
                        const HANDLE p = ::OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
                        if (!p) continue;
                        wchar_t path[MAX_PATH];
                        DWORD size = MAX_PATH;
                        if (QueryFullProcessImageNameW(p, 0, path, &size))
                        {
                            std::wstring exe = path;
                            exe = exe.substr(exe.find_last_of(L'\\') + 1);
                            if (seen.insert(Lower(exe)).second) Send("app " + Utf8(exe));
                        }
                        CloseHandle(p);
                    }
                }
            }
        }
        catch (const Failure&) {} // no sound devices: no microphones or programs to list
        Send("end");
    }

    void Run()
    {
        std::thread(Commands).detach(); // the pipes are open already (wWinMain)
        LARGE_INTEGER c, f;
        QueryPerformanceFrequency(&f);
        QueryPerformanceCounter(&c);
        g_qpcFrequency = f.QuadPart;
        g_qpcStart = c.QuadPart;
        g_startHns = c.QuadPart / f.QuadPart * Hns + (c.QuadPart % f.QuadPart) * Hns / f.QuadPart;

        const HWND window = g_options.Window ? reinterpret_cast<HWND>(static_cast<uintptr_t>(g_options.Window)) : nullptr;
        if (g_options.OnlyWindow && !IsWindow(window)) throw Failure("target-closed", "The game's window isn't there.");
        const HMONITOR monitor = window ? MonitorFromWindow(window, MONITOR_DEFAULTTOPRIMARY) : MonitorFromPoint({ 0, 0 }, MONITOR_DEFAULTTOPRIMARY);
        CreateDevice(monitor);
        const auto encoders = FindEncoders(g_luid);
        const auto choice = std::find_if(encoders.begin(), encoders.end(), [](auto& e) { return e.Kind == g_options.Video; });
        if (choice == encoders.end())
            throw Failure("no-encoder", encoders.empty() ? "This GPU has no hardware video encoder, and the replay never encodes on the CPU."
                : std::string("This GPU's hardware encoder doesn't do ") + Utf8(CodecName(g_options.Video)) + ".");
        if (!wgc::GraphicsCaptureSession::IsSupported()) throw Failure("capture", "Windows' capture isn't available on this PC.");

        StartCapture(monitor, g_options.OnlyWindow ? window : nullptr);
        const auto size = g_item.Size();
        UINT w = static_cast<UINT>(size.Width), h = static_cast<UINT>(size.Height);
        if (g_options.Height > 0 && static_cast<UINT>(g_options.Height) < h)
        {
            w = static_cast<UINT>(static_cast<uint64_t>(w) * static_cast<UINT>(g_options.Height) / h);
            h = static_cast<UINT>(g_options.Height);
        }
        g_width = std::max<UINT>(w & ~1u, 2);
        g_height = std::max<UINT>(h & ~1u, 2);
        g_ring = new VideoRing(static_cast<int64_t>(g_options.Seconds) * Hns, MaxVideoBytes);
        CreateSlots();
        CreateEncoder(*choice);
        std::thread(EncoderEvents).detach();
        try { StartAudio(); }
        catch (const Failure& f) { Send(std::string("error audio\tThe sound isn't recorded: ") + f.what()); }

        char ready[256];
        sprintf_s(ready, "ready %s %ux%u %d\t%s", Utf8(CodecName(g_options.Video)).c_str(), g_width, g_height, g_options.Fps, Utf8(g_encoderName).c_str());
        Send(ready);

        // The pacing loop: one frame every 1/FPS on the performance counter, the latest picture again when nothing changed.
        const HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        const int64_t period = Hns / g_options.Fps;
        int64_t next = Now();
        while (!g_quit)
        {
            next += period;
            const auto wait = next - Now();
            if (wait < -2 * period) next = Now(); // fell behind (the PC was busy): carry on from now
            else if (wait > 0 && timer)
            {
                LARGE_INTEGER due;
                due.QuadPart = -wait;
                SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE);
                WaitForSingleObject(timer, 1000);
            }
            else if (wait > 0) Sleep(static_cast<DWORD>(wait / 10'000));
            EncodeFrame(next);
        }
    }
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, LPWSTR, int)
{
    // DLLs only from System32: never one planted beside the exe or in the current folder. Media Foundation and D3D are delay-loaded
    // (shell\build.cmd), so they load after this line; the rest of the static imports follow /DEPENDENTLOADFLAG.
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    winrt::init_apartment(winrt::apartment_type::multi_threaded);
    auto args = SplitCommandLine(GetCommandLineW());
    if (!args.empty()) args.erase(args.begin());
    const auto problem = Parse(args, g_options);
    g_probe = g_options.Probe;
    // The pipes open first, so whatever follows (bad arguments, no Media Foundation) reaches the engine as a line instead of an exit it
    // would wait on. The probe answers on its one pipe (KOS Governor reads it there).
    try
    {
        if (!g_probe) g_in = OpenPipe(g_options.PipeIn, GENERIC_READ);
        if (!g_probe || !g_options.PipeOut.empty()) g_out = OpenPipe(g_options.PipeOut, GENERIC_WRITE);
    }
    catch (const Failure&) { return 5; } // nobody to tell
    if (!problem.empty()) { Send("unavailable arguments\t" + Utf8(problem)); Sleep(200); return 2; }
    if (FAILED(MFStartup(MF_VERSION, MFSTARTUP_LITE)))
    {
        Send("unavailable media\tWindows' Media Foundation isn't there (an N edition of Windows needs the Media Feature Pack).");
        Sleep(200); // the engine reads the line before the pipe closes
        return 3;
    }
    if (g_probe) { Probe(); return 0; }
    try { Run(); }
    catch (const Failure& f)
    {
        const bool unavailable = f.Code == "no-encoder" || f.Code == "capture" || f.Code == "gpu";
        Send(std::string(unavailable ? "unavailable " : "ended ") + f.Code + "\t" + f.what());
        Sleep(200); // the engine reads the line before the pipe closes
        return 4;
    }
    catch (const winrt::hresult_error& e) { Send("ended capture\t" + Hex(e.code())); Sleep(200); return 4; }
    // "quit" or the engine gone: a clip being written is finished first.
    for (int i = 0; i < 100 && g_saving; i++) Sleep(100);
    ExitProcess(0);
}
