#pragma once
// Couch mode's drawing: a scene (the state at one moment) onto any Direct2D target, in the preview's own units (a screen 1080 high,
// scaled by the real height). The window and a PNG are drawn by the same code: the PNG is what the tests measure and what is put
// beside the preview.
#include <functional>
#include <initializer_list>
#include <memory>
#include <string>
#include <vector>
#include "CouchCore.h"

struct ID2D1RenderTarget;
struct ID2D1Factory;

namespace KosCouch
{
    /// What the mouse can press, as drawn: the part, its index and where it is, in pixels.
    enum class Part { Tab, HeroButton, Filter, Cover, PageButton, Control, NoticeButton, Capture, Key };
    struct Box { Part What; int Index; float Left, Top, Right, Bottom; bool Focus; };

    struct Scene
    {
        const State* S = nullptr;
        /// The target's size in pixels.
        float Width = 1920, Height = 1080;
        /// How far the games page is pushed up now, in the preview's units (ScrollY when nothing moves).
        float Scroll = 0;
        /// How far each move is, 0 to 1, in Moved's order (the page's push is Scroll, above): all over until the window says
        /// otherwise, which is the scene at rest.
        float Moves[static_cast<int>(Moved::Count)];
        /// The glow the backdrop is changing from (Motion's): that game's id, and how strong it was.
        std::wstring BehindFrom;
        float GlowFrom = 0;
        /// How far the scene has gone away after Play: 0 all there, 1 dark.
        float Leaving = 0;
        std::wstring Toast, Clock;
        /// A notice in the corner (phase 26d; empty: none), and how dark the window is over everything (0 none, 1 fully: idle).
        std::wstring Corner;
        float Dim = 0;
        /// Now (Unix seconds) and the local time's minutes east of UTC, for "yesterday" and "running for".
        long long Now = 0;
        int Offset = 0;
        Scene() { for (auto& move : Moves) move = 1; }
    };

    /// A file couch mode may open for its picture or play: a full local path (never a network one), one of these extensions,
    /// under this size.
    bool LocalFile(const std::wstring& path, std::initializer_list<const wchar_t*> extensions, unsigned long long under);

    class Painter
    {
    public:
        Painter();
        ~Painter();
        /// The Direct2D factory the targets must come from.
        ID2D1Factory* Factory() const;
        /// Draws the scene between the caller's BeginDraw and EndDraw. The covers it decodes belong to this target: Drop before the
        /// target is released.
        void Draw(ID2D1RenderTarget* target, const Scene& scene, std::vector<Box>* boxes = nullptr);
        /// Forgets the target and its pictures (a hidden window keeps none).
        void Drop();
        /// From here on the captures' thumbnails are made on a thread of their own, and ready is called on it when one can be drawn
        /// (the window draws again). Without this they are made as they are drawn: the tests' PNG has them all.
        void Loaded(std::function<void()> ready);
        /// The scene as a PNG file of Width x Height; false when anything failed.
        bool Png(const Scene& scene, const std::wstring& path, std::vector<Box>* boxes = nullptr);
    private:
        struct Impl;
        std::unique_ptr<Impl> impl_;
    };
}
