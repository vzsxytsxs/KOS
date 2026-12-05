#pragma once
// KOS Start's logic without UI or system access: the user's config (read and written as JSON), the search ranking and the quick
// buttons. KosStart.exe links it; KosStartCore.dll (build.cmd) exports the C functions below so the xUnit tests can call them.
#include <string>
#include <vector>

namespace KosStart
{
    enum class LayoutKind { B5c, B1, B3 };
    enum class Kind { App = 0, Setting = 1, Folder = 2, File = 3 };

    /// The quick buttons KOS Start knows, in the order the Toolbox lists them.
    inline const wchar_t* const QuickIds[] = { L"wifi", L"bluetooth", L"volume", L"kos", L"gamemode" };

    struct Config
    {
        LayoutKind Layout = LayoutKind::B5c;
        std::vector<std::wstring> Quick{ L"wifi", L"bluetooth", L"volume", L"kos" };
        /// App ids (an Apps folder parsing name, or a name matched against the apps' names); the KOS default list when the file has none.
        std::vector<std::wstring> Pins;
        bool PinsFromFile = false;
    };

    std::vector<std::wstring> DefaultPins();
    /// Reads the config's JSON. Anything it can't use (not JSON, another version, an unknown layout or button, a wrong type) falls back to
    /// that part's default, never to an error: a broken file can't stop the menu. At most 4 quick buttons and 24 pins, no duplicates.
    Config ParseConfig(const std::wstring& json);
    std::wstring WriteConfig(const Config& config);
    const wchar_t* LayoutName(LayoutKind layout);

    struct Item { std::wstring Name, Keys; Kind What; };
    /// The items matching the query, best first: name starts with it, then a word of the name does, then the name contains it, then a
    /// keyword does; ties by kind (apps, settings, folders, files) and name. At most max; an empty query matches nothing.
    std::vector<int> Rank(const std::wstring& query, const std::vector<Item>& items, int max);
}

extern "C"
{
    /// Tests: the normalized config (WriteConfig of ParseConfig) of json; returns its length, or -1 when out is too small.
    __declspec(dllexport) int KosStartNormalizeConfig(const wchar_t* json, wchar_t* out, int outLength);
    /// Tests: Rank over count items; writes up to max indexes into out and returns how many.
    __declspec(dllexport) int KosStartRank(const wchar_t* query, const wchar_t* const* names, const wchar_t* const* keys, const int* kinds, int count, int* out, int max);
}
