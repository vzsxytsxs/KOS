#pragma once
// The notice inside the window of KOS Photos and KOS Video (these apps' "toast"): what a button did goes here, never to a dialog.
// One at a time, at the bottom of the window, gone by itself; an error stays longer. The window keeps one Toast, calls Show, repaints
// while Visible() (a timer of its own) and calls DrawToast last in its paint.
#include <string>
#include <algorithm>
#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>
#include "Theme.h"

namespace KosMedia
{
    struct Toast
    {
        std::wstring Text;
        bool Error = false;
        ULONGLONG Until = 0; // GetTickCount64 at which it goes away

        void Show(std::wstring text, bool error = false)
        {
            Text = std::move(text);
            Error = error;
            Until = GetTickCount64() + (error ? 8000 : 4000);
        }
        void Hide() { Until = 0; }
        bool Visible() const { return !Text.empty() && GetTickCount64() < Until; }
    };

    /// Draws the notice centered near the bottom of a client area (DIPs), wrapped to at most 560 wide. format: the app's text format
    /// (its alignment and wrapping are left alone: the layout made here has its own). Returns where it was drawn (empty when hidden).
    inline D2D1_RECT_F DrawToast(ID2D1RenderTarget* rt, IDWriteFactory* dw, IDWriteTextFormat* format, ID2D1SolidColorBrush* brush, const Toast& toast, D2D1_SIZE_F client)
    {
        if (!rt || !dw || !format || !brush || !toast.Visible()) return {};
        const float padX = 16, padY = 10, bottom = 24;
        const float maxWidth = (std::max)(80.0f, (std::min)(560.0f, client.width - 48) - padX * 2);
        IDWriteTextLayout* layout = nullptr;
        if (FAILED(dw->CreateTextLayout(toast.Text.c_str(), static_cast<UINT32>(toast.Text.size()), format, maxWidth, 400, &layout)) || !layout) return {};
        layout->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
        layout->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
        layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
        DWRITE_TEXT_METRICS m{};
        layout->GetMetrics(&m);
        const float width = m.width + padX * 2, height = m.height + padY * 2;
        const float left = (std::max)(0.0f, (client.width - width) / 2), top = (std::max)(0.0f, client.height - bottom - height);
        const D2D1_RECT_F box{ left, top, left + width, top + height };
        brush->SetOpacity(0.96f);
        brush->SetColor(D2D1::ColorF(Theme::S2));
        rt->FillRoundedRectangle(D2D1::RoundedRect(box, 8, 8), brush);
        brush->SetOpacity(1);
        brush->SetColor(D2D1::ColorF(Theme::Light));
        rt->DrawTextLayout({ left + padX, top + padY }, layout, brush);
        layout->Release();
        return box;
    }
}
