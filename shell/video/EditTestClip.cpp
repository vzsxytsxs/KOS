// Test only (in KosVideoCore.dll, never in KosVideo.exe): writes a small H.264 (+ AAC) MP4 with Windows' own encoders, so the tests
// of the cut have a real video without any video file in the repository.
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <initguid.h>
#include <codecapi.h>
#include <wrl/client.h>
#include <cstdint>
#include <initializer_list>

using Microsoft::WRL::ComPtr;

namespace
{
    constexpr int64_t Second = 10'000'000;
    constexpr UINT32 SoundRate = 48'000, SoundBlock = 1024;

    HRESULT NewSample(DWORD bytes, int64_t time, int64_t duration, ComPtr<IMFSample>& sample, BYTE*& data, ComPtr<IMFMediaBuffer>& buffer)
    {
        HRESULT hr = MFCreateMemoryBuffer(bytes, &buffer);
        if (SUCCEEDED(hr)) hr = buffer->SetCurrentLength(bytes);
        if (SUCCEEDED(hr)) hr = MFCreateSample(&sample);
        if (SUCCEEDED(hr)) hr = sample->AddBuffer(buffer.Get());
        if (SUCCEEDED(hr)) hr = sample->SetSampleTime(time);
        if (SUCCEEDED(hr)) hr = sample->SetSampleDuration(duration);
        if (SUCCEEDED(hr)) hr = buffer->Lock(&data, nullptr, nullptr);
        return hr;
    }

    HRESULT Write(const wchar_t* path, UINT32 width, UINT32 height, UINT32 fps, UINT32 frames, UINT32 gop, UINT32 bFrames, bool sound)
    {
        ComPtr<IMFAttributes> options;
        HRESULT hr = MFCreateAttributes(&options, 1);
        if (FAILED(hr)) return hr;
        options->SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MPEG4);
        ComPtr<IMFSinkWriter> writer;
        if (FAILED(hr = MFCreateSinkWriterFromURL(path, nullptr, options.Get(), &writer))) return hr;

        ComPtr<IMFMediaType> out, in;
        ComPtr<IMFAttributes> encoder;
        if (FAILED(hr = MFCreateMediaType(&out)) || FAILED(hr = MFCreateMediaType(&in)) || FAILED(hr = MFCreateAttributes(&encoder, 2))) return hr;
        for (IMFMediaType* t : { out.Get(), in.Get() })
        {
            t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
            MFSetAttributeSize(t, MF_MT_FRAME_SIZE, width, height);
            MFSetAttributeRatio(t, MF_MT_FRAME_RATE, fps, 1);
            MFSetAttributeRatio(t, MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
            t->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
        }
        out->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264);
        out->SetUINT32(MF_MT_AVG_BITRATE, 1'000'000);
        // Frames stored in another order than they are shown (B-frames) need the Main profile.
        out->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_Main);
        in->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
        encoder->SetUINT32(CODECAPI_AVEncMPVGOPSize, gop);
        encoder->SetUINT32(CODECAPI_AVEncMPVDefaultBPictureCount, bFrames);
        DWORD video = 0, audio = 0;
        if (FAILED(hr = writer->AddStream(out.Get(), &video)) || FAILED(hr = writer->SetInputMediaType(video, in.Get(), encoder.Get()))) return hr;

        if (sound)
        {
            ComPtr<IMFMediaType> aac, pcm;
            if (FAILED(hr = MFCreateMediaType(&aac)) || FAILED(hr = MFCreateMediaType(&pcm))) return hr;
            for (IMFMediaType* t : { aac.Get(), pcm.Get() })
            {
                t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio);
                t->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                t->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, SoundRate);
                t->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, 2);
            }
            aac->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC);
            aac->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 12'000);
            pcm->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM);
            pcm->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, 4);
            pcm->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, SoundRate * 4);
            if (FAILED(hr = writer->AddStream(aac.Get(), &audio)) || FAILED(hr = writer->SetInputMediaType(audio, pcm.Get(), nullptr))) return hr;
        }
        if (FAILED(hr = writer->BeginWriting())) return hr;

        const uint64_t blocks = sound ? static_cast<uint64_t>(frames) * SoundRate / fps / SoundBlock : 0;
        uint64_t block = 0;
        for (UINT32 f = 0; f < frames; f++)
        {
            ComPtr<IMFSample> sample;
            ComPtr<IMFMediaBuffer> buffer;
            BYTE* data = nullptr;
            if (FAILED(hr = NewSample(width * height * 3 / 2, f * Second / fps, Second / fps, sample, data, buffer))) return hr;
            // A picture that moves, so the encoder has something to do: a gradient that slides and a bar that crosses it.
            for (UINT32 y = 0; y < height; y++)
                for (UINT32 x = 0; x < width; x++)
                    data[y * width + x] = static_cast<BYTE>(x / 8 == (f * 2) % (width / 8) ? 235 : 16 + (x + y + f * 3) % 200);
            memset(data + width * height, 128, width * height / 2);
            buffer->Unlock();
            if (FAILED(hr = writer->WriteSample(video, sample.Get()))) return hr;
            // The sound up to the end of this frame, so the file is written the way a recording is: the two interleaved.
            for (; block < blocks && block * SoundBlock * fps < static_cast<uint64_t>(f + 1) * SoundRate; block++)
            {
                ComPtr<IMFSample> tone;
                ComPtr<IMFMediaBuffer> toneBuffer;
                BYTE* bytes = nullptr;
                if (FAILED(hr = NewSample(SoundBlock * 4, static_cast<int64_t>(block * SoundBlock * Second / SoundRate), SoundBlock * Second / SoundRate, tone, bytes, toneBuffer))) return hr;
                auto* values = reinterpret_cast<int16_t*>(bytes);
                // A quiet 375 Hz square wave (128 samples a period): no math library, and not silence.
                for (UINT32 i = 0; i < SoundBlock; i++) values[i * 2] = values[i * 2 + 1] = static_cast<int16_t>((i / 64) % 2 ? 1500 : -1500);
                toneBuffer->Unlock();
                if (FAILED(hr = writer->WriteSample(audio, tone.Get()))) return hr;
            }
        }
        return writer->Finalize();
    }
}

extern "C"
{
    /// 0, or the HRESULT of the step that failed (no Media Foundation or no H.264 encoder on this Windows).
    __declspec(dllexport) long KosVideoTestClip(const wchar_t* path, int width, int height, int fps, int frames, int gop, int bFrames, int sound)
    {
        if (!path || width < 16 || height < 16 || (width | height) % 2 || fps < 1 || frames < 1 || gop < 1 || bFrames < 0) return E_INVALIDARG;
        for (const wchar_t* name : { L"mfplat.dll", L"mfreadwrite.dll" })
            if (!LoadLibraryExW(name, nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32)) return HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND);
        const bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
        HRESULT hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        if (SUCCEEDED(hr))
        {
            DeleteFileW(path);
            hr = Write(path, static_cast<UINT32>(width), static_cast<UINT32>(height), static_cast<UINT32>(fps), static_cast<UINT32>(frames),
                static_cast<UINT32>(gop), static_cast<UINT32>(bFrames), sound != 0);
            if (FAILED(hr)) DeleteFileW(path);
            MFShutdown();
        }
        if (com) CoUninitialize();
        return hr;
    }
}
