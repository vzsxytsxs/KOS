// Pictures in and out through Windows' own codecs (WIC): KOS Photos has no decoder of its own. What is checked here is what a
// small file can lie about: the picture's declared size, before any pixel is allocated; and the file's size, before it is read.
#include "PhotosCore.h"
#define NOMINMAX
#include <windows.h>
#include <wincodec.h>
#include <shlwapi.h>
#include <winrt/base.h>
#include <algorithm>
#include <cstring>
#include <new>

using winrt::com_ptr;

namespace KosPhotos
{
    namespace
    {
        com_ptr<IWICImagingFactory> Factory()
        {
            com_ptr<IWICImagingFactory> wic;
            CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(wic.put()));
            return wic;
        }

        /// A decoder over bytes in memory (they must outlive it).
        HRESULT OpenDecoder(IWICImagingFactory* wic, const uint8_t* data, size_t size, com_ptr<IWICBitmapDecoder>& decoder)
        {
            com_ptr<IWICStream> stream;
            HRESULT hr = wic->CreateStream(stream.put());
            if (SUCCEEDED(hr)) hr = stream->InitializeFromMemory(const_cast<BYTE*>(data), static_cast<DWORD>(size));
            if (SUCCEEDED(hr)) hr = wic->CreateDecoderFromStream(stream.get(), nullptr, WICDecodeMetadataCacheOnDemand, decoder.put());
            return hr;
        }

        bool HasAlpha(IWICImagingFactory* wic, const WICPixelFormatGUID& format)
        {
            com_ptr<IWICComponentInfo> info;
            BOOL alpha = FALSE;
            if (SUCCEEDED(wic->CreateComponentInfo(format, info.put())))
                if (const auto pixel = info.try_as<IWICPixelFormatInfo2>()) pixel->SupportsTransparency(&alpha);
            return alpha != FALSE;
        }

        /// A source's pixels as premultiplied BGRA into out (sized here, after the size was checked by the caller).
        OpenError CopyOut(IWICImagingFactory* wic, IWICBitmapSource* source, UINT width, UINT height, Picture& out)
        {
            com_ptr<IWICFormatConverter> converter;
            HRESULT hr = wic->CreateFormatConverter(converter.put());
            if (SUCCEEDED(hr)) hr = converter->Initialize(source, GUID_WICPixelFormat32bppPBGRA, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom);
            if (FAILED(hr)) { out.Code = hr; return OpenError::Damaged; }
            const size_t count = static_cast<size_t>(width) * height; // at most MaxPixels: checked by the caller
            try { out.Pixels.resize(count); }
            catch (const std::bad_alloc&) { return OpenError::NoMemory; }
            hr = converter->CopyPixels(nullptr, width * 4, static_cast<UINT>(count * 4), reinterpret_cast<BYTE*>(out.Pixels.data()));
            if (FAILED(hr)) { out.Pixels.clear(); out.Code = hr; return hr == E_OUTOFMEMORY ? OpenError::NoMemory : OpenError::Damaged; }
            out.Width = static_cast<int>(width); out.Height = static_cast<int>(height);
            return OpenError::None;
        }

        bool SizeOk(UINT width, UINT height) { return width > 0 && height > 0 && static_cast<uint64_t>(width) * height <= MaxPixels; }

        UINT Query(IWICMetadataQueryReader* reader, const wchar_t* name)
        {
            PROPVARIANT value;
            PropVariantInit(&value);
            UINT result = 0;
            if (reader && SUCCEEDED(reader->GetMetadataByName(name, &value)))
            {
                if (value.vt == VT_UI2) result = value.uiVal;
                else if (value.vt == VT_UI1) result = value.bVal;
                else if (value.vt == VT_UI4) result = value.ulVal;
            }
            PropVariantClear(&value);
            return result;
        }
    }

    OpenError ReadWhole(const std::wstring& path, std::vector<uint8_t>& bytes)
    {
        bytes.clear();
        // shared for everything: KOS Photos never keeps another program from renaming or deleting the photo
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
        if (file == INVALID_HANDLE_VALUE)
        {
            const DWORD e = GetLastError();
            return e == ERROR_FILE_NOT_FOUND || e == ERROR_PATH_NOT_FOUND || e == ERROR_INVALID_NAME || e == ERROR_BAD_PATHNAME ? OpenError::NotFound
                 : e == ERROR_ACCESS_DENIED || e == ERROR_SHARING_VIOLATION ? OpenError::Denied : OpenError::Failed;
        }
        OpenError result = OpenError::None;
        LARGE_INTEGER size{};
        if (GetFileType(file) != FILE_TYPE_DISK || !GetFileSizeEx(file, &size)) result = OpenError::Failed; // a pipe or a device isn't a photo
        else if (size.QuadPart == 0) result = OpenError::Empty;
        else if (static_cast<uint64_t>(size.QuadPart) > MaxFileBytes) result = OpenError::TooBigFile;
        else
        {
            try { bytes.resize(static_cast<size_t>(size.QuadPart)); }
            catch (const std::bad_alloc&) { result = OpenError::NoMemory; }
            size_t done = 0;
            while (result == OpenError::None && done < bytes.size())
            {
                const DWORD part = static_cast<DWORD>((std::min<size_t>)(bytes.size() - done, 16u << 20));
                DWORD read = 0;
                if (!ReadFile(file, bytes.data() + done, part, &read, nullptr) || read == 0) result = OpenError::Failed; // it shrank while being read
                done += read;
            }
        }
        CloseHandle(file);
        if (result != OpenError::None) bytes.clear();
        return result;
    }

    OpenError Decode(const uint8_t* data, size_t size, unsigned frameIndex, Picture& out)
    {
        out = {};
        if (!data || size == 0) return OpenError::Empty;
        if (size > MaxFileBytes) return OpenError::TooBigFile;
        const auto wic = Factory();
        if (!wic) return OpenError::Failed;
        com_ptr<IWICBitmapDecoder> decoder;
        HRESULT hr = OpenDecoder(wic.get(), data, size, decoder);
        if (FAILED(hr)) { out.Code = hr; return hr == WINCODEC_ERR_COMPONENTNOTFOUND ? OpenError::NoCodec : hr == E_OUTOFMEMORY ? OpenError::NoMemory : OpenError::Damaged; }
        UINT frames = 0;
        com_ptr<IWICBitmapFrameDecode> frame;
        if (FAILED(decoder->GetFrameCount(&frames)) || frames == 0 || frameIndex >= frames) return OpenError::Damaged;
        hr = decoder->GetFrame(frameIndex, frame.put());
        UINT width = 0, height = 0;
        if (SUCCEEDED(hr)) hr = frame->GetSize(&width, &height);
        if (FAILED(hr)) { out.Code = hr; return OpenError::Damaged; }
        if (width == 0 || height == 0) return OpenError::Damaged;
        if (!SizeOk(width, height)) { out.Width = static_cast<int>((std::min)(width, 0x7FFFFFFFu)); out.Height = static_cast<int>((std::min)(height, 0x7FFFFFFFu)); return OpenError::TooManyPixels; }
        WICPixelFormatGUID format{};
        frame->GetPixelFormat(&format);
        const OpenError e = CopyOut(wic.get(), frame.get(), width, height, out);
        if (e != OpenError::None) return e;
        out.Frames = frames;
        out.Alpha = HasAlpha(wic.get(), format);
        return OpenError::None;
    }

    bool DecodePreview(const uint8_t* data, size_t size, int wantWidth, int wantHeight, Picture& out, int& fullWidth, int& fullHeight)
    {
        out = {};
        if (!data || size == 0 || size > MaxFileBytes || wantWidth <= 0 || wantHeight <= 0) return false;
        const auto wic = Factory();
        com_ptr<IWICBitmapDecoder> decoder;
        com_ptr<IWICBitmapFrameDecode> frame;
        UINT width = 0, height = 0;
        if (!wic || FAILED(OpenDecoder(wic.get(), data, size, decoder)) || FAILED(decoder->GetFrame(0, frame.put())) || FAILED(frame->GetSize(&width, &height)) || !SizeOk(width, height)) return false;
        fullWidth = static_cast<int>(width); fullHeight = static_cast<int>(height);
        const auto transform = frame.try_as<IWICBitmapSourceTransform>();
        if (!transform) return false;
        // the smallest size the codec offers that still covers what the window needs
        const double need = (std::min)(static_cast<double>(wantWidth) / width, static_cast<double>(wantHeight) / height);
        if (need >= 0.5) return false; // less than half the work saved: decode it whole
        UINT w = static_cast<UINT>(width * need + 0.5), h = static_cast<UINT>(height * need + 0.5);
        if (w == 0) w = 1;
        if (h == 0) h = 1;
        WICPixelFormatGUID format = GUID_WICPixelFormat24bppBGR;
        if (FAILED(transform->GetClosestSize(&w, &h)) || w >= width || !SizeOk(w, h) || FAILED(transform->GetClosestPixelFormat(&format))) return false;
        com_ptr<IWICComponentInfo> info;
        UINT bits = 0;
        if (FAILED(wic->CreateComponentInfo(format, info.put()))) return false;
        const auto pixel = info.try_as<IWICPixelFormatInfo>();
        if (!pixel || FAILED(pixel->GetBitsPerPixel(&bits)) || bits == 0 || bits > 128) return false;
        const uint64_t wide = (static_cast<uint64_t>(w) * bits + 7) / 8; // in 64 bits: a wide picture times 128 bits doesn't fit in 32
        if (wide == 0 || wide * h > 0x7FFFFFFFull) return false;         // CopyPixels takes the buffer's size as a UINT
        const UINT stride = static_cast<UINT>(wide);
        std::vector<uint8_t> raw;
        try { raw.resize(static_cast<size_t>(stride) * h); }
        catch (const std::bad_alloc&) { return false; }
        if (FAILED(transform->CopyPixels(nullptr, w, h, &format, WICBitmapTransformRotate0, stride, static_cast<UINT>(raw.size()), raw.data()))) return false;
        com_ptr<IWICBitmap> bitmap;
        if (FAILED(wic->CreateBitmapFromMemory(w, h, format, stride, static_cast<UINT>(raw.size()), raw.data(), bitmap.put()))) return false;
        return CopyOut(wic.get(), bitmap.get(), w, h, out) == OpenError::None;
    }

    // ---------- orientation ----------
    namespace
    {
        // Each orientation as where a point (x, y) of the stored picture goes: x' = a x + c y (+ the size), y' = b x + d y (+ the size).
        struct Turn { int A, B, C, D; };
        const Turn Turns[9] = { { 1, 0, 0, 1 }, { 1, 0, 0, 1 }, { -1, 0, 0, 1 }, { -1, 0, 0, -1 }, { 1, 0, 0, -1 }, { 0, 1, 1, 0 }, { 0, 1, -1, 0 }, { 0, -1, -1, 0 }, { 0, -1, 1, 0 } };
        int Valid(int orientation) { return orientation >= 1 && orientation <= 8 ? orientation : 1; }
    }

    int ComposeOrientation(int orientation, int turns)
    {
        Turn t = Turns[Valid(orientation)];
        for (int i = ((turns % 4) + 4) % 4; i > 0; i--) t = { -t.B, t.A, -t.D, t.C }; // a quarter turn clockwise after it: (x, y) -> (-y, x)
        for (int o = 1; o <= 8; o++) if (Turns[o].A == t.A && Turns[o].B == t.B && Turns[o].C == t.C && Turns[o].D == t.D) return o;
        return 1;
    }

    void OrientedSize(int orientation, int width, int height, int& outWidth, int& outHeight)
    {
        const bool swap = Valid(orientation) >= 5;
        outWidth = swap ? height : width;
        outHeight = swap ? width : height;
    }

    void OrientMatrix(int orientation, int width, int height, float m[6])
    {
        const Turn t = Turns[Valid(orientation)];
        int w, h;
        OrientedSize(orientation, width, height, w, h);
        m[0] = static_cast<float>(t.A); m[1] = static_cast<float>(t.B); m[2] = static_cast<float>(t.C); m[3] = static_cast<float>(t.D);
        // a negative direction starts from the far edge
        m[4] = t.A < 0 || t.C < 0 ? static_cast<float>(w) : 0;
        m[5] = t.B < 0 || t.D < 0 ? static_cast<float>(h) : 0;
    }

    bool Orient(Picture& picture, int orientation)
    {
        orientation = Valid(orientation);
        if (orientation == 1 || picture.Pixels.empty()) return true;
        const Turn t = Turns[orientation];
        const int sw = picture.Width, sh = picture.Height;
        int dw, dh;
        OrientedSize(orientation, sw, sh, dw, dh);
        std::vector<uint32_t> turned;
        try { turned.resize(picture.Pixels.size()); }
        catch (const std::bad_alloc&) { return false; }
        const uint32_t* source = picture.Pixels.data();
        // stored pixel (x, y) goes to (a x + c y + ox, b x + d y + oy), the far edge being size - 1 for a pixel
        const int ox = t.A < 0 || t.C < 0 ? dw - 1 : 0, oy = t.B < 0 || t.D < 0 ? dh - 1 : 0;
        for (int y = 0; y < sh; y++)
        {
            const uint32_t* row = source + static_cast<size_t>(y) * sw;
            const int baseX = t.C * y + ox, baseY = t.D * y + oy;
            for (int x = 0; x < sw; x++)
                turned[static_cast<size_t>(t.B * x + baseY) * dw + static_cast<size_t>(t.A * x + baseX)] = row[x];
        }
        picture.Pixels.swap(turned);
        picture.Width = dw; picture.Height = dh;
        return true;
    }

    // ---------- writing ----------

    SaveFormat SaveFormatFor(Format original, bool& sameAsOriginal)
    {
        sameAsOriginal = true;
        switch (original)
        {
            case Format::Jpeg: return SaveFormat::Jpeg;
            case Format::Png: return SaveFormat::Png;
            case Format::Bmp: return SaveFormat::Bmp;
            case Format::Tiff: return SaveFormat::Tiff;
            default: sameAsOriginal = false; return SaveFormat::Png; // no encoder in Windows, or one that would lose the drawing (GIF's 256 colors)
        }
    }

    const wchar_t* SaveExtension(SaveFormat format)
    {
        static const wchar_t* const extensions[] = { L".jpg", L".png", L".bmp", L".tif" };
        return extensions[static_cast<int>(format)];
    }

    bool Encode(const uint32_t* pixels, int width, int height, bool alpha, SaveFormat format, const uint8_t* profileFrom, size_t profileSize, std::vector<uint8_t>& out)
    {
        out.clear();
        if (!pixels || width <= 0 || height <= 0 || !SizeOk(static_cast<UINT>(width), static_cast<UINT>(height))) return false;
        const auto wic = Factory();
        if (!wic) return false;
        const GUID container = format == SaveFormat::Jpeg ? GUID_ContainerFormatJpeg : format == SaveFormat::Bmp ? GUID_ContainerFormatBmp : format == SaveFormat::Tiff ? GUID_ContainerFormatTiff : GUID_ContainerFormatPng;
        com_ptr<IStream> memory;
        com_ptr<IWICBitmapEncoder> encoder;
        com_ptr<IWICBitmapFrameEncode> frame;
        com_ptr<IPropertyBag2> options;
        if (FAILED(CreateStreamOnHGlobal(nullptr, TRUE, memory.put())) || FAILED(wic->CreateEncoder(container, nullptr, encoder.put())) ||
            FAILED(encoder->Initialize(memory.get(), WICBitmapEncoderNoCache)) || FAILED(encoder->CreateNewFrame(frame.put(), options.put()))) return false;
        if (format == SaveFormat::Jpeg && options)
        {
            PROPBAG2 name{};
            wchar_t quality[] = L"ImageQuality";
            name.pstrName = quality;
            VARIANT value;
            VariantInit(&value);
            value.vt = VT_R4; value.fltVal = 0.95f;
            options->Write(1, &name, &value);
        }
        // transparency is written where the format has it and the picture uses it; otherwise three bytes a pixel
        WICPixelFormatGUID target = alpha && (format == SaveFormat::Png || format == SaveFormat::Tiff) ? GUID_WICPixelFormat32bppBGRA : GUID_WICPixelFormat24bppBGR;
        if (FAILED(frame->Initialize(options.get())) || FAILED(frame->SetSize(static_cast<UINT>(width), static_cast<UINT>(height))) || FAILED(frame->SetPixelFormat(&target))) return false;
        // the original's decoder and its color contexts live until the file is written: the encoder reads the profile then
        com_ptr<IWICBitmapDecoder> decoder;
        com_ptr<IWICBitmapFrameDecode> source;
        std::vector<com_ptr<IWICColorContext>> contexts;
        std::vector<uint8_t> clean;
        if (profileFrom && profileSize > 0 && profileSize <= MaxFileBytes)
        {
            // the original's color profile and nothing else of it: without the profile the same numbers would be other colors.
            // Read from the original without its metadata where that can be taken out: Windows gives no profile at all for a
            // file whose XMP it can't parse.
            if (Strip(profileFrom, profileSize, clean) == StripResult::Ok) { profileFrom = clean.data(); profileSize = clean.size(); }
            UINT count = 0;
            if (SUCCEEDED(OpenDecoder(wic.get(), profileFrom, profileSize, decoder)) && SUCCEEDED(decoder->GetFrame(0, source.put())) && SUCCEEDED(source->GetColorContexts(0, nullptr, &count)) && count > 0 && count <= 8)
            {
                contexts.resize(count);
                std::vector<IWICColorContext*> raw(count);
                bool made = true;
                for (UINT i = 0; i < count; i++) { made = made && SUCCEEDED(wic->CreateColorContext(contexts[i].put())); raw[i] = contexts[i].get(); }
                UINT got = 0;
                if (made && SUCCEEDED(source->GetColorContexts(count, raw.data(), &got)))
                {
                    // only real profiles: "the EXIF says sRGB" would be written back as an EXIF block
                    std::vector<IWICColorContext*> profiles;
                    for (UINT i = 0; i < got && i < count; i++)
                    {
                        WICColorContextType type = WICColorContextUninitialized;
                        if (SUCCEEDED(raw[i]->GetType(&type)) && type == WICColorContextProfile) profiles.push_back(raw[i]);
                    }
                    if (!profiles.empty()) frame->SetColorContexts(static_cast<UINT>(profiles.size()), profiles.data());
                }
            }
        }
        com_ptr<IWICBitmap> bitmap;
        com_ptr<IWICBitmapSource> converted;
        const size_t bytes = static_cast<size_t>(width) * height * 4;
        if (FAILED(wic->CreateBitmapFromMemory(static_cast<UINT>(width), static_cast<UINT>(height), GUID_WICPixelFormat32bppPBGRA, static_cast<UINT>(width) * 4, static_cast<UINT>(bytes),
                                               reinterpret_cast<BYTE*>(const_cast<uint32_t*>(pixels)), bitmap.put())) ||
            FAILED(WICConvertBitmapSource(target, bitmap.get(), converted.put())) || FAILED(frame->WriteSource(converted.get(), nullptr)) ||
            FAILED(frame->Commit()) || FAILED(encoder->Commit())) return false;
        STATSTG stat{};
        HGLOBAL global = nullptr;
        if (FAILED(memory->Stat(&stat, STATFLAG_NONAME)) || FAILED(GetHGlobalFromStream(memory.get(), &global)) || stat.cbSize.QuadPart == 0 || stat.cbSize.QuadPart > static_cast<LONGLONG>(MaxFileBytes)) return false;
        const void* written = GlobalLock(global);
        if (!written) return false;
        bool ok = true;
        try { out.assign(static_cast<const uint8_t*>(written), static_cast<const uint8_t*>(written) + static_cast<size_t>(stat.cbSize.QuadPart)); }
        catch (const std::bad_alloc&) { ok = false; }
        GlobalUnlock(global);
        return ok;
    }

    // ---------- animated GIF ----------

    struct Animation::State
    {
        std::vector<uint8_t> Bytes; // the file, the animation's own copy: the decoder reads frames from it for as long as it plays
        com_ptr<IWICImagingFactory> Wic;
        com_ptr<IWICBitmapDecoder> Decoder;
        std::vector<uint32_t> Canvas, Before, Frame;
        int Width = 0, Height = 0;
        UINT Frames = 0, Index = 0, Disposal = 0;
        Rect Last;
    };

    Animation::Animation() : _state(new State()) {}
    Animation::~Animation() { Close(); delete _state; }
    int Animation::Width() const { return _state->Width; }
    int Animation::Height() const { return _state->Height; }
    unsigned Animation::Frames() const { return _state->Frames; }
    const uint32_t* Animation::Pixels() const { return _state->Canvas.data(); }

    bool Animation::Open(const uint8_t* data, size_t size)
    {
        State& s = *_state;
        Close();
        if (!data || size == 0 || size > MaxFileBytes || Sniff(data, size) != Format::Gif) return false;
        try { s.Bytes.assign(data, data + size); }
        catch (const std::bad_alloc&) { s = State(); return false; }
        s.Wic = Factory();
        if (!s.Wic || FAILED(OpenDecoder(s.Wic.get(), s.Bytes.data(), s.Bytes.size(), s.Decoder)) || FAILED(s.Decoder->GetFrameCount(&s.Frames)) || s.Frames < 2) { Close(); return false; }
        com_ptr<IWICMetadataQueryReader> global;
        s.Decoder->GetMetadataQueryReader(global.put());
        const UINT width = Query(global.get(), L"/logscrdesc/Width"), height = Query(global.get(), L"/logscrdesc/Height");
        global = nullptr; // it holds the decoder: gone before a Close() below frees the bytes
        if (!SizeOk(width, height)) { Close(); return false; }
        try { s.Canvas.assign(static_cast<size_t>(width) * height, 0); }
        catch (const std::bad_alloc&) { Close(); return false; }
        s.Width = static_cast<int>(width); s.Height = static_cast<int>(height);
        return true;
    }

    void Animation::Close()
    {
        _state->Decoder = nullptr; // before the bytes it reads from
        *_state = State();
    }

    unsigned Animation::Next()
    {
        State& s = *_state;
        if (!s.Decoder || s.Canvas.empty()) return 0;
        const Rect whole{ 0, 0, s.Width, s.Height };
        // what the frame before asked for once its time was up: leave it (1), clear its rectangle (2) or put back what was under it (3)
        if (s.Index == 0) std::fill(s.Canvas.begin(), s.Canvas.end(), 0u);
        else if (s.Disposal == 2) { for (int y = s.Last.Top; y < s.Last.Bottom; y++) std::fill_n(s.Canvas.begin() + static_cast<size_t>(y) * s.Width + s.Last.Left, s.Last.Width(), 0u); }
        else if (s.Disposal == 3 && s.Before.size() == s.Canvas.size()) s.Canvas = s.Before;
        com_ptr<IWICBitmapFrameDecode> frame;
        com_ptr<IWICMetadataQueryReader> meta;
        UINT fw = 0, fh = 0;
        if (FAILED(s.Decoder->GetFrame(s.Index, frame.put())) || FAILED(frame->GetSize(&fw, &fh)) || !SizeOk(fw, fh)) return 0;
        frame->GetMetadataQueryReader(meta.put());
        const int left = static_cast<int>(Query(meta.get(), L"/imgdesc/Left")), top = static_cast<int>(Query(meta.get(), L"/imgdesc/Top"));
        const UINT delay = Query(meta.get(), L"/grctlext/Delay"), disposal = Query(meta.get(), L"/grctlext/Disposal");
        const Rect area = Rect{ left, top, left + static_cast<int>((std::min)(fw, 0xFFFFu)), top + static_cast<int>((std::min)(fh, 0xFFFFu)) }.Intersect(whole);
        Picture picture;
        if (CopyOut(s.Wic.get(), frame.get(), fw, fh, picture) != OpenError::None) return 0;
        try { if (disposal == 3) s.Before = s.Canvas; }
        catch (const std::bad_alloc&) { s.Before.clear(); }
        for (int y = area.Top; y < area.Bottom; y++)
        {
            const uint32_t* from = picture.Pixels.data() + static_cast<size_t>(y - top) * fw + static_cast<size_t>(area.Left - left);
            uint32_t* to = s.Canvas.data() + static_cast<size_t>(y) * s.Width + area.Left;
            for (int x = 0; x < area.Width(); x++)
            {
                const uint32_t p = from[x], a = p >> 24;
                if (a == 255) to[x] = p;
                else if (a != 0)
                {
                    // premultiplied "over": the frame's pixel plus what shows through it
                    const uint32_t under = to[x], keep = 255 - a;
                    uint32_t result = 0;
                    for (int shift = 0; shift < 32; shift += 8) result |= (std::min)(255u, ((p >> shift) & 0xFF) + (((under >> shift) & 0xFF) * keep + 127) / 255) << shift;
                    to[x] = result;
                }
            }
        }
        s.Last = area.Empty() ? Rect{} : area;
        s.Disposal = disposal;
        s.Index = (s.Index + 1) % s.Frames;
        return delay < 2 ? 100 : delay * 10; // hundredths of a second; 0 and 1 mean "as fast as possible", shown at a tenth as browsers do
    }

    // ---------- the view ----------

    float FitScale(int pictureWidth, int pictureHeight, float viewWidth, float viewHeight)
    {
        if (pictureWidth <= 0 || pictureHeight <= 0 || !(viewWidth > 0) || !(viewHeight > 0)) return 1;
        return (std::min)(viewWidth / pictureWidth, viewHeight / pictureHeight);
    }

    View Clamp(View view, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight)
    {
        const float w = pictureWidth * view.Scale, h = pictureHeight * view.Scale;
        view.X = w <= viewWidth ? (viewWidth - w) / 2 : (std::min)(0.0f, (std::max)(viewWidth - w, view.X));
        view.Y = h <= viewHeight ? (viewHeight - h) / 2 : (std::min)(0.0f, (std::max)(viewHeight - h, view.Y));
        return view;
    }

    View FitView(int pictureWidth, int pictureHeight, float viewWidth, float viewHeight)
    {
        View view;
        view.Scale = (std::min)(1.0f, FitScale(pictureWidth, pictureHeight, viewWidth, viewHeight));
        return Clamp(view, pictureWidth, pictureHeight, viewWidth, viewHeight);
    }

    View ZoomAt(View view, float factor, float atX, float atY, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight)
    {
        if (!(factor > 0) || !(view.Scale > 0)) return view;
        const float least = (std::min)(1.0f, FitScale(pictureWidth, pictureHeight, viewWidth, viewHeight));
        float scale = (std::min)(MaxZoom, (std::max)(least, view.Scale * factor));
        if ((view.Scale < 1 && scale > 1) || (view.Scale > 1 && scale < 1)) scale = 1; // the wheel stops at the real size on its way through
        // the point of the picture under the mouse stays under it
        const float px = (atX - view.X) / view.Scale, py = (atY - view.Y) / view.Scale;
        view.Scale = scale;
        view.X = atX - px * scale;
        view.Y = atY - py * scale;
        return Clamp(view, pictureWidth, pictureHeight, viewWidth, viewHeight);
    }

    const std::vector<std::wstring>& Extensions()
    {
        static const std::vector<std::wstring> list{ L".jpg", L".jpeg", L".jpe", L".jfif", L".png", L".gif", L".bmp", L".dib", L".tif", L".tiff", L".webp", L".heic", L".heif", L".avif", L".ico", L".jxr", L".wdp" };
        return list;
    }

    bool ListedExtension(const std::wstring& name)
    {
        const size_t dot = name.find_last_of(L'.');
        if (dot == std::wstring::npos || name.find_first_of(L"\\/", dot) != std::wstring::npos) return false;
        std::wstring extension = name.substr(dot);
        for (wchar_t& c : extension) if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
        const auto& list = Extensions();
        return std::find(list.begin(), list.end(), extension) != list.end();
    }
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
namespace
{
    struct Com
    {
        HRESULT Hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        ~Com() { if (SUCCEEDED(Hr)) CoUninitialize(); }
    };
}

extern "C" int KosPhotosDecode(const unsigned char* data, int size, int frame, unsigned* pixels, int capacity, int* info)
{
    const Com com;
    KosPhotos::Picture p;
    const auto e = KosPhotos::Decode(data, size < 0 ? 0 : static_cast<size_t>(size), static_cast<unsigned>(frame), p);
    if (info) { info[0] = p.Width; info[1] = p.Height; info[2] = static_cast<int>(p.Frames); info[3] = p.Alpha ? 1 : 0; }
    if (e == KosPhotos::OpenError::None && pixels && static_cast<size_t>(capacity) >= p.Pixels.size()) memcpy(pixels, p.Pixels.data(), p.Pixels.size() * 4);
    return static_cast<int>(e);
}

extern "C" int KosPhotosPreview(const unsigned char* data, int size, int wantWidth, int wantHeight, int* info)
{
    const Com com;
    KosPhotos::Picture p;
    int fw = 0, fh = 0;
    const bool ok = KosPhotos::DecodePreview(data, size < 0 ? 0 : static_cast<size_t>(size), wantWidth, wantHeight, p, fw, fh);
    if (info) { info[0] = p.Width; info[1] = p.Height; info[2] = fw; info[3] = fh; }
    return ok ? 1 : 0;
}

extern "C" int KosPhotosEncode(const unsigned* pixels, int width, int height, int alpha, int format, const unsigned char* profileFrom, int profileSize, unsigned char* out, int capacity)
{
    const Com com;
    std::vector<uint8_t> bytes;
    if (format < 0 || format > 3 || !KosPhotos::Encode(pixels, width, height, alpha != 0, static_cast<KosPhotos::SaveFormat>(format), profileFrom, profileSize < 0 ? 0 : static_cast<size_t>(profileSize), bytes)) return 0;
    if (!out || capacity < 0 || bytes.size() > static_cast<size_t>(capacity)) return -1;
    memcpy(out, bytes.data(), bytes.size());
    return static_cast<int>(bytes.size());
}

extern "C" int KosPhotosSaveFormat(int format, int* same)
{
    bool s = false;
    const auto f = KosPhotos::SaveFormatFor(format >= 0 && format <= static_cast<int>(KosPhotos::Format::Ico) ? static_cast<KosPhotos::Format>(format) : KosPhotos::Format::Unknown, s);
    if (same) *same = s ? 1 : 0;
    return static_cast<int>(f);
}

extern "C" int KosPhotosCompose(int orientation, int turns) { return KosPhotos::ComposeOrientation(orientation, turns); }

extern "C" int KosPhotosOrient(const unsigned* pixels, int width, int height, int orientation, unsigned* out, int* outSize)
{
    KosPhotos::Picture p;
    p.Width = width; p.Height = height;
    p.Pixels.assign(pixels, pixels + static_cast<size_t>(width) * height);
    if (!KosPhotos::Orient(p, orientation)) return 0;
    memcpy(out, p.Pixels.data(), p.Pixels.size() * 4);
    outSize[0] = p.Width; outSize[1] = p.Height;
    return 1;
}

extern "C" void KosPhotosOrientMatrix(int orientation, int width, int height, float* m) { KosPhotos::OrientMatrix(orientation, width, height, m); }

extern "C" int KosPhotosAnimation(const unsigned char* data, int size, int* info, unsigned* delays, unsigned* pixels, int capacity)
{
    const Com com;
    KosPhotos::Animation animation;
    // Opened from a copy that is wiped before any frame is asked for: the app replaces the file's bytes while a GIF plays (metadata
    // removed over the original), and an animation that read its frames from the caller's memory read freed memory there. Wiped, not
    // freed, so that losing the animation's own copy fails the tests instead of crashing them.
    std::vector<unsigned char> gone(data, data + (data && size > 0 ? size : 0));
    const bool open = animation.Open(gone.data(), gone.size());
    std::fill(gone.begin(), gone.end(), static_cast<unsigned char>(0));
    if (!open) return 0;
    const size_t frame = static_cast<size_t>(animation.Width()) * animation.Height();
    if (info) { info[0] = animation.Width(); info[1] = animation.Height(); info[2] = static_cast<int>(animation.Frames()); }
    for (unsigned i = 0; i < animation.Frames(); i++)
    {
        const unsigned delay = animation.Next();
        if (delay == 0) return 0;
        if (delays) delays[i] = delay;
        if (pixels && static_cast<size_t>(capacity) >= (i + 1) * frame) memcpy(pixels + i * frame, animation.Pixels(), frame * 4);
    }
    return 1;
}

extern "C" void KosPhotosView(int what, float* view, const float* args, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight)
{
    KosPhotos::View v{ view[0], view[1], view[2] };
    if (what == 0) v = KosPhotos::FitView(pictureWidth, pictureHeight, viewWidth, viewHeight);
    else if (what == 1) v = KosPhotos::Clamp(v, pictureWidth, pictureHeight, viewWidth, viewHeight);
    else v = KosPhotos::ZoomAt(v, args[0], args[1], args[2], pictureWidth, pictureHeight, viewWidth, viewHeight);
    view[0] = v.Scale; view[1] = v.X; view[2] = v.Y;
}

extern "C" int KosPhotosListed(const wchar_t* name) { return name && KosPhotos::ListedExtension(name) ? 1 : 0; }
#endif
