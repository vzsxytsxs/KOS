// A made-up game to measure any thread director from the outside (README.md): it doesn't know which one is on, if any.
//   director-bench calibrate <file>
//   director-bench selftest                              the arithmetic of the report, no window
//   director-bench run <file> <scenario A-H> [--seconds 30] [--warmup 8] [--csv <file>] [--label <text>]
// Built twice from this source: director-bench-load.exe (LOAD_EXE) is the background, another process with another name.
#ifndef UNICODE
#define UNICODE
#endif
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <string>
#include <thread>
#include <vector>

static LARGE_INTEGER g_freq;
static double Now() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return double(t.QuadPart) / g_freq.QuadPart; }

// ---- Work: a fixed sum, never a fixed time, in blocks of about 50 microseconds. Losing the processor makes it take longer. ----
static volatile double g_sink;
static void Block(long iterations) { double x = 1.0; for (long i = 0; i < iterations; i++) x = x * 1.0000001 + 0.0000001; g_sink = x; }

#ifdef LOAD_EXE
// director-bench-load <threads> <block iterations> <parent pid> [burst]: constant, or 5 ms of work every 20 ms. Ends with the bench.
int wmain(int argc, wchar_t** argv)
{
    if (argc < 4) return 2;
    QueryPerformanceFrequency(&g_freq);
    const int threads = _wtoi(argv[1]); const long block = _wtol(argv[2]); const bool burst = argc > 4;
    HANDLE parent = OpenProcess(SYNCHRONIZE, FALSE, _wtoi(argv[3]));
    if (!parent) return 3;
    std::atomic<bool> stop{ false }; std::vector<std::thread> all;
    for (int i = 0; i < threads; i++) all.emplace_back([&]
    {
        HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        while (!stop)
        {
            const double start = Now();
            for (int b = 0; b < 100 && !stop; b++) Block(block);
            const double rest = 0.020 - (Now() - start);
            if (!burst || rest <= 0) continue;
            LARGE_INTEGER due; due.QuadPart = -LONGLONG(rest * 1e7);
            if (SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE)) WaitForSingleObject(timer, 100);
        }
        CloseHandle(timer);
    });
    WaitForSingleObject(parent, INFINITE);
    stop = true; for (auto& t : all) t.join();
    return 0;
}
#else
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi1_3.h>
#include <tlhelp32.h>

static int g_core[64]; // the physical core of each processor
static int PhysicalCores()
{
    DWORD n = 0; GetLogicalProcessorInformationEx(RelationProcessorCore, nullptr, &n);
    std::vector<char> b(n); int cores = 0;
    if (!GetLogicalProcessorInformationEx(RelationProcessorCore, (PSYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX)b.data(), &n)) return 0;
    for (DWORD o = 0; o < n; o += ((PSYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX)(b.data() + o))->Size)
    {
        const auto& g = ((PSYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX)(b.data() + o))->Processor.GroupMask[0];
        if (g.Group == 0) for (int p = 0; p < 64; p++) if (g.Mask >> p & 1) g_core[p] = cores;
        cores++;
    }
    return cores;
}

struct Calibration { long block = 0; int gpuLoad = 0; };
static bool Read(const wchar_t* file, Calibration& c)
{
    FILE* f = nullptr; if (_wfopen_s(&f, file, L"r") || !f) return false;
    const bool ok = fscanf_s(f, "block %ld gpu %d", &c.block, &c.gpuLoad) == 2 && c.block > 0 && c.gpuLoad > 0; fclose(f); return ok;
}

// ---- What each thread did, by processor and second ----
constexpr int MaxSeconds = 600;
struct Worked
{
    std::string role; unsigned tid = 0; std::vector<unsigned> blocks = std::vector<unsigned>(64 * MaxSeconds); // [second * 64 + processor]
};
static double g_start; static Calibration g_cal;
static void Do(Worked& w, double ms)
{
    const int n = std::max(1, int(ms * 20 + 0.5));
    for (int i = 0; i < n; i++)
    {
        Block(g_cal.block);
        PROCESSOR_NUMBER p; GetCurrentProcessorNumberEx(&p);
        const int s = int(Now() - g_start);
        if (p.Group == 0 && s >= 0 && s < MaxSeconds) w.blocks[s * 64 + p.Number]++;
    }
}

/// One frame waiting at most between two stages, so each works on the next while the other finishes.
struct Slot
{
    HANDLE full = CreateSemaphoreW(nullptr, 0, 1, nullptr), empty = CreateSemaphoreW(nullptr, 1, 1, nullptr);
    void Put() { WaitForSingleObject(empty, INFINITE); ReleaseSemaphore(full, 1, nullptr); }
    void Take() { WaitForSingleObject(full, INFINITE); ReleaseSemaphore(empty, 1, nullptr); }
};

// ---- Graphics: one full-window triangle whose shader loops as much as asked ----
static LRESULT CALLBACK Proc(HWND h, UINT m, WPARAM w, LPARAM l) { if (m == WM_CLOSE || m == WM_DESTROY) { PostQuitMessage(0); return 0; } return DefWindowProcW(h, m, w, l); }
static const char* Shader = R"(cbuffer C : register(b0) { float t; float n; float2 pad; };
float4 vs(uint id : SV_VertexID) : SV_Position { return float4(id == 2 ? 3 : -1, id == 1 ? 3 : -1, 0, 1); }
float4 ps(float4 pos : SV_Position) : SV_Target { float2 uv = pos.xy * 0.002; float3 c = 0;
  [loop] for (int i = 0; i < (int)n; i++) { uv = float2(sin(uv.x * 1.7 + t + i * 0.01) + cos(uv.y * 1.3), cos(uv.x * 0.9 - t) + sin(uv.y * 1.1)); c += abs(float3(uv, uv.x * uv.y)) * 0.002; }
  return float4(frac(c), 1); })";
struct Gpu
{
    ID3D11Device* dev = nullptr; ID3D11DeviceContext* ctx = nullptr; IDXGISwapChain1* sc = nullptr; ID3D11RenderTargetView* rtv = nullptr; ID3D11Buffer* cb = nullptr;
    ID3D11VertexShader* vs = nullptr; ID3D11PixelShader* ps = nullptr; ID3D11Texture2D* back = nullptr;
    bool Open(HWND w)
    {
        if (FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION, &dev, nullptr, &ctx))) return false;
        IDXGIDevice* dx; IDXGIAdapter* ad; IDXGIFactory2* f;
        if (FAILED(dev->QueryInterface(&dx)) || FAILED(dx->GetAdapter(&ad)) || FAILED(ad->GetParent(IID_PPV_ARGS(&f)))) return false;
        DXGI_SWAP_CHAIN_DESC1 d{}; d.Format = DXGI_FORMAT_R8G8B8A8_UNORM; d.SampleDesc.Count = 1; d.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; d.BufferCount = 2;
        d.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD; d.Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING;
        if (FAILED(f->CreateSwapChainForHwnd(dev, w, &d, nullptr, nullptr, &sc)) || FAILED(sc->GetBuffer(0, IID_PPV_ARGS(&back)))
            || FAILED(dev->CreateRenderTargetView(back, nullptr, &rtv))) return false;
        ID3DBlob *v = nullptr, *p = nullptr;
        if (FAILED(D3DCompile(Shader, strlen(Shader), nullptr, nullptr, nullptr, "vs", "vs_5_0", 0, 0, &v, nullptr))
            || FAILED(D3DCompile(Shader, strlen(Shader), nullptr, nullptr, nullptr, "ps", "ps_5_0", 0, 0, &p, nullptr))) return false;
        dev->CreateVertexShader(v->GetBufferPointer(), v->GetBufferSize(), nullptr, &vs); dev->CreatePixelShader(p->GetBufferPointer(), p->GetBufferSize(), nullptr, &ps);
        D3D11_BUFFER_DESC b{ 16, D3D11_USAGE_DEFAULT, D3D11_BIND_CONSTANT_BUFFER }; return SUCCEEDED(dev->CreateBuffer(&b, nullptr, &cb)) && vs && ps;
    }
    void Draw(int load)
    {
        const float c[4] = { float(fmod(Now(), 100)), float(load), 0, 0 }; ctx->UpdateSubresource(cb, 0, nullptr, c, 0, 0);
        D3D11_TEXTURE2D_DESC t; back->GetDesc(&t); const D3D11_VIEWPORT vp{ 0, 0, float(t.Width), float(t.Height), 0, 1 };
        ctx->RSSetViewports(1, &vp); ctx->OMSetRenderTargets(1, &rtv, nullptr); ctx->VSSetShader(vs, nullptr, 0); ctx->PSSetShader(ps, nullptr, 0);
        ctx->PSSetConstantBuffers(0, 1, &cb); ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST); ctx->Draw(3, 0);
    }
    bool Present() { return sc->Present(0, DXGI_PRESENT_ALLOW_TEARING) == S_OK; } // a window that can't be seen isn't S_OK either: its frames cost less
};
static HWND Window()
{
    WNDCLASSW wc{}; wc.lpfnWndProc = Proc; wc.hInstance = GetModuleHandleW(nullptr); wc.lpszClassName = L"DirectorBench"; wc.hCursor = LoadCursorW(nullptr, IDC_ARROW); RegisterClassW(&wc);
    HWND w = CreateWindowExW(0, L"DirectorBench", L"Director bench (closes by itself)", WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_VISIBLE, 60, 60, 1296, 759, nullptr, nullptr, wc.hInstance, nullptr);
    SetForegroundWindow(w); return w;
}

static int Calibrate(const wchar_t* file)
{
    // The fastest of many tries: what the sum takes on a free core at its clock under load.
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    for (double t = Now(); Now() - t < 1;) Block(100000);
    double best = 1e9; for (int i = 0; i < 2000; i++) { const double t = Now(); Block(100000); best = std::min(best, Now() - t); }
    g_cal.block = std::max(1L, long(100000 * 0.00005 / best));
    Gpu g; if (!g.Open(Window())) { printf("no Direct3D 11\n"); return 1; }
    int load = 64;
    for (int step = 0; step < 6; step++)
    {
        std::vector<double> ms; double last = Now();
        for (int i = 0; i < 60; i++) { MSG m; while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&m); g.Draw(load); if (!g.Present()) return 1; const double n = Now(); if (i > 20) ms.push_back((n - last) * 1000); last = n; }
        std::sort(ms.begin(), ms.end()); const double mid = ms[ms.size() / 2]; printf("GPU load %d: %.2f ms a frame\n", load, mid);
        load = std::clamp(int(load * std::clamp(12.0 / mid, 0.2, 5.0)), 1, 20000);
    }
    FILE* f = nullptr; if (_wfopen_s(&f, file, L"w") || !f) { printf("can't write the calibration\n"); return 1; }
    fprintf(f, "block %ld gpu %d\n", g_cal.block, load); fclose(f); printf("block %ld iterations, GPU load %d\n", g_cal.block, load); return 0;
}

struct Scenario { double logic, render, present; int tasks; double task; int background; bool burst, gpu, handover; };
static bool Pick(wchar_t s, int n, Scenario& o)
{
    switch (s)
    {
    case 'A': o = { 4, 0, 1, std::max(1, n - 2), 1, 0, false, false, false }; return true;
    case 'B': o = { 4, 0, 1, std::max(1, n - 2), 1, n, false, false, false }; return true;
    case 'C': o = { 4, 0, 1, std::max(1, n - 2), 1, n, true, false, false }; return true;
    case 'D': o = { 4, 4, 1, 0, 0, std::max(1, n / 2), false, false, false }; return true;
    case 'E': o = { 3, 0, 0.1, std::max(1, n - 1), 3, 0, false, false, false }; return true; // the main thread works beside the tasks, not before them
    case 'F': o = { 3, 0, 1, 2 * n, 2, 0, false, false, false }; return true;
    case 'G': o = { 4, 0, 1, std::max(1, n - 2), 1, 0, false, true, false }; return true;
    case 'H': o = { 4, 4, 1, 0, 0, std::max(1, n / 2), false, false, true }; return true;
    default: return false;
    }
}

/// Whether something placed this process or one of its threads: CPU sets, or an affinity narrower than the whole PC's. Read, never set, here.
static bool Placed(const std::vector<Worked>& all)
{
    ULONG n = 0; if (!GetProcessDefaultCpuSets(GetCurrentProcess(), nullptr, 0, &n) && n) return true;
    DWORD_PTR mine = 0, pc = 0; if (GetProcessAffinityMask(GetCurrentProcess(), &mine, &pc) && mine != pc) return true;
    for (auto& w : all) if (w.tid) if (HANDLE t = OpenThread(THREAD_QUERY_INFORMATION, FALSE, w.tid))
    {
        n = 0; GROUP_AFFINITY a{}; const bool sets = !GetThreadSelectedCpuSets(t, nullptr, 0, &n) && n, narrow = GetThreadGroupAffinity(t, &a) && a.Mask != pc;
        CloseHandle(t); if (sets || narrow) return true;
    }
    return false;
}

/// The background is started as if by whatever started the bench, not by the bench: directors leave alone what a game itself opened.
static bool StartLoad(const std::wstring& exe, std::wstring line, HANDLE& process)
{
    DWORD parent = 0; HANDLE all = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0); PROCESSENTRY32W e{ sizeof(e) };
    for (BOOL ok = Process32FirstW(all, &e); ok; ok = Process32NextW(all, &e)) if (e.th32ProcessID == GetCurrentProcessId()) parent = e.th32ParentProcessID;
    CloseHandle(all);
    HANDLE from = OpenProcess(PROCESS_CREATE_PROCESS, FALSE, parent); if (!from) return false;
    SIZE_T size = 0; InitializeProcThreadAttributeList(nullptr, 1, 0, &size); std::vector<char> b(size); auto list = (LPPROC_THREAD_ATTRIBUTE_LIST)b.data();
    STARTUPINFOEXW si{}; si.StartupInfo.cb = sizeof(si); si.lpAttributeList = list; PROCESS_INFORMATION pi{};
    const bool ok = InitializeProcThreadAttributeList(list, 1, 0, &size) && UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_PARENT_PROCESS, &from, sizeof(from), nullptr, nullptr)
        && CreateProcessW(exe.c_str(), line.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT, nullptr, nullptr, &si.StartupInfo, &pi);
    CloseHandle(from); if (ok) { CloseHandle(pi.hThread); process = pi.hProcess; }
    return ok;
}

struct Result { double avg = 0, low1 = 0, low01 = 0; size_t frames = 0; };
static Result Stats(const std::vector<std::pair<double, double>>& f, double from, double to)
{
    std::vector<double> d; double sum = 0; for (auto& x : f) if (x.first >= from && x.first < to) { d.push_back(x.second); sum += x.second; }
    Result r; r.frames = d.size(); if (d.empty()) return r;
    std::sort(d.begin(), d.end(), [](double a, double b) { return a > b; });
    auto low = [&](double share) { const size_t n = std::max<size_t>(1, size_t(d.size() * share)); double s = 0; for (size_t i = 0; i < n; i++) s += d[i]; return n / s; };
    r.avg = d.size() / sum; r.low1 = low(0.01); r.low01 = low(0.001); return r;
}

/// The second in which a thread settles on one physical core, whichever of its processors: the first of three in a row with 95 % of its work there; -1 = never.
static int Settled(const Worked& w, int from, int to)
{
    for (int s = from; s + 2 < to; s++)
    {
        int core = -1; bool same = true;
        for (int k = 0; k < 3; k++)
        {
            unsigned by[64]{}, sum = 0; for (int p = 0; p < 64; p++) { const unsigned b = w.blocks[(s + k) * 64 + p]; by[g_core[p]] += b; sum += b; }
            const int at = int(std::max_element(by, by + 64) - by);
            same &= sum > 0 && by[at] >= 0.95 * sum && (core < 0 || core == at); core = at;
        }
        if (same) return s;
    }
    return -1;
}

static int SelfTest()
{
    std::vector<std::pair<double, double>> f; for (int i = 0; i < 1000; i++) f.push_back({ 10 + i * 0.01, i < 10 ? 0.02 : 0.01 });
    f.push_back({ 5, 1 }); f.push_back({ 20, 1 }); // outside the part: not counted
    const Result r = Stats(f, 10, 20); auto near_ = [](double a, double b) { return std::abs(a - b) < 0.01; };
    if (r.frames != 1000 || !near_(r.avg, 1000 / 10.1) || !near_(r.low1, 50) || !near_(r.low01, 50) || Stats(f, 30, 40).frames) { printf("FAILED: the frame numbers\n"); return 1; }
    for (int p = 0; p < 64; p++) g_core[p] = p / 2; // two processors a core
    Worked w; auto put = [&](int s, int p, unsigned b) { w.blocks[s * 64 + p] = b; };
    put(0, 0, 50); put(0, 2, 50); put(1, 4, 99); put(1, 0, 1); put(2, 5, 100); put(3, 4, 50); put(3, 5, 50); // from second 1 on core 2, on both its processors
    for (int s = 5; s < 8; s++) { put(s, 0, 90); put(s, 2, 10); put(s + 3, (s - 5) * 2, 100); } // 90 % isn't settled, and neither is another core each second
    if (Settled(w, 0, 4) != 1 || Settled(w, 0, 3) != -1 || Settled(w, 2, 6) != -1 || Settled(w, 5, 8) != -1 || Settled(w, 8, 11) != -1) { printf("FAILED: the core a thread settles on\n"); return 1; }
    printf("self-test passed\n"); return 0;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc == 2 && !wcscmp(argv[1], L"selftest")) return SelfTest();
    QueryPerformanceFrequency(&g_freq); SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    if (argc >= 3 && !wcscmp(argv[1], L"calibrate")) return Calibrate(argv[2]);
    Scenario sc; const int n = PhysicalCores();
    if (argc < 4 || wcscmp(argv[1], L"run") || !Read(argv[2], g_cal) || !Pick(towupper(argv[3][0]), n, sc)) { printf("director-bench calibrate <file> | run <file> <A-H> [--seconds S] [--warmup S] [--csv file] [--label text]\n"); return 2; }
    double seconds = 30, warmup = 8; std::wstring csv, label;
    for (int i = 4; i + 1 < argc; i += 2) { const std::wstring a = argv[i]; if (a == L"--seconds") seconds = _wtof(argv[i + 1]); else if (a == L"--warmup") warmup = _wtof(argv[i + 1]); else if (a == L"--csv") csv = argv[i + 1]; else if (a == L"--label") label = argv[i + 1]; }
    if (warmup < 0 || seconds < warmup + 2 || seconds > MaxSeconds) { printf("seconds must be over the warm-up and at most %d\n", MaxSeconds); return 2; }

    HWND window = Window(); Gpu gpu; if (!gpu.Open(window)) { printf("no Direct3D 11\n"); return 1; }
    HANDLE job = nullptr;
    if (sc.background)
    {
        wchar_t me[MAX_PATH]; GetModuleFileNameW(nullptr, me, MAX_PATH); std::wstring exe = me; exe = exe.substr(0, exe.find_last_of(L'\\') + 1) + L"director-bench-load.exe";
        std::wstring line = L"\"" + exe + L"\" " + std::to_wstring(sc.background) + L" " + std::to_wstring(g_cal.block) + L" " + std::to_wstring(GetCurrentProcessId()) + (sc.burst ? L" burst" : L"");
        if (!StartLoad(exe, line, job)) { printf("director-bench-load.exe didn't start\n"); return 1; }
    }

    std::vector<Worked> w; w.reserve(64 + sc.tasks); auto role = [&](std::string r) { w.push_back({ std::move(r) }); return w.size() - 1; };
    const size_t main1 = role("main"), main2 = sc.handover ? role("main 2") : 0, render = sc.render > 0 ? role("render") : 0, present = role("present"); const size_t task0 = w.size();
    for (int i = 0; i < sc.tasks; i++) role("task " + std::to_string(i + 1));
    std::atomic<bool> stop{ false }; std::atomic<int> left{ 0 }; Slot toRender, toPresent; std::vector<std::thread> threads;
    HANDLE done = CreateEventW(nullptr, FALSE, FALSE, nullptr), handed = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    std::vector<HANDLE> turn; for (int i = 0; i < sc.tasks; i++) turn.push_back(CreateSemaphoreW(nullptr, 0, 1, nullptr)); // each task has its thread, every frame
    g_start = Now(); const double half = warmup + (seconds - warmup) / 2; const bool beside = towupper(argv[3][0]) == 'E';

    for (int i = 0; i < sc.tasks; i++) threads.emplace_back([&, i] { Worked& me = w[task0 + i]; me.tid = GetCurrentThreadId();
        for (;;) { WaitForSingleObject(turn[i], INFINITE); if (stop) return; Do(me, sc.task); if (--left == 0) SetEvent(done); } });
    auto frame = [&](Worked& me)
    {
        if (!beside) Do(me, sc.logic);
        if (sc.tasks) { left = sc.tasks; for (HANDLE t : turn) ReleaseSemaphore(t, 1, nullptr); if (beside) Do(me, sc.logic); WaitForSingleObject(done, INFINITE); }
        (sc.render > 0 ? toRender : toPresent).Put();
    };
    threads.emplace_back([&] { Worked& me = w[main1]; me.tid = GetCurrentThreadId(); while (!stop && !(sc.handover && Now() - g_start >= half)) frame(me); if (sc.handover) { SetEvent(handed); while (!stop) Sleep(50); } }); // it stays, idle: a thread that ends gives its core back by itself
    if (sc.handover) threads.emplace_back([&] { Worked& me = w[main2]; me.tid = GetCurrentThreadId(); WaitForSingleObject(handed, INFINITE); while (!stop) frame(me); });
    if (sc.render > 0) threads.emplace_back([&] { Worked& me = w[render]; me.tid = GetCurrentThreadId(); while (!stop) { toRender.Take(); Do(me, sc.render); toPresent.Put(); } });
    std::vector<std::pair<double, double>> frames; frames.reserve(1 << 20); std::atomic<bool> lost{ false };
    threads.emplace_back([&] { Worked& me = w[present]; me.tid = GetCurrentThreadId(); double last = 0;
        while (!stop) { toPresent.Take(); Do(me, sc.present); gpu.Draw(sc.gpu ? g_cal.gpuLoad : 1); if (!gpu.Present()) lost = true; const double t = Now() - g_start; if (last > 0) frames.push_back({ t, t - last }); last = t; } });

    bool closed = false; double acted = -1, look = 1;
    while (!closed && !lost && Now() - g_start < seconds) { if (IsIconic(window)) lost = true; if (acted < 0 && Now() - g_start >= look) { look++; if (Placed(w)) acted = Now() - g_start; } MSG m; while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) { if (m.message == WM_QUIT) closed = true; DispatchMessageW(&m); } MsgWaitForMultipleObjects(0, nullptr, FALSE, 50, QS_ALLINPUT); }
    stop = true;
    // Everyone is let go of what they wait for; the process ends after the report whatever a thread still waits on.
    const double until = Now() + 0.5; while (Now() < until) { for (HANDLE t : turn) ReleaseSemaphore(t, 1, nullptr); SetEvent(done); SetEvent(handed); for (Slot* s : { &toRender, &toPresent }) { ReleaseSemaphore(s->full, 1, nullptr); ReleaseSemaphore(s->empty, 1, nullptr); } Sleep(10); }
    for (auto& t : threads) t.detach();
    const bool early = job && WaitForSingleObject(job, 0) == WAIT_OBJECT_0;
    if (closed || lost || early) { printf("INVALID: %s\n", closed ? "the window was closed" : lost ? "the graphics device was lost, or the window couldn't be seen" : "the background stopped"); fflush(stdout); ExitProcess(1); }

    struct Part { const char* name; Result r; }; std::vector<Part> parts;
    if (sc.handover) parts = { { "before", Stats(frames, warmup, half) }, { "after", Stats(frames, half, seconds) } }; else parts = { { "all", Stats(frames, warmup, seconds) } };
    FILE* out = nullptr; if (!csv.empty()) _wfopen_s(&out, csv.c_str(), L"a");
    const bool empty = std::any_of(parts.begin(), parts.end(), [](const Part& p) { return !p.r.frames; });
    if (empty || (!csv.empty() && !out)) { printf("INVALID: %s\n", empty ? "no frames" : "the results file can't be written"); fflush(stdout); ExitProcess(1); }

    printf("scenario %lc, %d physical cores, %.0f s (first %.0f left out)%s%ls\n", towupper(argv[3][0]), n, seconds, warmup, label.empty() ? "" : ", ", label.c_str());
    if (acted < 0) printf("PLACED no\n"); else printf("PLACED yes, first seen at %.0f s\n", acted);
    for (auto& [part, r] : parts)
    {
        printf("RESULT %s avg %.1f low1 %.1f low01 %.1f frames %zu\n", part, r.avg, r.low1, r.low01, r.frames);
        if (out) fprintf(out, "%lc,%s,%ls,%.2f,%.2f,%.2f,%zu\n", towupper(argv[3][0]), part, label.c_str(), r.avg, r.low1, r.low01, r.frames);
    }
    if (out) fclose(out);
    for (auto& t : w)
    {
        double by[64]{}, sum = 0; for (int s = int(warmup); s < int(seconds); s++) for (int p = 0; p < 64; p++) { by[p] += t.blocks[s * 64 + p]; sum += t.blocks[s * 64 + p]; }
        printf("%-8s tid %-6u", t.role.c_str(), t.tid); for (int p = 0; p < 64 && sum > 0; p++) if (by[p] / sum >= 0.005) printf("  CPU %d %.0f%%", p, by[p] / sum * 100); printf("\n");
    }
    if (sc.handover)
    {
        const int since = Settled(w[main2], int(half) + 1, int(seconds)); // how long until the new heavy thread stays on one core
        if (since < 0) printf("the new heavy thread never settled on one core\n"); else printf("the new heavy thread settled on one core %.0f s after the change\n", since - half);
    }
    fflush(stdout); ExitProcess(0); // the background sees this process end, and ends
}
#endif
