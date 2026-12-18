#pragma once
// KOS Photos' logic without a window: what a file carries besides its picture and how to take it out (Meta.cpp), the drawing mode's
// marks and their pixels (Draw.cpp), opening and writing pictures through Windows' own codecs (Codec.cpp) and the view's arithmetic.
// KosPhotos.exe links it; KosPhotosCore.dll (build.cmd) exports the C functions at the end so the xUnit tests can call them.
//
// A photo from the internet is untrusted input. Windows' codecs (WIC) decode the pixels; the code here only walks containers (JPEG
// segments, PNG chunks, GIF blocks, WebP chunks, TIFF directories), and every size and offset it reads is checked against the end
// of the buffer before it is used. Limits are checked before anything is allocated.
#include <cstdint>
#include <string>
#include <vector>

namespace KosPhotos
{
    // ---------- limits ----------
    /// A file bigger than this isn't read (a photo is read whole into memory once: the codec and the metadata walk share the bytes).
    constexpr uint64_t MaxFileBytes = 1ull << 30;
    /// A picture declaring more pixels than this isn't decoded (4 bytes a pixel: 1 GB at the limit), whatever the file's size.
    constexpr uint64_t MaxPixels = 256ull * 1000 * 1000;
    /// The drawing mode keeps a second copy of the pixels, so it stops earlier.
    constexpr uint64_t MaxDrawPixels = 100ull * 1000 * 1000;
    /// A walk that finds more pieces than this gives up (a real photo has dozens; a hostile one repeats a tiny block to the limit).
    constexpr size_t MaxPieces = 65536;
    /// The metadata found is listed up to this many entries; the rest are only counted.
    constexpr size_t MaxItems = 128;

    // ---------- metadata ----------
    enum class Format { Unknown, Jpeg, Png, Gif, Webp, Bmp, Tiff, Heif, Avif, Ico };
    /// By the file's first bytes, never its name.
    Format Sniff(const uint8_t* data, size_t size);
    const wchar_t* FormatName(Format format);

    enum class MetaKind
    {
        Exif,         // the EXIF block: Bytes its size, Value its number of fields
        Camera, Date, Gps, Software, Author, Thumbnail, // what was read out of it (Thumbnail: also JFIF's own)
        Orientation,  // kept: the one EXIF field that says which way is up, alone in a block of its own
        ColorProfile, // kept: removing it would change the colors
        Xmp, Iptc, Comment,
        Text, Time,   // PNG: a text chunk (Value: its keyword), the last-modified chunk
        Trailing,     // bytes after the picture's end (a second picture, a video clip, anything)
        Other,        // anything else that isn't the picture (Value: its name)
    };
    const wchar_t* KindName(MetaKind kind);

    struct MetaItem
    {
        MetaKind Kind;
        std::wstring Value; // text from the file: control characters removed, at most 120 characters
        uint64_t Bytes;
        bool Kept;          // true: it stays when the metadata is removed (and the info panel says so)
    };

    enum class Support
    {
        Yes,         // every piece is understood: what Strip writes has the picture and nothing else
        NoMetadata,  // the format holds none (BMP, ICO)
        Unsupported, // a format, or a structure in it, this code doesn't take apart: nothing is removed rather than guessed
        Damaged,     // sizes that don't add up, a missing end: the file isn't what it says
    };

    struct MetaReport
    {
        Format Format = Format::Unknown;
        Support Support = Support::Unsupported;
        std::vector<MetaItem> Items;
        size_t MoreItems = 0;  // found beyond MaxItems (all removable)
        int Orientation = 0;   // the EXIF orientation (JPEG, PNG, WebP, TIFF), 1 to 8; 0 when the file has none
        /// Whether Strip would take anything out.
        bool Removable() const;
    };

    /// What the file has besides its picture. Never throws on bad input: a file it can't follow is Damaged or Unsupported.
    MetaReport Scan(const uint8_t* data, size_t size);

    enum class StripResult { Ok = 0, Nothing = 1, Unsupported = 2, Damaged = 3 };
    /// The file without its metadata, the picture's own bytes copied as they are (nothing is decoded or re-encoded). What stays: the
    /// color profile, and where the EXIF turned the picture, a new EXIF block holding only that orientation, so the photo looks
    /// the same. Ok only when a scan of the result finds nothing left to remove.
    StripResult Strip(const uint8_t* data, size_t size, std::vector<uint8_t>& out);

    /// The EXIF block Strip leaves for an orientation of 2 to 8: the segment's payload ("Exif\0\0" and a directory of one field).
    std::vector<uint8_t> OrientationExif(int orientation);

    // ---------- drawing ----------
    // The drawing mode's tools are the screenshot editor's (governor\src\KosGovernor.Core\Screenshot\ShotDrawing.cs), ported: the same
    // widths, colors, arrow head and marker opacity, drawn the same way in software onto the picture's own pixels (DrawingParityTests
    // holds the two together), plus an eraser. A mark carries a scale: the picture's pixels for one pixel of the screen when the photo
    // is fit to the window, so a stroke on a big photo looks on screen like the screenshot editor's.
    enum class Tool { None, Pen, Line, Arrow, Rectangle, Marker, Text, Eraser };
    constexpr int LineWidth = 3, MarkerWidth = 18, ArrowHead = 18, TextHeight = 22;
    /// The eraser's width: eight pen widths, enough to rub out a word in one pass and still follow an edge.
    constexpr int EraserWidth = 24;
    constexpr uint8_t MarkerAlpha = 110;
    inline const uint32_t Palette[] = { 0xE53935, 0xFDD835, 0x43A047, 0x1E88E5, 0xFFFFFF, 0x000000 };
    constexpr uint32_t EraserColor = 0xFFFFFF; // it paints white over whatever is under it: the photo and the marks

    struct Point { int X, Y; };
    struct Rect
    {
        int Left = 0, Top = 0, Right = 0, Bottom = 0; // Right and Bottom exclusive
        int Width() const { return Right - Left; }
        int Height() const { return Bottom - Top; }
        bool Empty() const { return Width() <= 0 || Height() <= 0; }
        Rect Intersect(const Rect& o) const;
        Rect Union(const Rect& o) const;
    };

    /// One drawing: points in the picture's pixels, a 0xRRGGBB color, the text of a Text mark, and the scale it was made at.
    struct Mark
    {
        KosPhotos::Tool Tool = Tool::None;
        uint32_t Color = 0;
        std::vector<Point> Points;
        std::wstring Text;
        float Scale = 1;
    };

    /// A base size at a scale, in pixels: never less than 1.
    int Scaled(int base, float scale);
    /// The stroke's width in pixels: the marker's, the eraser's or the line's, at the mark's scale.
    int Thickness(Tool tool, float scale);
    /// The scale a new mark gets: the picture's pixels per screen pixel when the picture is fit to a view of this size (never under 1:
    /// a small picture shown enlarged is drawn on as it is).
    float MarkScale(int pictureWidth, int pictureHeight, int viewWidth, int viewHeight);
    /// One side of an arrow head: 25 degrees off the shaft, back from the tip.
    Point Head(Point from, Point tip, int side, int length);
    /// Draws a mark onto 32-bit pixels (top row first), a Text mark with Windows' text drawing. The marker blends once per pixel, so
    /// its strokes don't darken where they cross. Returns the rectangle that changed.
    Rect Draw(uint32_t* pixels, int width, int height, const Mark& mark);

    /// A pen, marker or eraser stroke while it is drawn: each point adds a segment and colors only the pixels it newly covers. The
    /// pixels end up exactly as Draw of the whole stroke.
    class LiveStroke
    {
    public:
        LiveStroke(int width, int height, Tool tool, uint32_t color, float scale);
        ~LiveStroke();
        LiveStroke(const LiveStroke&) = delete;
        LiveStroke& operator=(const LiveStroke&) = delete;
        Rect Add(uint32_t* pixels, Point p);
    private:
        struct State;
        State* _state;
    };

    /// The picture being drawn on: the pixels as they were, the pixels with the marks, and the marks in order. Undo takes the last one
    /// off (an eraser stroke like any other) and draws the rest again from the untouched pixels.
    class Canvas
    {
    public:
        /// Copies the pixels twice. False when there is no memory for that (the canvas stays empty).
        bool Start(const uint32_t* pixels, int width, int height);
        void Clear();
        bool Empty() const { return _width == 0; }
        int Width() const { return _width; }
        int Height() const { return _height; }
        uint32_t* Pixels() { return _work.data(); }
        const std::vector<Mark>& Marks() const { return _marks; }
        /// Adds a finished mark. drawn: its pixels are there already (a live stroke put them).
        Rect Add(Mark mark, bool drawn = false);
        bool Undo();
        void Redraw();
    private:
        int _width = 0, _height = 0;
        std::vector<uint32_t> _original, _work;
        std::vector<Mark> _marks;
    };

    // ---------- pictures through Windows' codecs ----------
    enum class OpenError
    {
        None = 0, NotFound, Denied, Empty, TooBigFile,
        NoCodec,       // Windows on this PC has no decoder for the format
        Damaged,       // the decoder gave up on the file
        TooManyPixels, // the picture declares more than MaxPixels
        NoMemory, Failed,
    };

    struct Picture
    {
        int Width = 0, Height = 0;
        std::vector<uint32_t> Pixels; // 32-bit BGRA, premultiplied, top row first
        unsigned Frames = 1;
        bool Alpha = false;           // the file's own pixel format has transparency
        long Code = 0;                // Windows' error when decoding failed
    };

    /// Reads a whole file, refusing one over MaxFileBytes before allocating.
    OpenError ReadWhole(const std::wstring& path, std::vector<uint8_t>& bytes);
    /// Decodes one frame. The size is checked against MaxPixels before any pixel is allocated. Needs COM on the calling thread.
    OpenError Decode(const uint8_t* data, size_t size, unsigned frame, Picture& out);
    /// A quick smaller decode for the first paint, where the codec can do it while decoding (JPEG: 1/2, 1/4 or 1/8): no smaller
    /// than the picture fit to wantWidth x wantHeight. fullWidth/fullHeight: the real size. False: decode it whole instead.
    bool DecodePreview(const uint8_t* data, size_t size, int wantWidth, int wantHeight, Picture& out, int& fullWidth, int& fullHeight);

    /// EXIF's orientation after turning the picture a quarter turn clockwise `turns` times.
    int ComposeOrientation(int orientation, int turns);
    /// The picture's size once an orientation is applied (5 to 8 swap width and height).
    void OrientedSize(int orientation, int width, int height, int& outWidth, int& outHeight);
    /// The picture's pixels with an orientation (1 to 8) applied. False when there is no memory for the copy.
    bool Orient(Picture& picture, int orientation);
    /// Where a point of the stored picture lands once oriented, as an affine matrix: x' = m[0]x + m[2]y + m[4], y' = m[1]x + m[3]y + m[5].
    void OrientMatrix(int orientation, int width, int height, float m[6]);

    /// The formats the drawing is saved in: the original's when Windows has an encoder that keeps it whole, else PNG.
    enum class SaveFormat { Jpeg, Png, Bmp, Tiff };
    SaveFormat SaveFormatFor(Format original, bool& sameAsOriginal);
    const wchar_t* SaveExtension(SaveFormat format);
    /// Encodes pixels (premultiplied BGRA) as a new file in memory. Nothing of the original goes in except its color profile
    /// (read from profileFrom, the original file's bytes; may be null): no EXIF, no XMP, no comment. JPEG at quality 95.
    bool Encode(const uint32_t* pixels, int width, int height, bool alpha, SaveFormat format, const uint8_t* profileFrom, size_t profileSize, std::vector<uint8_t>& out);

    /// An animated GIF, one composed frame at a time (frames are decoded as they are shown, never all at once).
    class Animation
    {
    public:
        Animation();
        ~Animation();
        Animation(const Animation&) = delete;
        Animation& operator=(const Animation&) = delete;
        /// The animation keeps its own copy of data (the caller's may go). False when it isn't an animation (one frame) or can't be read.
        bool Open(const uint8_t* data, size_t size);
        void Close();
        int Width() const;
        int Height() const;
        unsigned Frames() const;
        /// Composes the next frame (the first after Open, the first again after the last) and returns how long it shows, in
        /// milliseconds; 0 when it couldn't be decoded (the animation then stops on what it has).
        unsigned Next();
        const uint32_t* Pixels() const;
    private:
        struct State;
        State* _state;
    };

    // ---------- the view ----------
    /// Where the picture is in the window: the scale (window pixels per picture pixel) and the picture's top-left corner.
    struct View
    {
        float Scale = 1, X = 0, Y = 0;
    };
    constexpr float MaxZoom = 32;
    /// The scale that fits the whole picture in the window.
    float FitScale(int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    /// The view a picture opens with: fit to the window, but never enlarged past its real size; centered.
    View FitView(int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    /// Keeps the picture in the window: centered on an axis where it is smaller than the window, else with no gap at either edge.
    View Clamp(View view, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    /// Zooms by a factor around a point of the window (the mouse), between the fit scale (or 1 for a small picture) and MaxZoom.
    View ZoomAt(View view, float factor, float atX, float atY, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    /// Whether a file name's extension is one KOS Photos lists when it walks a folder.
    bool ListedExtension(const std::wstring& name);
    /// The extensions KOS Photos registers for "Open with", each with its dot, lower case.
    const std::vector<std::wstring>& Extensions();
}

#ifdef KOS_PHOTOS_EXPORTS // the tests' functions: KosPhotosCore.dll only, never KosPhotos.exe (shell\build.cmd)
extern "C"
{
    /// Lines of text: "format|support|orientation|more", then one "kind|kept|bytes|value" for each item. Returns the length, -1 when out is too small.
    __declspec(dllexport) int KosPhotosScan(const unsigned char* data, int size, wchar_t* out, int outLength);
    /// Returns the StripResult; outSize takes the result's size (also when capacity is too small: then -1 is returned).
    __declspec(dllexport) int KosPhotosStrip(const unsigned char* data, int size, unsigned char* out, int capacity, int* outSize);
    /// Draws one mark (not a Text one) onto pixels: xy holds count pairs. Returns the changed rectangle's area.
    __declspec(dllexport) int KosPhotosDrawMark(unsigned* pixels, int width, int height, int tool, unsigned color, const int* xy, int count, float scale, const wchar_t* text);
    /// The same stroke point by point (a LiveStroke), for the test that it gives Draw's pixels.
    __declspec(dllexport) void KosPhotosLiveStroke(unsigned* pixels, int width, int height, int tool, unsigned color, const int* xy, int count, float scale);
    __declspec(dllexport) void KosPhotosHead(int fromX, int fromY, int tipX, int tipY, int side, int length, int* out);
    __declspec(dllexport) int KosPhotosThickness(int tool, float scale);
    __declspec(dllexport) float KosPhotosMarkScale(int pictureWidth, int pictureHeight, int viewWidth, int viewHeight);
    __declspec(dllexport) void* KosPhotosCanvasNew(const unsigned* pixels, int width, int height);
    __declspec(dllexport) void KosPhotosCanvasAdd(void* canvas, int tool, unsigned color, const int* xy, int count, float scale, const wchar_t* text);
    __declspec(dllexport) int KosPhotosCanvasUndo(void* canvas);
    __declspec(dllexport) int KosPhotosCanvasMarks(void* canvas);
    __declspec(dllexport) void KosPhotosCanvasCopy(void* canvas, unsigned* pixels);
    __declspec(dllexport) void KosPhotosCanvasFree(void* canvas);
    /// Returns the OpenError; size takes width, height, frames, alpha.
    __declspec(dllexport) int KosPhotosDecode(const unsigned char* data, int size, int frame, unsigned* pixels, int capacity, int* info);
    __declspec(dllexport) int KosPhotosPreview(const unsigned char* data, int size, int wantWidth, int wantHeight, int* info);
    /// Returns the encoded size, 0 when it failed, -1 when capacity is too small.
    __declspec(dllexport) int KosPhotosEncode(const unsigned* pixels, int width, int height, int alpha, int format, const unsigned char* profileFrom, int profileSize, unsigned char* out, int capacity);
    __declspec(dllexport) int KosPhotosSaveFormat(int format, int* same);
    __declspec(dllexport) int KosPhotosCompose(int orientation, int turns);
    __declspec(dllexport) int KosPhotosOrient(const unsigned* pixels, int width, int height, int orientation, unsigned* out, int* outSize);
    __declspec(dllexport) void KosPhotosOrientMatrix(int orientation, int width, int height, float* m);
    /// An animation's frames composed in turn: info takes width, height, frames; delays and pixels (frames * width * height) may be null.
    __declspec(dllexport) int KosPhotosAnimation(const unsigned char* data, int size, int* info, unsigned* delays, unsigned* pixels, int capacity);
    /// what 0: FitView, 1: Clamp, 2: ZoomAt (factor, atX, atY in args). view: scale, x, y in and out.
    __declspec(dllexport) void KosPhotosView(int what, float* view, const float* args, int pictureWidth, int pictureHeight, float viewWidth, float viewHeight);
    __declspec(dllexport) int KosPhotosListed(const wchar_t* name);
}
#endif
