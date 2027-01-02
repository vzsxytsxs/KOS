#pragma once
// KOS Start's background work: one thread per kind of work, there only while it has some.
#include <windows.h>
#include <combaseapi.h>
#include <atomic>
#include <condition_variable>
#include <deque>
#include <functional>
#include <mutex>
#include <thread>

namespace KosStart
{
    /// Runs its jobs in order on a thread started at the first one; without any for IdleMs the thread ends, and the next job starts
    /// another. Never destroyed while it may have a thread (the globals are made with new: the threads outlive wWinMain).
    /// Each thread is in the multithreaded apartment, which stays (KeepApartment) with what the jobs hold in it: an object made by one
    /// thread is used by the next.
    struct Worker
    {
        std::mutex Lock; std::condition_variable Wake; std::deque<std::function<void()>> Jobs; bool Running = false;
        void (*Failed)() = nullptr; // a job threw
        unsigned IdleMs = 30000;

        void Post(std::function<void()> job)
        {
            {
                std::lock_guard g(Lock);
                Jobs.push_back(std::move(job));
                if (!Running) { std::thread([this] { Run(); }).detach(); Running = true; }
            }
            Wake.notify_one();
        }

        void Run()
        {
            const bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
            std::unique_lock g(Lock);
            while (Wake.wait_for(g, std::chrono::milliseconds(IdleMs), [&] { return !Jobs.empty(); }))
            {
                auto job = std::move(Jobs.front());
                Jobs.pop_front();
                g.unlock();
                try { job(); }
                catch (...) { if (Failed) Failed(); }
                job = nullptr; // what it holds goes before the lock is taken again
                g.lock();
            }
            Running = false; // still under the lock: a job posted from here on starts the next thread
            g.unlock();
            if (com) CoUninitialize();
        }
    };

    /// The process's multithreaded apartment, from now to its end, whatever threads come and go.
    inline void KeepApartment() { CO_MTA_USAGE_COOKIE cookie; CoIncrementMTAUsage(&cookie); }

    /// Posts a read unless the same one already waits.
    inline void PostOnce(Worker& worker, std::atomic<bool>& waiting, void (*read)())
    {
        if (!waiting.exchange(true)) worker.Post([&waiting, read] { waiting = false; read(); });
    }
}
