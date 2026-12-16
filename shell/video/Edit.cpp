#include "Edit.h"
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <mftransform.h>
#include <codecapi.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <exception>
#include <map>
#include <utility>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace KosVideo
{
    namespace
    {
        /// The plan's time and the reader's time for one frame may differ by rounding. Frames are never this close (1 ms).
        constexpr int64_t Slack = 10'000;
        /// Sound read before the first video frame of the file waits for it (the frame says how far everything shifts).
        constexpr size_t MaxEarlySound = 4096;

        struct Stop
        {
            EditError Error;
            long Code = 0;
            Problem Plan = Problem::None;
        };

        void Check(HRESULT hr) { if (FAILED(hr)) throw Stop{ EditError::Engine, hr }; }

        /// Media Foundation for one call. The DLLs are loaded on first use (delay-loaded) and a Windows without them (a server
        /// without the media feature) must get an error, not a crash: Ready says whether they are there.
        struct Engine
        {
            bool Ready = false, Com = false;
            Engine()
            {
                for (const wchar_t* name : { L"mfplat.dll", L"mfreadwrite.dll" })
                    if (!LoadLibraryExW(name, nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32)) return;
                Com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
                // Lite: without the sockets library. Nothing here opens a network address.
                Ready = SUCCEEDED(MFStartup(MF_VERSION, MFSTARTUP_LITE));
            }
            ~Engine()
            {
                if (Ready) MFShutdown();
                if (Com) CoUninitialize();
            }
        };

        /// The file as Media Foundation reads it. A byte stream over the path, never a URL: nothing here resolves a scheme.
        ComPtr<IMFSourceReader> OpenReader(const wchar_t* path, IMFAttributes* options)
        {
            ComPtr<IMFByteStream> bytes;
            Check(MFCreateFile(MF_ACCESSMODE_READ, MF_OPENMODE_FAIL_IF_NOT_EXIST, MF_FILEFLAGS_NONE, path, &bytes));
            ComPtr<IMFSourceReader> reader;
            Check(MFCreateSourceReaderFromByteStream(bytes.Get(), options, &reader));
            return reader;
        }

        /// A GPU device the decoder and the encoder share, so frames go from one to the other without leaving the GPU.
        /// Null (no GPU, a remote session): both still work, through memory.
        ComPtr<IMFDXGIDeviceManager> GpuManager()
        {
            static const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
            ComPtr<ID3D11Device> device;
            if (FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                levels, 2, D3D11_SDK_VERSION, &device, nullptr, nullptr))) return nullptr;
            ComPtr<ID3D10Multithread> threads;
            if (FAILED(device.As(&threads))) return nullptr;
            threads->SetMultithreadProtected(TRUE);
            UINT token = 0;
            ComPtr<IMFDXGIDeviceManager> manager;
            if (FAILED(MFCreateDXGIDeviceManager(&token, &manager)) || FAILED(manager->ResetDevice(device.Get(), token))) return nullptr;
            return manager;
        }

        bool HasEncoder(const GUID& subtype)
        {
            const MFT_REGISTER_TYPE_INFO output{ MFMediaType_Video, subtype };
            IMFActivate** list = nullptr;
            UINT32 count = 0;
            if (FAILED(MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, MFT_ENUM_FLAG_SYNCMFT | MFT_ENUM_FLAG_ASYNCMFT | MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SORTANDFILTER,
                nullptr, &output, &list, &count))) return false;
            for (UINT32 i = 0; i < count; i++) list[i]->Release();
            CoTaskMemFree(list);
            return count > 0;
        }

        /// What the exact cut encodes to: the frames the reader decodes (`decoded`) as H.264, or as HEVC when the original is HEVC
        /// and this Windows has an encoder for it. The size, the rate and the bitrate are the original's, so the file doesn't grow.
        /// shortcut: 8-bit video only (NV12), a 10-bit or HDR original loses that; upgrade with P010 and the Main10 profile.
        ComPtr<IMFMediaType> EncodedType(IMFMediaType* native, IMFMediaType* decoded, const Track& video)
        {
            GUID original{};
            native->GetGUID(MF_MT_SUBTYPE, &original);
            const bool hevc = (original == MFVideoFormat_HEVC || original == MFVideoFormat_HEVC_ES) && HasEncoder(MFVideoFormat_HEVC);
            UINT32 width = 0, height = 0, rate = 0, per = 0;
            // The size the reader really gives (asked for in Run: the original's).
            Check(MFGetAttributeSize(decoded, MF_MT_FRAME_SIZE, &width, &height));
            const int64_t length = std::max<int64_t>(1, ToHns(static_cast<int64_t>(video.Duration), video.Timescale));
            if (FAILED(MFGetAttributeRatio(native, MF_MT_FRAME_RATE, &rate, &per)) || !rate || !per)
            {
                rate = static_cast<UINT32>(std::clamp<int64_t>((video.Samples * Hns + length / 2) / length, 1, 1000));
                per = 1;
            }
            uint64_t bytes = 0;
            for (const auto& c : video.Chunks) bytes += c.Size;
            const auto bitrate = static_cast<UINT32>(std::clamp(static_cast<double>(bytes) * 8 * Hns / static_cast<double>(length), 500'000.0, 400'000'000.0));

            ComPtr<IMFMediaType> out;
            Check(MFCreateMediaType(&out));
            out->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
            out->SetGUID(MF_MT_SUBTYPE, hevc ? MFVideoFormat_HEVC : MFVideoFormat_H264);
            out->SetUINT32(MF_MT_AVG_BITRATE, bitrate);
            MFSetAttributeSize(out.Get(), MF_MT_FRAME_SIZE, width, height);
            MFSetAttributeRatio(out.Get(), MF_MT_FRAME_RATE, rate, per);
            MFSetAttributeRatio(out.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
            out->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
            out->SetUINT32(MF_MT_MPEG2_PROFILE, hevc ? static_cast<UINT32>(eAVEncH265VProfile_Main_420_8) : static_cast<UINT32>(eAVEncH264VProfile_High));
            return out;
        }

        struct Output
        {
            DWORD Stream = 0;
            bool Video = false;
            /// Exact cut: the frames the encoder was told it gets.
            ComPtr<IMFMediaType> Decoded;
        };

        bool SameFrames(IMFSourceReader* reader, DWORD stream, IMFMediaType* told)
        {
            ComPtr<IMFMediaType> now;
            GUID a{}, b{};
            UINT32 width = 0, height = 0, toldWidth = 0, toldHeight = 0;
            return SUCCEEDED(reader->GetCurrentMediaType(stream, &now)) && SUCCEEDED(now->GetGUID(MF_MT_SUBTYPE, &a)) && SUCCEEDED(told->GetGUID(MF_MT_SUBTYPE, &b)) && a == b
                && SUCCEEDED(MFGetAttributeSize(now.Get(), MF_MT_FRAME_SIZE, &width, &height)) && SUCCEEDED(MFGetAttributeSize(told, MF_MT_FRAME_SIZE, &toldWidth, &toldHeight))
                && width == toldWidth && height == toldHeight;
        }

        /// Closes the new file's handle when the edit stops halfway, whoever else still holds the stream, so it can be deleted.
        struct Closer
        {
            ComPtr<IMFByteStream>& File;
            ~Closer() { if (File) File->Close(); }
        };

        void Run(const EditJob& job, const wchar_t* to, const EditProgress& progress, EditResult& r, bool& created)
        {
            // ---- The plan: VideoCore says which frames are kept and where the cut really falls ----
            const Movie movie = InspectPath(job.From.c_str());
            const Problem problem = movie.Error != Problem::None ? movie.Error : movie.CutError;
            if (problem != Problem::None) throw Stop{ EditError::Source, 0, problem };
            if (movie.Video < 0) throw Stop{ EditError::Source, 0, Problem::NoVideo };
            const Track& video = movie.Tracks[static_cast<size_t>(movie.Video)];
            // Removing the sound alone never needs the video encoded again.
            const bool exact = job.Exact && job.Cut != EditJob::Kind::None;
            std::vector<Cut> parts;
            if (job.Cut == EditJob::Kind::Remove)
            {
                const Removal plan = PlanRemove(video, job.A, job.B, exact);
                if (plan.Error != Problem::None) throw Stop{ EditError::Source, 0, plan.Error };
                if (plan.Before.Frames) parts.push_back(plan.Before);
                if (plan.After.Frames) parts.push_back(plan.After);
            }
            else
            {
                const Cut plan = job.Cut == EditJob::Kind::None ? PlanKeep(video, 0, INT64_MAX, false) : PlanKeep(video, job.A, job.B, exact);
                if (plan.Error != Problem::None) throw Stop{ EditError::Source, 0, plan.Error };
                parts.push_back(plan);
            }
            for (const auto& p : parts) { r.Frames += p.Frames; r.Duration += p.End - p.Start; }
            if (r.Frames == 0) throw Stop{ EditError::Source, 0, Problem::Empty };

            // ---- The reader and the writer ----
            ComPtr<IMFAttributes> readerOptions, writerOptions;
            Check(MFCreateAttributes(&readerOptions, 3));
            Check(MFCreateAttributes(&writerOptions, 3));
            writerOptions->SetGUID(MF_TRANSCODE_CONTAINERTYPE, MFTranscodeContainerType_MPEG4);
            if (exact)
            {
                readerOptions->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, TRUE);
                // The reader hands out frames of the size asked for below, whatever padding the decoder adds (1080 lines decode as 1088).
                readerOptions->SetUINT32(MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING, TRUE);
                writerOptions->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, TRUE);
                if (const auto gpu = GpuManager())
                {
                    readerOptions->SetUnknown(MF_SOURCE_READER_D3D_MANAGER, gpu.Get());
                    writerOptions->SetUnknown(MF_SINK_WRITER_D3D_MANAGER, gpu.Get());
                }
                // The writer keeps its throttling here: it makes the reader wait for the encoder instead of piling up frames.
            }
            else writerOptions->SetUINT32(MF_SINK_WRITER_DISABLE_THROTTLING, TRUE);

            const ComPtr<IMFSourceReader> reader = OpenReader(job.From.c_str(), readerOptions.Get());
            // The new file is created here and only if nothing is there: an existing file is never written over (nor deleted after).
            ComPtr<IMFByteStream> file;
            Check(MFCreateFile(MF_ACCESSMODE_READWRITE, MF_OPENMODE_FAIL_IF_EXIST, MF_FILEFLAGS_NONE, to, &file));
            created = true;
            const Closer closer{ file };
            ComPtr<IMFSinkWriter> writer;
            Check(MFCreateSinkWriterFromURL(nullptr, file.Get(), writerOptions.Get(), &writer));

            std::map<DWORD, Output> outputs;
            bool hasVideo = false;
            for (DWORD i = 0;; i++)
            {
                ComPtr<IMFMediaType> native;
                const HRESULT hr = reader->GetNativeMediaType(i, 0, &native);
                if (hr == MF_E_INVALIDSTREAMNUMBER) break;
                reader->SetStreamSelection(i, FALSE);
                if (FAILED(hr)) continue;
                GUID major{};
                native->GetGUID(MF_MT_MAJOR_TYPE, &major);
                const bool isVideo = major == MFMediaType_Video;
                // One video stream (the plan refuses a file with more); every sound stream, or none.
                if (isVideo ? hasVideo : (major != MFMediaType_Audio || job.NoSound)) continue;
                Output o;
                o.Video = isVideo;
                if (isVideo && exact)
                {
                    ComPtr<IMFMediaType> want, decoded;
                    Check(MFCreateMediaType(&want));
                    want->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
                    want->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
                    want->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
                    UINT32 width = 0, height = 0;
                    if (SUCCEEDED(MFGetAttributeSize(native.Get(), MF_MT_FRAME_SIZE, &width, &height)) && width && height) MFSetAttributeSize(want.Get(), MF_MT_FRAME_SIZE, width, height);
                    Check(reader->SetCurrentMediaType(i, nullptr, want.Get()));
                    Check(reader->GetCurrentMediaType(i, &decoded));
                    Check(writer->AddStream(EncodedType(native.Get(), decoded.Get(), video).Get(), &o.Stream));
                    Check(writer->SetInputMediaType(o.Stream, decoded.Get(), nullptr));
                    o.Decoded = decoded;
                }
                else
                {
                    // The same type in and out: the writer copies the compressed samples as they are.
                    Check(writer->AddStream(native.Get(), &o.Stream));
                    Check(writer->SetInputMediaType(o.Stream, native.Get(), nullptr));
                }
                Check(reader->SetStreamSelection(i, TRUE));
                outputs[i] = o;
                if (isVideo) hasVideo = true; else r.Sound++;
            }
            if (!hasVideo) throw Stop{ EditError::Mismatch };
            Check(writer->BeginWriting());

            // ---- The parts, one after the other ----
            // Where the part being written starts in the new file. The fast cut's first frame is shown `lead` after zero when the
            // video stores frames in another order than it shows them: its decode time, which comes earlier, must not go below zero.
            int64_t base = 0, lastDecode = -1;
            uint32_t written = 0;
            bool leadKnown = exact;
            for (const Cut& part : parts)
            {
                PROPVARIANT position;
                PropVariantInit(&position);
                position.vt = VT_I8;
                position.hVal.QuadPart = part.Start;
                // The reader starts at the key frame at or before this.
                Check(reader->SetCurrentPosition(GUID_NULL, position));

                const uint32_t stored = part.Until - part.First;
                uint32_t read = 0, kept = 0;
                // The fast cut writes nothing of a part before its first video sample was checked against the plan.
                bool started = exact;
                std::vector<std::pair<DWORD, ComPtr<IMFSample>>> early;
                std::map<DWORD, bool> done;
                size_t open = outputs.size();
                const auto finish = [&](DWORD stream) { if (!done[stream]) { done[stream] = true; open--; } };

                const auto sound = [&](DWORD stream, IMFSample* sample, int64_t time)
                {
                    if (time >= part.End) { finish(stream); return; }
                    if (time < part.Start) return;
                    Check(sample->SetSampleTime(time - part.Start + base));
                    Check(writer->WriteSample(outputs[stream].Stream, sample));
                };
                const auto frame = [&](DWORD stream, IMFSample* sample, int64_t time)
                {
                    UINT64 decode = 0;
                    if (!exact && SUCCEEDED(sample->GetUINT64(MFSampleExtension_DecodeTimestamp, &decode)))
                    {
                        // Decode times only ever go up, also across the join of two parts.
                        const int64_t moved = std::max(static_cast<int64_t>(decode) - part.Start + base, lastDecode + 1);
                        lastDecode = moved;
                        Check(sample->SetUINT64(MFSampleExtension_DecodeTimestamp, static_cast<UINT64>(moved)));
                    }
                    Check(sample->SetSampleTime(std::max<int64_t>(0, time - part.Start + base)));
                    Check(writer->WriteSample(outputs[stream].Stream, sample));
                    kept++;
                    written++;
                    if (progress && written % 8 == 0 && !progress(static_cast<double>(written) / r.Frames)) throw Stop{ EditError::Canceled };
                };

                while (open)
                {
                    DWORD stream = 0, flags = 0;
                    LONGLONG time = 0;
                    ComPtr<IMFSample> sample;
                    Check(reader->ReadSample(static_cast<DWORD>(MF_SOURCE_READER_ANY_STREAM), 0, &stream, &flags, &time, &sample));
                    const auto output = outputs.find(stream);
                    if (output == outputs.end()) { if (flags & MF_SOURCE_READERF_ENDOFSTREAM) break; continue; }
                    if (flags & MF_SOURCE_READERF_ENDOFSTREAM) { finish(stream); continue; }
                    if (!sample || done[stream]) continue;

                    if (!output->second.Video)
                    {
                        if (started) sound(stream, sample.Get(), time);
                        else if (early.size() < MaxEarlySound) early.emplace_back(stream, sample);
                        else throw Stop{ EditError::Mismatch };
                    }
                    else if (exact)
                    {
                        // A decoder may say its type again at its first frame. Frames of another size or format are not what
                        // the encoder was told it gets.
                        if ((flags & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) && !SameFrames(reader.Get(), stream, output->second.Decoded.Get())) throw Stop{ EditError::Mismatch };
                        // Decoded frames come in the order they are shown, from the key frame before the part.
                        if (time >= part.End - Slack) finish(stream);
                        else if (time >= part.Start - Slack) frame(stream, sample.Get(), time);
                    }
                    else
                    {
                        if (read == 0)
                        {
                            // The plan counts stored samples from this one: the reader must be standing exactly on it.
                            const int64_t off = time - part.Start;
                            if (off > Slack || off < -Slack || !MFGetAttributeUINT32(sample.Get(), MFSampleExtension_CleanPoint, 0)) throw Stop{ EditError::Mismatch };
                            if (!leadKnown)
                            {
                                UINT64 decode = 0;
                                if (SUCCEEDED(sample->GetUINT64(MFSampleExtension_DecodeTimestamp, &decode))) base = std::max<int64_t>(0, time - static_cast<int64_t>(decode));
                                leadKnown = true;
                            }
                            started = true;
                            for (const auto& [s, waiting] : early)
                            {
                                LONGLONG t = 0;
                                if (!done[s] && SUCCEEDED(waiting->GetSampleTime(&t))) sound(s, waiting.Get(), t);
                            }
                            early.clear();
                        }
                        read++;
                        // Frames stored after the key frame but shown before it belong to the group before, which is gone.
                        if (time >= part.Start - Slack) frame(stream, sample.Get(), time);
                        if (read == stored) finish(stream);
                    }
                }
                if (kept != part.Frames) throw Stop{ EditError::Mismatch };
                base += part.End - part.Start;
            }
            if (written != r.Frames) throw Stop{ EditError::Mismatch };

            Check(writer->Finalize());
            writer.Reset();
            file->Close();
            file.Reset();
            // Windows' writer stamps the file (its dates, its version, an encoder name): out, like any other metadata.
            Movie stamped;
            if (!CleanInPlace(to, stamped)) throw Stop{ EditError::Clean, static_cast<long>(GetLastError()) };
        }
    }

    const char* Name(EditError e)
    {
        switch (e)
        {
        case EditError::None: return "none";
        case EditError::Source: return "source";
        case EditError::Engine: return "engine";
        case EditError::Mismatch: return "mismatch";
        case EditError::Canceled: return "canceled";
        case EditError::Clean: return "clean";
        }
        return "?";
    }

    EditResult WriteEdit(const EditJob& job, const wchar_t* to, const EditProgress& progress)
    {
        EditResult r;
        const Engine engine;
        if (!engine.Ready) { r.Error = EditError::Engine; r.Code = static_cast<long>(HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND)); return r; }
        bool created = false;
        try { Run(job, to, progress, r, created); }
        catch (const Stop& s) { r.Error = s.Error; r.Code = s.Code; r.Plan = s.Plan; }
        catch (const std::exception&) { r.Error = EditError::Engine; r.Code = static_cast<long>(E_OUTOFMEMORY); }
        if (r.Error != EditError::None && created) DeleteFileW(to);
        return r;
    }

    bool CheckEdit(const EditResult& result, const wchar_t* path)
    {
        if (result.Error != EditError::None) return false;
        const Movie m = InspectPath(path);
        if (m.Error != Problem::None || !m.Patches.empty() || m.Video < 0) return false;
        const Track& video = m.Tracks[static_cast<size_t>(m.Video)];
        if (video.Samples != result.Frames || video.Key.empty() || !video.Key[0]) return false;
        const int64_t length = ToHns(static_cast<int64_t>(video.Duration), video.Timescale), frame = result.Duration / std::max<uint32_t>(1, result.Frames);
        if (length > result.Duration + 2 * frame || length < result.Duration - 2 * frame) return false;
        uint32_t videos = 0, sound = 0;
        for (const auto& t : m.Tracks)
        {
            if (t.Kind == TrackKind::Video) videos++;
            if (t.Kind == TrackKind::Audio) sound++;
        }
        if (videos != 1 || sound != result.Sound) return false;
        // And Windows opens it, as the player will.
        const Engine engine;
        if (!engine.Ready) return false;
        try { OpenReader(path, nullptr); }
        catch (const Stop&) { return false; }
        return true;
    }
}

#ifdef KOS_VIDEO_EXPORTS
using namespace KosVideo;

extern "C" int KosVideoEdit(const wchar_t* from, const wchar_t* to, int kind, int64_t a, int64_t b, int flags, wchar_t* out, int outLength)
{
    EditJob job;
    job.From = from ? from : L"";
    job.Cut = kind == 1 ? EditJob::Kind::Keep : kind == 2 ? EditJob::Kind::Remove : EditJob::Kind::None;
    job.A = a;
    job.B = b;
    job.Exact = (flags & 1) != 0;
    job.NoSound = (flags & 2) != 0;
    const bool cancel = (flags & 4) != 0;
    const EditResult r = WriteEdit(job, to ? to : L"", [cancel](double done) { return !(cancel && done >= 0.5); });
    char text[160];
    if (r.Error != EditError::None) sprintf_s(text, "error=%s;plan=%s;code=%08lX", Name(r.Error), Name(r.Plan), static_cast<unsigned long>(r.Code));
    else if (!CheckEdit(r, to)) sprintf_s(text, "error=verify;plan=none;code=00000000");
    else sprintf_s(text, "ok;frames=%u;duration=%lld;sound=%u", r.Frames, static_cast<long long>(r.Duration), r.Sound);
    const int length = static_cast<int>(strlen(text));
    if (!out || outLength <= length) return -1;
    for (int i = 0; i <= length; i++) out[i] = static_cast<wchar_t>(text[i]);
    return length;
}

extern "C" int KosVideoCheckEdit(const wchar_t* path, uint32_t frames, int64_t duration, uint32_t sound)
{
    EditResult promised;
    promised.Frames = frames;
    promised.Duration = duration;
    promised.Sound = sound;
    return CheckEdit(promised, path ? path : L"") ? 1 : 0;
}

extern "C" int KosVideoCheckFailedEdit(const wchar_t* path, uint32_t frames, int64_t duration, uint32_t sound)
{
    EditResult failed;
    failed.Error = EditError::Engine;
    failed.Frames = frames;
    failed.Duration = duration;
    failed.Sound = sound;
    return CheckEdit(failed, path ? path : L"") ? 1 : 0;
}
#endif
