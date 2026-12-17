#pragma once
// KOS Video's playing: Windows' Media Engine decodes (on the GPU when it can) and hands each frame to a texture of the window.
// The engine is given an open file (a byte stream), never an address: nothing here resolves a URL, so nothing reaches the network.
// Everything that touches the engine is in this file and Player.cpp.
#include <d3d11.h>
#include <functional>

struct IMFMediaEngineEx;
struct IMFDXGIDeviceManager;

namespace KosVideo
{
    class Player
    {
    public:
        enum class Event
        {
            /// The size and the length are known.
            Ready,
            /// The first frame can be drawn.
            FirstFrame,
            Ended,
            /// code is the HRESULT. The video doesn't play (or stopped playing).
            Failed,
        };
        /// Called on one of the engine's threads, possibly after Close: it must capture nothing that can die (post a message to the window).
        using Notify = std::function<void(Event, long code)>;

        Player() = default;
        Player(const Player&) = delete;
        Player& operator=(const Player&) = delete;
        ~Player() { Close(); }

        /// Opens the file, paused or playing. `device` is the window's (made with video support). False: code is the HRESULT.
        /// What goes wrong later (no decoder, a damaged file) arrives as Event::Failed.
        bool Open(const wchar_t* path, ID3D11Device* device, bool play, Notify notify, long& code);
        void Close();
        bool IsOpen() const { return _engine != nullptr; }

        void Play();
        void Pause();
        bool Paused() const;
        bool Ended() const;
        /// Seconds. Length is 0 until Event::Ready.
        double Length() const;
        double Time() const;
        /// exact false: the nearest key frame, for dragging the bar (fast). True: that very frame.
        void Seek(double seconds, bool exact);
        /// The engine's own step, paused. Forward it is one frame. Back it moves a fixed 1/24 s whatever the video's rate:
        /// where the file's frame times are known, the window seeks into the frame before instead (VideoCore's StepBack).
        void Step(bool forward);
        /// The engine ignores an exact seek that moves less than this (100 ns units): measured, 15 ms does nothing and 16 ms does.
        static constexpr long long LeastSeek = 162'000;
        /// 0 to 1.
        void Volume(double volume);
        void Mute(bool mute);
        bool HasVideo() const;
        bool HasSound() const;
        /// The picture's size in pixels; false until Event::Ready (or when there is no video).
        bool Size(unsigned& width, unsigned& height) const;

        /// Whether a frame newer than the one last drawn is waiting. Asked once per screen refresh.
        bool NewFrame();
        /// Draws the current frame into `where` of `target` (the window's back buffer). Also right for a repaint while paused.
        bool Draw(ID3D11Texture2D* target, const RECT& where);

    private:
        IMFMediaEngineEx* _engine = nullptr;
        IMFDXGIDeviceManager* _manager = nullptr;
        bool _started = false;
    };

    /// The volume and mute the user left when the app last closed, for every video: HKEY_CURRENT_USER\<key>, DWORD VideoVolume
    /// (0 to 100) and DWORD VideoMuted (0 or 1). A value that is absent, of another type or out of range reads as the default:
    /// full volume, not muted.
    struct SavedVolume
    {
        double Volume = 1;
        bool Muted = false;
    };
    constexpr const wchar_t* VolumeKey = L"Software\\TheKOS\\Media";
    SavedVolume ReadVolume(const wchar_t* key = VolumeKey);
    /// The volume is kept in whole percents (clamped to 0-100). False when it couldn't be written.
    bool SaveVolume(const SavedVolume& saved, const wchar_t* key = VolumeKey);
}

// The test exports live in KosVideoCore.dll only (shell\build.cmd defines KOS_VIDEO_EXPORTS on its line): KosVideo.exe exports nothing.
#ifdef KOS_VIDEO_EXPORTS
extern "C"
{
    /// Test only: ReadVolume from HKEY_CURRENT_USER\<key> (never the app's own key: null or empty is refused with -1). The volume in percents,
    /// and in `muted` 1 or 0.
    __declspec(dllexport) int KosVideoReadVolume(const wchar_t* key, int* muted);
    /// Test only: SaveVolume to HKEY_CURRENT_USER\<key>. 1 or 0 (null or empty key: 0).
    __declspec(dllexport) int KosVideoSaveVolume(const wchar_t* key, double volume, int muted);
}
#endif
