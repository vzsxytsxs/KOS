// KOS OCR: reads the text in one picture, in a process of its own that KOS Engine starts for that picture and that ends right after.
// The engine (Native AOT, elevated) never loads the model: this runs as the signed-in user without administrator rights. Everything
// happens on this PC: this program opens no socket and makes no network call, writes no file and logs nothing.
// The reading is PP-OCRv5 mobile (det.onnx finds the lines, rec.onnx reads Latin letters) on ONNX Runtime, all beside this program
// (KOS\engine\ocr), pinned in manifests/dependencies.json ("engineOcr").
//   KosOcr.exe --in <pipe> --out <pipe>     two pipes the engine made (random names, only the user may open them)
//   in:  int32 width, int32 height, then width * height pixels of 4 bytes (B, G, R, unused), top row first
//   out: int32 length, then that many bytes of UTF-8 text, one line of the picture per line (0: no text found); -1: it failed
#define NOMINMAX
#include <windows.h>
#include <werapi.h>
#define ORT_API_MANUAL_INIT // the DLL is loaded by its full path below, never searched for
#include <onnxruntime_cxx_api.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <exception>
#include <fstream>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>

namespace
{
    constexpr int64_t MaxPixels = 40'000'000; // ScreenTextReader has both limits: the engine refuses first
    constexpr int MaxSide = 65'535;           // keeps every coordinate exact in a float, and the map of a very thin picture small
    constexpr double DetScale = 1.5;          // small interface text is found better enlarged (measured: 6 wrong letters in 3055, 36 at 1.0)
    constexpr int TileCore = 896, TileMargin = 64, LineHeight = 48, PieceWidth = 960; // a longer line is read in pieces (its time grows much faster than its length); shorter ones lost spaces
    constexpr float InkThreshold = 0.3f, BoxThreshold = 0.6f, Unclip = 1.5f; // the model's own inference.yml

    struct Picture { int W, H; std::vector<BYTE> Px; };
    struct Box { int L, T, R, B; };
    struct Piece { Box At; const char* Before; }; // what goes before its text: a line break, a space or nothing

    HANDLE OpenPipe(const std::wstring& name, DWORD access)
    {
        if (!name.starts_with(L"KOS-ocr-") || name.find_first_of(L"\\/") != std::wstring::npos) throw std::runtime_error("pipe name");
        // SECURITY_IDENTIFICATION: whoever answers can't act as this user.
        const HANDLE h = CreateFileW((L"\\\\.\\pipe\\" + name).c_str(), access, 0, nullptr, OPEN_EXISTING, SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr);
        if (h == INVALID_HANDLE_VALUE) throw std::runtime_error("pipe");
        return h;
    }

    void ReadAll(HANDLE h, void* to, size_t size)
    {
        for (auto p = static_cast<BYTE*>(to); size > 0;)
        {
            DWORD n = 0;
            if (!ReadFile(h, p, static_cast<DWORD>(std::min<size_t>(size, 1 << 20)), &n, nullptr) || n == 0) throw std::runtime_error("read");
            p += n; size -= n;
        }
    }

    void Reply(HANDLE h, int32_t length, const std::string& text)
    {
        std::string all(reinterpret_cast<const char*>(&length), sizeof length);
        all += text;
        for (size_t at = 0; at < all.size();)
        {
            DWORD n = 0;
            if (!WriteFile(h, all.data() + at, static_cast<DWORD>(all.size() - at), &n, nullptr)) return; // the engine gave up
            at += n;
        }
        FlushFileBuffers(h);
    }

    Picture ReadPicture(HANDLE h)
    {
        int32_t size[2];
        ReadAll(h, size, sizeof size);
        if (size[0] < 1 || size[1] < 1 || size[0] > MaxSide || size[1] > MaxSide || static_cast<int64_t>(size[0]) * size[1] > MaxPixels) throw std::runtime_error("size");
        Picture p{ size[0], size[1], std::vector<BYTE>(static_cast<size_t>(size[0]) * size[1] * 4) };
        ReadAll(h, p.Px.data(), p.Px.size());
        return p;
    }

    /// Part of the picture enlarged or reduced (bilinear) into three planes (B, G, R) of width stride: the pixels [x0, x0 + w) x [y0, y0 + h)
    /// of the source area as it would be at fullW x fullH.
    void Resample(const Picture& im, Box from, int fullW, int fullH, int x0, int y0, int w, int h, int stride, const float* mean, const float* deviation, std::vector<float>& to)
    {
        const int sw = from.R - from.L, sh = from.B - from.T;
        const auto plane = static_cast<size_t>(stride) * h;
        for (int y = 0; y < h; y++)
        {
            float fy = std::clamp((y0 + y + .5f) * sh / fullH - .5f, 0.f, sh - 1.f);
            const int top = static_cast<int>(fy), bottom = std::min(top + 1, sh - 1);
            fy -= top;
            for (int x = 0; x < w; x++)
            {
                float fx = std::clamp((x0 + x + .5f) * sw / fullW - .5f, 0.f, sw - 1.f);
                const int left = static_cast<int>(fx), right = std::min(left + 1, sw - 1);
                fx -= left;
                const auto at = [&](int xx, int yy) { return &im.Px[(static_cast<size_t>(from.T + yy) * im.W + from.L + xx) * 4]; };
                const BYTE *a = at(left, top), *b = at(right, top), *c = at(left, bottom), *d = at(right, bottom);
                for (int k = 0; k < 3; k++)
                {
                    const float v = (a[k] * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy;
                    to[k * plane + static_cast<size_t>(y) * stride + x] = (v / 255.f - mean[k]) / deviation[k];
                }
            }
        }
    }

    std::wstring Folder()
    {
        std::wstring path(32768, L'\0');
        path.resize(GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size())));
        return path.substr(0, path.find_last_of(L'\\') + 1);
    }

    /// The letters rec.onnx can answer with, from its inference.yml: place 0 is "nothing here", the last one is the space.
    std::vector<std::string> Letters(const std::wstring& yml)
    {
        std::vector<std::string> letters{ "" };
        std::ifstream f(yml, std::ios::binary);
        std::string line;
        for (bool in = false; std::getline(f, line);)
        {
            if (line.ends_with('\r')) line.pop_back();
            if (!in) { in = line.find("character_dict:") != std::string::npos; continue; }
            if (!line.starts_with("  - ")) break;
            line.erase(0, 4);
            if (line.size() >= 2 && line.front() == '\'' && line.back() == '\'') { line = line.substr(1, line.size() - 2); if (line == "''") line = "'"; }
            else if (line.size() >= 2 && line.front() == '"' && line.back() == '"') { line = line.substr(1, line.size() - 2); if (line.size() == 2 && line[0] == '\\') line.erase(0, 1); }
            letters.push_back(line);
        }
        letters.push_back(" ");
        return letters;
    }

    Ort::Value Run(Ort::Session& s, std::vector<float>& input, int64_t height, int64_t width)
    {
        Ort::AllocatorWithDefaultOptions names;
        const auto in = s.GetInputNameAllocated(0, names), out = s.GetOutputNameAllocated(0, names);
        const char *i = in.get(), *o = out.get();
        const int64_t shape[]{ 1, 3, height, width };
        const auto memory = Ort::MemoryInfo::CreateCpu(OrtArenaAllocator, OrtMemTypeDefault);
        const auto value = Ort::Value::CreateTensor<float>(memory, input.data(), input.size(), shape, 4);
        return std::move(s.Run({}, &i, &value, 1, &o, 1).front());
    }

    /// The areas with text. The picture goes through the model in overlapping tiles, so the memory it takes doesn't grow with the
    /// picture; each tile gives only its middle, and the areas are found on the whole map (a line may cross tiles).
    std::vector<Box> FindText(Ort::Session& det, const Picture& im)
    {
        constexpr float mean[]{ .485f, .456f, .406f }, deviation[]{ .229f, .224f, .225f };
        const int w = std::max(32, static_cast<int>(std::lround(im.W * DetScale / 32)) * 32), h = std::max(32, static_cast<int>(std::lround(im.H * DetScale / 32)) * 32);
        std::vector<BYTE> map(static_cast<size_t>(w) * h); // 0: no ink; else the model's certainty, 0..255
        const auto step = [](int size) { return size <= TileCore + 2 * TileMargin ? size : TileCore; }; // small enough: one tile
        std::vector<float> tile;
        for (int cy = 0; cy < h; cy += step(h))
            for (int cx = 0; cx < w; cx += step(w))
            {
                const int cr = std::min(w, cx + step(w)), cb = std::min(h, cy + step(h));
                const int l = std::max(0, cx - TileMargin), t = std::max(0, cy - TileMargin), r = std::min(w, cr + TileMargin), b = std::min(h, cb + TileMargin);
                tile.assign(static_cast<size_t>(3) * (r - l) * (b - t), 0.f);
                Resample(im, { 0, 0, im.W, im.H }, w, h, l, t, r - l, b - t, r - l, mean, deviation, tile);
                const auto result = Run(det, tile, b - t, r - l);
                if (result.GetTensorTypeAndShapeInfo().GetElementCount() != static_cast<size_t>(r - l) * (b - t)) throw std::runtime_error("det shape");
                const auto p = result.GetTensorData<float>();
                for (int y = cy; y < cb; y++)
                    for (int x = cx; x < cr; x++)
                        if (const float v = p[static_cast<size_t>(y - t) * (r - l) + x - l]; v > InkThreshold) map[static_cast<size_t>(y) * w + x] = static_cast<BYTE>(std::min(255.f, v * 255.f));
            }

        std::vector<Box> boxes;
        std::vector<size_t> stack;
        for (size_t start = 0; start < map.size(); start++)
        {
            if (map[start] == 0) continue;
            Box b{ w, h, 0, 0 };
            double sum = 0, count = 0;
            stack.assign(1, start);
            sum += map[start]; map[start] = 0;
            while (!stack.empty())
            {
                const size_t at = stack.back();
                stack.pop_back();
                const int x = static_cast<int>(at % w), y = static_cast<int>(at / w);
                b = { std::min(b.L, x), std::min(b.T, y), std::max(b.R, x + 1), std::max(b.B, y + 1) };
                count++;
                for (int yy = std::max(0, y - 1); yy <= std::min(h - 1, y + 1); yy++)
                    for (int xx = std::max(0, x - 1); xx <= std::min(w - 1, x + 1); xx++)
                        if (auto& v = map[static_cast<size_t>(yy) * w + xx]; v != 0) { sum += v; v = 0; stack.push_back(static_cast<size_t>(yy) * w + xx); }
            }
            const int bw = b.R - b.L, bh = b.B - b.T;
            if (sum / count < BoxThreshold * 255 || std::min(bw, bh) < 3) continue;
            // The model marks the middle of a line: grown to the whole letters. shortcut: level boxes only, as text on a screen is; turned text needs rotated ones.
            const double grow = static_cast<double>(bw) * bh * Unclip / (2.0 * (bw + bh)), kx = static_cast<double>(im.W) / w, ky = static_cast<double>(im.H) / h;
            boxes.push_back({ std::max(0, static_cast<int>((b.L - grow) * kx)), std::max(0, static_cast<int>((b.T - grow) * ky)),
                std::min(im.W, static_cast<int>(std::ceil((b.R + grow) * kx))), std::min(im.H, static_cast<int>(std::ceil((b.B + grow) * ky))) });
        }
        return boxes;
    }

    /// Reading order: from the top down; boxes that share more than half their height are one line, from the left.
    std::vector<std::vector<Box>> Lines(std::vector<Box> boxes)
    {
        std::sort(boxes.begin(), boxes.end(), [](const Box& a, const Box& b) { return a.T + a.B < b.T + b.B; });
        std::vector<std::vector<Box>> lines;
        for (const auto& b : boxes)
        {
            const Box* first = lines.empty() ? nullptr : &lines.back().front();
            if (first && 2 * (std::min(first->B, b.B) - std::max(first->T, b.T)) > std::min(first->B - first->T, b.B - b.T)) lines.back().push_back(b);
            else lines.push_back({ b });
        }
        for (auto& line : lines) std::sort(line.begin(), line.end(), [](const Box& a, const Box& b) { return a.L < b.L; });
        return lines;
    }

    /// A box cut into pieces short enough to read, at the widest gap near each piece's end: between words when there is one (a space
    /// then), else between two letters (a long link).
    void Cut(const Picture& im, Box b, const char* before, std::vector<Piece>& to)
    {
        const int height = b.B - b.T, most = std::max(height, PieceWidth * height / LineHeight);
        while (b.R - b.L > most)
        {
            const int from = b.L + most / 2, end = b.L + most;
            std::vector<int> contrast; // of each column: a gap has little
            for (int x = from; x < end; x++)
            {
                int low = 255, high = 0;
                for (int y = b.T; y < b.B; y++) { const int v = im.Px[(static_cast<size_t>(y) * im.W + x) * 4 + 1]; low = std::min(low, v); high = std::max(high, v); }
                contrast.push_back(high - low);
            }
            const int least = *std::min_element(contrast.begin(), contrast.end()), blank = least + std::max(8, least / 2); // over a picture no column is flat
            int at = 0, width = 0;
            for (int x = 0, run = 0; x < static_cast<int>(contrast.size()); x++)
            {
                run = contrast[x] <= blank ? run + 1 : 0;
                if (run >= width) { width = run; at = x - run / 2; }
            }
            const int cut = from + at;
            to.push_back({ { b.L, b.T, cut, b.B }, before });
            before = width * 5 >= height ? " " : "";
            b.L = cut;
        }
        to.push_back({ b, before });
    }

    std::string ReadPiece(Ort::Session& rec, const std::vector<std::string>& letters, const Picture& im, const Box& b)
    {
        constexpr float half[]{ .5f, .5f, .5f };
        const int w = std::clamp(static_cast<int>(std::ceil(static_cast<double>(LineHeight) * (b.R - b.L) / (b.B - b.T))), 8, PieceWidth), stride = std::max(320, (w + 7) / 8 * 8);
        std::vector<float> input(static_cast<size_t>(3) * LineHeight * stride);
        Resample(im, b, w, LineHeight, 0, 0, w, LineHeight, stride, half, half, input);
        const auto result = Run(rec, input, LineHeight, stride);
        const auto shape = result.GetTensorTypeAndShapeInfo().GetShape();
        if (shape.size() != 3 || shape[2] != static_cast<int64_t>(letters.size())) throw std::runtime_error("rec shape");
        std::string text;
        auto p = result.GetTensorData<float>();
        for (int64_t step = 0, last = 0; step < shape[1]; step++, p += shape[2])
        {
            const int64_t best = std::max_element(p, p + shape[2]) - p;
            if (best != 0 && best != last) text += letters[static_cast<size_t>(best)];
            last = best;
        }
        return text;
    }

    /// Every piece's text, read by several threads at once (each piece is small: one thread per piece beats several on each).
    std::vector<std::string> ReadPieces(Ort::Session& rec, const std::vector<std::string>& letters, const Picture& im, const std::vector<Piece>& pieces, int threads)
    {
        std::vector<std::string> texts(pieces.size());
        std::atomic<size_t> next{ 0 };
        std::vector<std::exception_ptr> failed(static_cast<size_t>(threads));
        const auto work = [&](int me) {
            try { for (size_t i; (i = next++) < pieces.size();) texts[i] = ReadPiece(rec, letters, im, pieces[i].At); }
            catch (...) { failed[static_cast<size_t>(me)] = std::current_exception(); next = pieces.size(); } // rethrown below
        };
        {
            std::vector<std::jthread> others;
            for (int i = 1; i < std::min(threads, static_cast<int>(pieces.size())); i++) others.emplace_back(work, i);
            work(0);
        }
        for (const auto& f : failed) if (f) std::rethrow_exception(f);
        return texts;
    }

    std::string ReadText(const Picture& im)
    {
        const auto folder = Folder();
        // Its own folder first for what it needs (the Visual C++ runtime beside it), then System32; never the current folder or PATH.
        const HMODULE dll = LoadLibraryExW((folder + L"onnxruntime.dll").c_str(), nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        const auto base = dll ? reinterpret_cast<decltype(&OrtGetApiBase)>(GetProcAddress(dll, "OrtGetApiBase")) : nullptr;
        const OrtApi* api = base ? base()->GetApi(ORT_API_VERSION) : nullptr;
        if (!api) throw std::runtime_error("onnxruntime");
        Ort::InitApi(api);
        Ort::Env env(ORT_LOGGING_LEVEL_FATAL);
        env.DisableTelemetryEvents(); // Microsoft's build raises Windows trace events about each run by default
        const int threads = static_cast<int>(std::clamp(std::thread::hardware_concurrency(), 2u, 5u) - 1); // one left for the screen
        Ort::SessionOptions options;
        options.SetIntraOpNumThreads(threads);
        options.DisableMemPattern(); // it helps only when every input has the same size
        std::vector<Box> boxes;
        {
            Ort::Session det(env, (folder + L"det.onnx").c_str(), options);
            boxes = FindText(det, im);
        }
        std::string text;
        if (boxes.empty()) return text;
        options.SetIntraOpNumThreads(1);
        Ort::Session rec(env, (folder + L"rec.onnx").c_str(), options);
        std::vector<Piece> pieces;
        for (const auto& line : Lines(std::move(boxes)))
            for (size_t i = 0; i < line.size(); i++) Cut(im, line[i], i == 0 ? "\n" : " ", pieces);
        const auto texts = ReadPieces(rec, Letters(folder + L"rec.yml"), im, pieces, threads);
        bool newLine = false; // a line whose first piece read as nothing still starts on its own line
        for (size_t i = 0; i < pieces.size(); i++)
        {
            newLine |= *pieces[i].Before == '\n';
            if (texts[i].empty()) continue;
            if (!text.empty()) text += newLine ? "\n" : pieces[i].Before;
            text += texts[i];
            newLine = false;
        }
        return text;
    }
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, LPWSTR, int)
{
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    WerSetFlags(WER_FAULT_REPORTING_FLAG_NOHEAP); // a crash report Windows makes anyway carries no heap: the picture and the text are there
    if (__argc != 5 || wcscmp(__wargv[1], L"--in") != 0 || wcscmp(__wargv[3], L"--out") != 0) return 2;
    HANDLE out = INVALID_HANDLE_VALUE;
    try
    {
        const HANDLE in = OpenPipe(__wargv[2], GENERIC_READ);
        out = OpenPipe(__wargv[4], GENERIC_WRITE);
        const auto text = ReadText(ReadPicture(in));
        Reply(out, static_cast<int32_t>(text.size()), text);
        return 0;
    }
    catch (const std::exception&) // the engine says that the reading failed; nothing about the picture is written anywhere
    {
        if (out != INVALID_HANDLE_VALUE) Reply(out, -1, {});
        return 1;
    }
}
