#pragma once
// Pinning a taskbar app to the taskbar the way Explorer's own menu does: shell32's "Taskband Pin" handler, the one behind the verbs
// taskbarpin / taskbarunpin. It offers them only inside explorer.exe, so TaskbarPin runs in KosShell.dll (KosStartHook.cpp), on its
// own thread. Nothing here writes the Taskband registry values or the User Pinned folder: Explorer does, through its handler.
// TaskbarIdPath is pure (KosStartCore exports it for the tests).
#include <windows.h>
#include <shlobj.h>
#include <wrl/client.h>
#include <string>

namespace KosStart
{
    /// The taskbar's app id as a program's path, for an app the Start menu has no item for: 1 a full path on a drive ("C:\...\x.exe"),
    /// 2 a known folder and the path in it ("{GUID}\...\x.exe"), 0 anything else: an app id that names no program (only its Start menu
    /// item can be pinned, never the program of one of its windows, which would be another button), or a network path (an app picks
    /// its own id: Explorer would reach that server at each right click).
    inline int TaskbarIdPath(const std::wstring& id)
    {
        if (id.size() < 8 || id.size() >= MAX_PATH || CompareStringOrdinal(id.c_str() + id.size() - 4, 4, L".exe", 4, TRUE) != CSTR_EQUAL) return 0;
        if ((id[0] | 0x20) >= L'a' && (id[0] | 0x20) <= L'z' && id[1] == L':' && id[2] == L'\\') return 1;
        if (id.size() > 39 && id[0] == L'{' && id[37] == L'}' && id[38] == L'\\') return 2;
        return 0;
    }

    namespace PinDetail
    {
        using Microsoft::WRL::ComPtr;

        /// The shell item Explorer's handler pins for this id: the Start menu's item for it, else the program the id names.
        inline ComPtr<IShellItem> PinItem(const std::wstring& id)
        {
            ComPtr<IShellItem> item;
            if (SUCCEEDED(SHCreateItemFromParsingName((L"shell:AppsFolder\\" + id).c_str(), nullptr, IID_PPV_ARGS(&item)))) return item;
            item.Reset();
            std::wstring path;
            const int kind = TaskbarIdPath(id);
            if (kind == 1) path = id;
            else if (kind == 2)
            {
                GUID folder;
                wchar_t* root = nullptr;
                if (SUCCEEDED(CLSIDFromString(id.substr(0, 38).c_str(), &folder)) && SUCCEEDED(SHGetKnownFolderPath(folder, KF_FLAG_DEFAULT, nullptr, &root)))
                    path = std::wstring(root) + id.substr(38); // "\...\x.exe"
                CoTaskMemFree(root);
            }
            // Only on a local fixed drive: a drive letter mapped to a share, or a known folder moved to one, would reach that server.
            if (path.size() < 3 || path[1] != L':' || GetDriveTypeW(path.substr(0, 3).c_str()) != DRIVE_FIXED
                || FAILED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_PPV_ARGS(&item)))) item.Reset();
            return item;
        }

        /// Explorer's pin handler on the item, its menu filled: 1 it offers "taskbarpin", 2 "taskbarunpin", 0 neither.
        inline int Offered(IShellItem* item, ComPtr<IContextMenu>& menu, HMENU m)
        {
            static const CLSID taskbandPin{ 0x90AA3A4E, 0x1CBA, 0x4233, { 0xB8, 0xBB, 0x53, 0x57, 0x73, 0xD4, 0x84, 0x49 } };
            ComPtr<IShellExtInit> init;
            ComPtr<IDataObject> data;
            if (FAILED(CoCreateInstance(taskbandPin, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&init))) || FAILED(item->BindToHandler(nullptr, BHID_DataObject, IID_PPV_ARGS(&data)))
                || FAILED(init->Initialize(nullptr, data.Get(), nullptr)) || FAILED(init.As(&menu)) || FAILED(menu->QueryContextMenu(m, 0, 1, 0x7FFF, CMF_NORMAL))) return 0;
            int state = 0;
            for (int i = 0, n = GetMenuItemCount(m); i < n; i++)
            {
                const UINT id = GetMenuItemID(m, i);
                wchar_t verb[32] = {};
                if (id < 1 || id > 0x7FFF || FAILED(menu->GetCommandString(id - 1, GCS_VERBW, nullptr, reinterpret_cast<LPSTR>(verb), 31))) continue;
                if (CompareStringOrdinal(verb, -1, L"taskbarpin", -1, TRUE) == CSTR_EQUAL) state = 1;
                else if (CompareStringOrdinal(verb, -1, L"taskbarunpin", -1, TRUE) == CSTR_EQUAL) state = 2;
            }
            return state;
        }

        inline int State(IShellItem* item)
        {
            ComPtr<IContextMenu> menu;
            const HMENU m = CreatePopupMenu();
            const int state = m ? Offered(item, menu, m) : 0;
            if (m) DestroyMenu(m);
            return state;
        }
    }

    /// The app's pin on the taskbar, as Explorer's handler offers it now: 1 "pin to taskbar", 2 "unpin from taskbar", 0 neither or no
    /// item (no row). change 1 pins, 2 unpins: only when that is what the handler offers; the answer is then read again (the handler
    /// may finish after it returns), so it says whether the pin really changed. Call on an STA thread inside explorer.exe.
    inline int TaskbarPin(const std::wstring& id, int change)
    {
        using namespace PinDetail;
        const auto item = PinItem(id);
        if (!item) return 0;
        if (change != 1 && change != 2) return State(item.Get());
        {
            ComPtr<IContextMenu> menu;
            const HMENU m = CreatePopupMenu();
            if (!m) return 0;
            const int state = Offered(item.Get(), menu, m);
            if (state == change)
            {
                CMINVOKECOMMANDINFOEX info{ sizeof info };
                info.fMask = CMIC_MASK_UNICODE | CMIC_MASK_FLAG_NO_UI;
                info.lpVerb = change == 1 ? "taskbarpin" : "taskbarunpin";
                info.lpVerbW = change == 1 ? L"taskbarpin" : L"taskbarunpin";
                info.nShow = SW_SHOWNORMAL;
                menu->InvokeCommand(reinterpret_cast<CMINVOKECOMMANDINFO*>(&info));
            }
            DestroyMenu(m);
            if (state != change) return state;
        }
        int state = 0;
        for (int i = 0; i < 10 && (state = State(item.Get())) == change; i++) Sleep(100); // still the same: not done yet, or refused
        return state;
    }
}
