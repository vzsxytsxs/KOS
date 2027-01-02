#pragma once
// A list's rows on their way from one content to the next, drawn by any of the shell's windows: a row that stays slides to its new
// place, one that left fades where it was, a new one appears where it belongs. Asked for another list midway, everything leaves from
// what is on screen. Pure: the caller gives the clock (milliseconds) and draws.
#include <cstdint>
#include <utility>
#include <vector>
#include "PanelCore.h"
namespace KosStart
{
    struct RowMotion
    {
        struct Row { uint64_t Id; Glide Y, Alpha; bool Leaving; };
        std::vector<Row> Rows;

        /// The list is now these rows (id, top). ms 0 (animations off): there at once.
        void Set(const std::vector<std::pair<uint64_t, float>>& list, double now, float ms)
        {
            for (auto& row : Rows)
            {
                const auto at = std::find_if(list.begin(), list.end(), [&](const auto& l) { return l.first == row.Id; });
                row.Leaving = at == list.end();
                if (!row.Leaving) GlideTo(row.Y, at->second, now, ms);
                GlideTo(row.Alpha, row.Leaving ? 0.0f : 1.0f, now, ms);
            }
            for (const auto& [id, y] : list)
                if (std::none_of(Rows.begin(), Rows.end(), [&](const Row& r) { return r.Id == id; }))
                    Rows.push_back({ id, { y, y, now, 0 }, { 0, 1, now, ms }, false });
            Settle(now);
        }
        /// The rows that finished fading go.
        void Settle(double now) { std::erase_if(Rows, [&](const Row& r) { return r.Leaving && !GlideBusy(r.Alpha, now); }); }
        bool Busy(double now) const { return std::any_of(Rows.begin(), Rows.end(), [&](const Row& r) { return GlideBusy(r.Y, now) || GlideBusy(r.Alpha, now); }); }
    };
}
