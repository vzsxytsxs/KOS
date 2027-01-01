// KOS Tasks' Details and Startup pages, the right-click menu and what it asks for. KosTasks.cpp includes it once, inside its namespace.

    bool OnDetails() { return g_page == Page::Details; }
    bool IsDetails(const Table& t) { return &t == &g_detailTable; }
    bool IsServices(const Table& t) { return &t == &g_serviceTable; }
    Table* TableOf(HWND window) { for (Table* t : Tables) if (window == t->List || window == t->Header) return t; return nullptr; }
    int TableHeaderHeight() { return Px(24); }

    const Process* ChosenProcess()
    {
        // only one whose row is on screen: a search, a closed app or "Fewer details" may hide it, and nothing is done to what isn't seen
        if (g_chosen != Chosen::Process || g_page == Page::Startup || g_page == Page::Services || (OnDetails() ? g_details.RowOf(g_chosenId) : g_processes.RowOf(g_chosenId)) < 0) return nullptr;
        return OnDetails() ? static_cast<const Process*>(g_details.Find(g_chosenId)) : ChosenNode();
    }

    // ---------- what the two tables say ----------

    struct StartupColumn { const T::Pair* Name; int Width; };
    const StartupColumn StartupColumns[] = { { &T::Name, 230 }, { &T::FCompany, 180 }, { &T::Status, 90 }, { &T::StartsFrom, 180 }, { &T::CommandLine, 420 } };

    const StartupColumn ServiceColumns[] = { { &T::Name, 200 }, { &T::Pid, 60 }, { &T::FDescription, 300 }, { &T::Status, 100 }, { &T::SStart, 140 }, { &T::SGroup, 200 } };

    std::wstring PriorityText(int base)
    {
        return base >= 24 ? T::PriorityRealtime() : base >= 13 ? T::PriorityHigh() : base >= 10 ? T::PriorityAbove() : base >= 8 ? T::PriorityNormal() : base >= 6 ? T::PriorityBelow() : base > 0 ? T::PriorityLow() : L"";
    }

    std::wstring TimeText(int64_t time)
    {
        if (time <= 0) return L"";
        const FILETIME file{ static_cast<DWORD>(time), static_cast<DWORD>(time >> 32) };
        SYSTEMTIME utc, local;
        wchar_t day[40] = L"", hour[40] = L"";
        if (!FileTimeToSystemTime(&file, &utc) || !SystemTimeToTzSpecificLocalTime(nullptr, &utc, &local)) return L"";
        GetDateFormatEx(LOCALE_NAME_USER_DEFAULT, DATE_SHORTDATE, &local, nullptr, day, ARRAYSIZE(day), nullptr);
        GetTimeFormatEx(LOCALE_NAME_USER_DEFAULT, 0, &local, nullptr, hour, ARRAYSIZE(hour));
        return std::wstring(day) + L" " + hour;
    }

    std::wstring FromText(StartupItem::From from)
    {
        using From = StartupItem::From;
        return from == From::User ? T::FromUser() : from == From::Machine ? T::FromMachine() : from == From::Machine32 ? T::FromMachine32() : from == From::UserFolder ? T::FromUserFolder() : from == From::MachineFolder ? T::FromMachineFolder() : T::FromStore();
    }

    std::wstring StartupText(const StartupItem& item, int column)
    {
        const FileInfo* file = FileOf(item.Path);
        switch (column)
        {
            case 0: return item.Name;
            case 1: return file ? file->Company : L"";
            case 2: return !item.Known ? T::OnUnknown() : item.On ? T::On() : T::Off();
            case 3: return FromText(item.Where);
            default: return Shown(item.Command);
        }
    }

    std::wstring ServiceText(const ServiceItem& s, int column)
    {
        switch (column)
        {
            case 0: return s.Name;
            case 1: return s.Pid ? std::to_wstring(s.Pid) : L"";
            case 2: return s.Title;
            case 3: return s.State == SERVICE_STOPPED ? T::StateStopped() : s.State == SERVICE_START_PENDING ? T::StateStarting() : s.State == SERVICE_STOP_PENDING ? T::StateStopping() : s.State == SERVICE_RUNNING ? T::StateRunning() : T::StatePaused();
            case 4: return s.Start == SERVICE_AUTO_START ? s.Delayed ? T::StartDelayed() : T::StartAuto() : s.Start == SERVICE_DEMAND_START ? T::StartManual() : s.Start == SERVICE_DISABLED ? T::StartDisabled() : L"";
            default: return s.Group;
        }
    }

    std::wstring TableText(const Table& t, int row, int column)
    {
        if (IsServices(t)) return ServiceText(g_services[row], column);
        if (!IsDetails(t)) return StartupText(g_startup[row], column);
        const DetailList::Item& item = g_details.At(row);
        const Field field = static_cast<Field>(g_fields[column].Is);
        if (field == Field::Status) return item.Ended ? T::StatusEnded() : item.Suspended ? T::StatusSuspended() : T::Running();
        if (field == Field::Priority) return PriorityText(item.Priority);
        if (field == Field::Started) return TimeText(item.Id.Created);
        if (field == Field::Disk || field == Field::Network) return Told(field == Field::Disk ? Column::Disk : Column::Network) ? RateCell(DetailList::Value(item, field), field == Field::Network) : L"\u2013";
        return DetailList::Text(item, field, T::Portuguese);
    }

    int TableCount(const Table& t) { return static_cast<int>(IsDetails(t) ? g_details.Count() : IsServices(t) ? g_services.size() : g_startup.size()); }
    int TableColumns(const Table& t) { return static_cast<int>(IsDetails(t) ? g_fields.size() : IsServices(t) ? ARRAYSIZE(ServiceColumns) : ARRAYSIZE(StartupColumns)); }
    const StartupColumn& ColumnOf(const Table& t, int column) { return IsServices(t) ? ServiceColumns[column] : StartupColumns[column]; }
    const wchar_t* TableColumnName(const Table& t, int column) { return IsDetails(t) ? (*InfoOf(static_cast<Field>(g_fields[column].Is)).Name)() : (*ColumnOf(t, column).Name)(); }
    bool TableRight(const Table& t, int column) { return IsDetails(t) && !IsWords(static_cast<Field>(g_fields[column].Is)); }
    int TableSort(const Table& t) { return IsServices(t) ? g_serviceSort : g_startupSort; }

    // ---------- drawing them ----------

    /// Where a column is, in the list's own places: the user drags them.
    RECT ColumnPlace(const Table& t, int column)
    {
        RECT r{};
        Header_GetItemRect(t.Header, column, &r);
        MapWindowPoints(t.Header, t.List, reinterpret_cast<POINT*>(&r), 2);
        return r;
    }

    void DrawTableRow(const Table& t, HDC dc, int row)
    {
        RECT all;
        if (row < 0 || row >= TableCount(t) || !ListView_GetItemRect(t.List, row, &all, LVIR_BOUNDS)) return;
        RECT whole;
        GetClientRect(t.List, &whole);
        // to the last column's edge, no further: what is right of it isn't the row's, and Windows' list doesn't draw it again with the row
        all.left = 0;
        all.right = 0;
        for (int c = 0; c < TableColumns(t); c++) all.right = (std::max)(all.right, ColumnPlace(t, c).right);
        const bool chosen = ListView_GetItemState(t.List, row, LVIS_SELECTED) != 0;
        const bool ended = IsDetails(t) && g_details.At(row).Ended;
        Fill(dc, all, chosen ? Focused(t.List) ? Press : Quiet : row == t.Hot ? Hover : Sheet);
        for (int c = 0; c < TableColumns(t); c++)
        {
            const RECT place = ColumnPlace(t, c);
            RECT cell{ place.left + Px(6), all.top, place.right - Px(6), all.bottom };
            if (cell.right <= 0 || cell.left >= whole.right) continue;
            if (IsDetails(t) ? g_fields[c].Is == static_cast<BYTE>(Field::Name) : c == 0 && !IsServices(t))
            {
                const FileInfo* file = FileOf(IsDetails(t) ? g_details.At(row).Path : g_startup[row].Path);
                const int size = Px(16);
                if (place.right - place.left > Px(22)) DrawIconEx(dc, place.left + Px(4), (all.top + all.bottom - size) / 2, file && file->Icon ? file->Icon : NoIcon(), size, size, 0, nullptr, DI_NORMAL);
                cell.left = place.left + Px(24);
            }
            const bool path = IsDetails(t) ? static_cast<Field>(g_fields[c].Is) == Field::Path : false;
            if (cell.left < cell.right) Write(dc, TableText(t, row, c), cell, g_text, ended ? Line2 : Ink, TableRight(t, c) ? DT_RIGHT : path ? DT_LEFT | DT_PATH_ELLIPSIS : DT_LEFT);
        }
        if (ShowsFocus(t.List) && (ListView_GetItemState(t.List, row, LVIS_FOCUSED) & LVIS_FOCUSED)) Frame(dc, all, Accent);
    }

    void DrawTableHeader(const Table& t, HDC dc, const RECT& r)
    {
        Fill(dc, r, Sheet);
        POINT mouse;
        GetCursorPos(&mouse);
        ScreenToClient(t.Header, &mouse);
        for (int c = 0; c < TableColumns(t); c++)
        {
            RECT cell;
            Header_GetItemRect(t.Header, c, &cell);
            if (PtInRect(&cell, mouse)) Fill(dc, cell, Hover);
            Fill(dc, { cell.right - 1, cell.top + Px(2), cell.right, cell.bottom - Px(2) }, Line);
            const bool sorted = IsDetails(t) ? static_cast<Field>(g_fields[c].Is) == g_details.SortField() : c == TableSort(t), down = IsDetails(t) ? g_details.Descending() : IsServices(t) ? g_serviceDown : g_startupDown;
            if (sorted) Write(dc, down ? L"\uE70D" : L"\uE70E", { cell.left, cell.top, cell.right, cell.top + Px(8) }, g_icons, Muted, DT_CENTER);
            Write(dc, TableColumnName(t, c), { cell.left + Px(6), cell.top + Px(4), cell.right - Px(6), cell.bottom }, g_text, Ink, TableRight(t, c) ? DT_RIGHT : DT_LEFT);
        }
    }

    // ---------- keeping them current ----------

    void ShowTable(Table& t)
    {
        g_applying = true;
        const int count = TableCount(t);
        if (ListView_GetItemCount(t.List) != count) ListView_SetItemCountEx(t.List, count, LVSICF_NOINVALIDATEALL | LVSICF_NOSCROLL);
        if (IsDetails(t))
        {
            const int row = g_chosen == Chosen::Process ? g_details.RowOf(g_chosenId) : -1;
            if (ListView_GetNextItem(t.List, -1, LVNI_SELECTED) != row)
            {
                ListView_SetItemState(t.List, -1, 0, LVIS_SELECTED);
                if (row >= 0) ListView_SetItemState(t.List, row, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
            }
        }
        g_applying = false;
        InvalidateRect(t.List, nullptr, FALSE);
        ShowStrip();
        ShowDetail();
    }

    void MakeTableColumns(Table& t)
    {
        SendMessageW(t.List, WM_SETREDRAW, FALSE, 0);
        while (ListView_DeleteColumn(t.List, 0)) {}
        for (int c = 0; c < TableColumns(t); c++)
        {
            LVCOLUMNW column{ LVCF_TEXT | LVCF_WIDTH | LVCF_FMT, TableRight(t, c) ? LVCFMT_RIGHT : LVCFMT_LEFT, Px(IsDetails(t) ? g_fields[c].Width : ColumnOf(t, c).Width), const_cast<wchar_t*>(TableColumnName(t, c)) };
            ListView_InsertColumn(t.List, c, &column);
        }
        SendMessageW(t.List, WM_SETREDRAW, TRUE, 0);
        InvalidateRect(t.List, nullptr, TRUE);
    }

    /// The columns as the user left them: their order and widths. A copy: g_fields is what the list's own columns are, by number, until
    /// they are made again.
    std::vector<FieldColumn> ColumnsNow()
    {
        const int count = static_cast<int>(g_fields.size());
        if (!g_detailTable.List || Header_GetItemCount(g_detailTable.Header) != count) return g_fields;
        std::vector<int> order(count);
        ListView_GetColumnOrderArray(g_detailTable.List, count, order.data());
        std::vector<FieldColumn> now;
        for (const int c : order) now.push_back({ g_fields[c].Is, 0, static_cast<WORD>(std::clamp(MulDiv(ListView_GetColumnWidth(g_detailTable.List, c), 96, g_dpi), 20, 2000)) });
        return now;
    }

    void UsualFields() { g_fields.clear(); for (const FieldInfo& f : Fields) if (f.Is <= Field::Description) g_fields.push_back({ static_cast<BYTE>(f.Is), 0, static_cast<WORD>(f.Width) }); }

    /// The kept columns, if they make sense: any program of the user can write them.
    void ReadFields()
    {
        FieldColumn kept[static_cast<size_t>(Field::Count)];
        DWORD size = sizeof kept;
        std::set<BYTE> seen;
        g_fields.clear();
        if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, L"DetailColumns", RRF_RT_REG_BINARY, nullptr, kept, &size) == ERROR_SUCCESS)
            for (size_t i = 0; i < size / sizeof kept[0]; i++)
                if (kept[i].Is < static_cast<BYTE>(Field::Count) && seen.insert(kept[i].Is).second) g_fields.push_back({ kept[i].Is, 0, static_cast<WORD>(std::clamp<int>(kept[i].Width, 20, 2000)) });
        if (!seen.contains(static_cast<BYTE>(Field::Name))) UsualFields(); // the name is always there
        const DWORD sort = ReadSetting(L"DetailSort", 0);
        g_details.SetSort(sort < static_cast<DWORD>(Field::Count) ? static_cast<Field>(sort) : Field::Name, ReadSetting(L"DetailDescending", 0) != 0);
    }

    void SaveFields()
    {
        const std::vector<FieldColumn> now = ColumnsNow();
        RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"DetailColumns", REG_BINARY, now.data(), static_cast<DWORD>(now.size() * sizeof now[0]));
        SaveSetting(L"DetailSort", static_cast<DWORD>(g_details.SortField()));
        SaveSetting(L"DetailDescending", g_details.Descending());
    }

    /// fresh: a reading that just came, not the last one shown again.
    void ApplyDetails(bool still, bool fresh)
    {
        if (!g_last) return;
        std::vector<Process> all = g_last->Processes;
        if (all.empty()) for (const auto& n : g_processes.Nodes()) if (!n.Ended) all.push_back(n); // the other page took them
        if (all.empty()) return;
        NamePrograms(all);
        Process idle;
        idle.Name = T::Idle();
        idle.Cpu = g_last->Measured ? 100 - g_last->Cpu : 0; idle.Threads = static_cast<uint32_t>(GetActiveProcessorCount(ALL_PROCESSOR_GROUPS)); idle.User = L"SYSTEM";
        all.push_back(std::move(idle));
        g_details.Update(all, still, !fresh || g_last->Early || !g_last->Measured);
        if (g_chosen == Chosen::Process && !g_details.Find(g_chosenId)) g_chosen = Chosen::None;
        ShowTable(g_detailTable);
        ShowDetail();
    }

    std::wstring StartupKey(const StartupItem* item) { return item ? FromText(item->Where) + L"\n" + item->Package + L"\n" + item->Value : L""; }

    /// Chooses the entry again after its row moved.
    void ChooseStartup(const std::wstring& key)
    {
        ListView_SetItemState(g_startupTable.List, -1, 0, LVIS_SELECTED);
        for (int i = 0; i < static_cast<int>(g_startup.size()); i++) if (StartupKey(&g_startup[i]) == key) ListView_SetItemState(g_startupTable.List, i, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
    }

    void SortStartup()
    {
        std::stable_sort(g_startup.begin(), g_startup.end(), [](const StartupItem& a, const StartupItem& b)
        {
            const int c = CompareStringOrdinal(StartupText(a, g_startupSort).c_str(), -1, StartupText(b, g_startupSort).c_str(), -1, TRUE) - CSTR_EQUAL;
            return g_startupDown ? c > 0 : c < 0;
        });
    }

    /// The first time once the processes are on screen with their numbers, then each time the page is opened: on a thread of its own.
    void AskStartup()
    {
        if (g_startupAsked) return;
        g_startupAsked = true;
        std::thread([]
        {
            CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE);
            SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
            std::vector<StartupItem> items;
            try { items = ReadStartup(); }
            catch (const std::exception&) {} // no memory: the page stays empty
            {
                const std::scoped_lock lock(g_startupWork.Lock);
                g_startupWork.Items = std::move(items);
            }
            PostMessageW(g_window, WM_APP_STARTUP, 0, 0);
            CoUninitialize();
        }).detach();
    }

    const StartupItem* ChosenStartup()
    {
        const int row = ListView_GetNextItem(g_startupTable.List, -1, LVNI_SELECTED);
        return row >= 0 && row < static_cast<int>(g_startup.size()) ? &g_startup[row] : nullptr;
    }

    void TakeStartup()
    {
        if (!g_startupAsked) return; // another program's message
        const std::wstring chosen = StartupKey(ChosenStartup());
        {
            const std::scoped_lock lock(g_startupWork.Lock);
            g_startup = std::move(g_startupWork.Items);
            g_startupWork.Items.clear();
        }
        g_startupAsked = false;
        g_startupRead = true;
        SortStartup();
        ShowTable(g_startupTable);
        ChooseStartup(chosen);
        ShowActButton();
        ShowDetail();
    }

    // ---------- the services ----------

    const ServiceItem* ChosenService()
    {
        for (const ServiceItem& s : g_services) if (s.Name == g_service) return &s;
        return nullptr;
    }

    /// The ones the search finds, in the column's order, with the chosen one's row wherever it is now.
    void ShowServices()
    {
        g_services.clear();
        for (const ServiceItem& s : g_allServices)
            if (g_serviceFilter.empty() || FindNLSStringEx(LOCALE_NAME_USER_DEFAULT, FIND_FROMSTART | NORM_IGNORECASE, (s.Name + L"\n" + s.Title + L"\n" + s.About + L"\n" + ServiceText(s, 1)).c_str(), -1, g_serviceFilter.c_str(), -1, nullptr, nullptr, nullptr, 0) >= 0) g_services.push_back(s);
        std::stable_sort(g_services.begin(), g_services.end(), [](const ServiceItem& a, const ServiceItem& b)
        {
            const int c = g_serviceSort == 1 ? static_cast<int>(a.Pid > b.Pid) - static_cast<int>(a.Pid < b.Pid) : CompareStringOrdinal(ServiceText(a, g_serviceSort).c_str(), -1, ServiceText(b, g_serviceSort).c_str(), -1, TRUE) - CSTR_EQUAL;
            return c ? (g_serviceDown ? c > 0 : c < 0) : _wcsicmp(a.Name.c_str(), b.Name.c_str()) < 0;
        });
        const ServiceItem* chosen = ChosenService();
        const int row = chosen ? static_cast<int>(chosen - g_services.data()) : -1;
        g_applying = true;
        ListView_SetItemCountEx(g_serviceTable.List, static_cast<int>(g_services.size()), LVSICF_NOINVALIDATEALL | LVSICF_NOSCROLL);
        if (ListView_GetNextItem(g_serviceTable.List, -1, LVNI_SELECTED) != row)
        {
            ListView_SetItemState(g_serviceTable.List, -1, 0, LVIS_SELECTED);
            if (row >= 0) ListView_SetItemState(g_serviceTable.List, row, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
        }
        g_applying = false;
        InvalidateRect(g_serviceTable.List, nullptr, FALSE);
        if (g_page == Page::Services) { ShowStrip(); ShowDetail(); }
    }

    /// On a thread of its own, one at a time: the states every second while the page is shown, everything (all) when it is opened.
    void AskServices(bool all)
    {
        if (g_servicesAsked) return;
        g_servicesAsked = true;
        std::thread([known = all ? std::vector<ServiceItem>() : g_allServices]
        {
            std::vector<ServiceItem> items;
            try { items = ReadServices(known); }
            catch (const std::exception&) {} // no memory: the last ones stay
            {
                const std::scoped_lock lock(g_serviceWork.Lock);
                g_serviceWork.Items = std::move(items);
                g_serviceWork.Read = true;
            }
            PostMessageW(g_window, WM_APP_SERVICES, 0, 0);
        }).detach();
    }

    /// What the threads left: a reading, or a change that failed.
    void TakeServices()
    {
        std::pair<std::wstring, DWORD> failed;
        bool again = false;
        {
            const std::scoped_lock lock(g_serviceWork.Lock);
            if (g_serviceWork.Read)
            {
                g_servicesAsked = g_serviceWork.Read = false;
                if (!g_serviceWork.Items.empty()) g_allServices = std::move(g_serviceWork.Items);
                g_serviceWork.Items.clear();
            }
            if (!g_serviceWork.Failed.empty()) { failed = std::move(g_serviceWork.Failed.front()); g_serviceWork.Failed.pop(); }
            if (!g_servicesAsked) again = std::exchange(g_serviceWork.Again, false); // a reading begun before the change may have the old value: after it
        }
        if (again) AskServices(true);
        if (!g_mouseOver || g_services.empty()) ShowServices();
        else
        {
            // the order holds under the mouse, as in every list here
            for (ServiceItem& s : g_services) for (const ServiceItem& now : g_allServices) if (now.Name == s.Name) { s = now; break; }
            InvalidateRect(g_serviceTable.List, nullptr, FALSE);
            if (g_page == Page::Services) { ShowStrip(); ShowActButton(); }
        }
        if (failed.second) Failed(failed.first, failed.second);
    }

    std::wstring FileOfService(const ServiceItem& s) { return s.Pid ? PathOf(s.Pid) : L""; }
    bool MayService(const ServiceItem& s, int id) { return id == IdServiceStart ? CanStart(s) : id == IdServiceStop ? CanStop(s, FileOfService(s)) : CanRestart(s, FileOfService(s)); }

    void DoService(int id)
    {
        const ServiceItem* s = ChosenService();
        if (!s || g_page != Page::Services || !MayService(*s, id)) return;
        std::thread([name = s->Name, what = id == IdServiceStart ? ServiceDo::Start : id == IdServiceStop ? ServiceDo::Stop : ServiceDo::Restart]
        {
            const DWORD error = ChangeService(name, what);
            if (error) { const std::scoped_lock lock(g_serviceWork.Lock); g_serviceWork.Failed.emplace(name, error); }
            PostMessageW(g_window, WM_APP_SERVICES, 0, 0);
        }).detach();
    }

    constexpr struct { int Id; DWORD Start; bool Delayed; const T::Pair* Name; } StartTypes[] = { { IdServiceAuto, SERVICE_AUTO_START, false, &T::StartAuto }, { IdServiceDelayed, SERVICE_AUTO_START, true, &T::StartDelayed },
                                                                                                     { IdServiceManual, SERVICE_DEMAND_START, false, &T::StartManual }, { IdServiceDisabled, SERVICE_DISABLED, false, &T::StartDisabled } };

    void DoServiceStart(int id)
    {
        const ServiceItem* s = ChosenService();
        if (!s || g_page != Page::Services || !CanSetStart(*s, FileOfService(*s)) || !MayStartAs(s->Name, StartTypes[id - IdServiceAuto].Start)) return;
        const std::wstring name = s->Name; // the list may be read again while it asks
        if (id == IdServiceDisabled && !Ask(Fmt(T::AskDisable(), s->Title.c_str()), Fmt(T::AskDisableMore(), name.c_str(), ServiceText(*s, 4).c_str()).c_str(), Plain(T::ServiceDisable()))) return;
        std::thread([name, to = StartTypes[id - IdServiceAuto]]
        {
            const DWORD error = SetServiceStart(name, to.Start, to.Delayed);
            {
                const std::scoped_lock lock(g_serviceWork.Lock);
                if (error) g_serviceWork.Failed.emplace(name, error);
                g_serviceWork.Again = true; // the list shows what Windows has now, also after half a change
            }
            PostMessageW(g_window, WM_APP_SERVICES, 0, 0);
        }).detach();
    }

    void ServiceMenu(HMENU menu, const ServiceItem& s)
    {
        const auto item = [&](UINT id, const wchar_t* text, bool can = true) { AppendMenuW(menu, MF_STRING | (can ? 0 : MF_GRAYED), id, text); };
        if (OfAntiCheat(s, FileOfService(s))) { item(0, T::LeaveAntiCheat(), false); AppendMenuW(menu, MF_SEPARATOR, 0, nullptr); }
        item(IdServiceStart, T::ServiceStart(), MayService(s, IdServiceStart));
        item(IdServiceStop, T::ServiceStop(), MayService(s, IdServiceStop));
        item(IdServiceRestart, T::ServiceRestart(), MayService(s, IdServiceRestart));
        const HMENU start = CreatePopupMenu();
        const bool can = CanSetStart(s, FileOfService(s));
        for (const auto& type : StartTypes)
        {
            AppendMenuW(start, MF_STRING | (MayStartAs(s.Name, type.Start) ? 0 : MF_GRAYED), type.Id, (*type.Name)());
            if (s.Start == type.Start && (s.Start != SERVICE_AUTO_START || s.Delayed == type.Delayed)) CheckMenuRadioItem(start, IdServiceAuto, IdServiceDisabled, type.Id, MF_BYCOMMAND);
        }
        AppendMenuW(menu, MF_POPUP | (can ? 0 : MF_GRAYED), reinterpret_cast<UINT_PTR>(start), T::ServiceSetStart());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        item(IdOpenServices, T::OpenServices());
        item(IdActSearch, T::ActSearch());
        item(IdActDetails, T::ActDetails(), s.Pid != 0);
    }

    // ---------- asking and saying ----------

    std::wstring Upon(const wchar_t* format, const std::wstring& name) { return Fmt(format, name.c_str()); }

    bool Ask(const std::wstring& question, const wchar_t* more, const std::wstring& yes)
    {
        const TASKDIALOG_BUTTON buttons[] = { { IDYES, yes.c_str() }, { IDCANCEL, T::Cancel() } };
        TASKDIALOGCONFIG dialog{ sizeof dialog };
        dialog.hwndParent = g_window; dialog.dwFlags = TDF_POSITION_RELATIVE_TO_WINDOW | TDF_ALLOW_DIALOG_CANCELLATION;
        dialog.pszWindowTitle = T::AppName(); dialog.pszMainIcon = TD_WARNING_ICON; dialog.pszMainInstruction = question.c_str(); dialog.pszContent = more;
        dialog.cButtons = ARRAYSIZE(buttons); dialog.pButtons = buttons; dialog.nDefaultButton = IDCANCEL;
        int answer = 0;
        return SUCCEEDED(TaskDialogIndirect(&dialog, &answer, nullptr, nullptr)) && answer == IDYES;
    }

    std::wstring Plain(const wchar_t* menuText) { std::wstring text = menuText; std::erase(text, L'&'); return text.substr(0, text.find(L'\t')); }

    void RestartAsAdministrator()
    {
        SaveSettings();
        if (StartElevated(g_window, L"--again")) PostMessageW(g_window, WM_CLOSE, 0, 0);
    }

    void Failed(const std::wstring& name, DWORD error, int others)
    {
        const bool denied = error == ERROR_ACCESS_DENIED, offer = denied && !IsElevated();
        std::wstring why = error == ErrorGone ? T::FailGone() : error == ErrorCritical ? T::FailCritical() : error == ErrorNotKept ? T::FailKept() : error == ErrorThrottlingOff ? T::FailThrottling() : offer ? T::FailDeniedAdmin() : denied ? T::FailDenied() : L"";
        if (why.empty())
        {
            wchar_t text[400] = L"";
            FormatMessageW(FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS, nullptr, error, 0, text, ARRAYSIZE(text), nullptr);
            why = Fmt(T::FailOther(), *text ? text : std::to_wstring(error).c_str());
        }
        const std::wstring who = others ? Fmt(T::FailedMany(), name.c_str(), others) : name, title = Upon(T::FailedFor(), who), admin = Plain(T::RestartAdmin());
        const TASKDIALOG_BUTTON buttons[] = { { IDOK, T::Ok() }, { IDRETRY, admin.c_str() } };
        TASKDIALOGCONFIG dialog{ sizeof dialog };
        dialog.hwndParent = g_window; dialog.dwFlags = TDF_POSITION_RELATIVE_TO_WINDOW | TDF_ALLOW_DIALOG_CANCELLATION;
        dialog.pszWindowTitle = T::AppName(); dialog.pszMainIcon = TD_ERROR_ICON; dialog.pszMainInstruction = title.c_str(); dialog.pszContent = why.c_str();
        dialog.cButtons = offer ? 2 : 1; dialog.pButtons = buttons; dialog.nDefaultButton = IDOK;
        int answer = 0;
        if (SUCCEEDED(TaskDialogIndirect(&dialog, &answer, nullptr, nullptr)) && answer == IDRETRY) RestartAsAdministrator();
    }

    /// A small window with a line, a list to tick and OK: the processors, or the columns. all: the first line ticks every other.
    struct Ticks { const wchar_t* Title; std::wstring Line; std::vector<std::pair<std::wstring, bool>> Items; bool All; };
    INT_PTR CALLBACK TicksProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        static bool filling;
        auto* ticks = reinterpret_cast<Ticks*>(GetWindowLongPtrW(window, DWLP_USER));
        const HWND list = GetDlgItem(window, IdTicks);
        switch (message)
        {
            case WM_INITDIALOG:
            {
                ticks = reinterpret_cast<Ticks*>(lParam);
                SetWindowLongPtrW(window, DWLP_USER, lParam);
                SetWindowTextW(window, ticks->Title);
                const int width = Px(340), height = Px(430);
                RECT frame{ 0, 0, width, height }, owner;
                AdjustWindowRectExForDpi(&frame, static_cast<DWORD>(GetWindowLongPtrW(window, GWL_STYLE)), FALSE, 0, static_cast<UINT>(g_dpi));
                GetWindowRect(g_window, &owner);
                const int w = frame.right - frame.left, h = frame.bottom - frame.top;
                SetWindowPos(window, nullptr, (owner.left + owner.right - w) / 2, (std::max)(static_cast<int>(owner.top + owner.bottom - h) / 2, 0), w, h, SWP_NOZORDER);
                const auto child = [&](const wchar_t* type, const wchar_t* text, DWORD style, int id, int x, int y, int cx, int cy)
                {
                    const HWND made = CreateWindowExW(0, type, text, WS_CHILD | WS_VISIBLE | style, x, y, cx, cy, window, reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), g_instance, nullptr);
                    SetWindowFont(made, g_text, FALSE);
                    SetWindowTheme(made, L"DarkMode_Explorer", nullptr);
                    return made;
                };
                child(WC_STATICW, ticks->Line.c_str(), SS_LEFT | SS_NOPREFIX, 0, Px(12), Px(12), width - Px(24), Px(34));
                const HWND made = child(WC_LISTVIEWW, ticks->Title, WS_TABSTOP | LVS_REPORT | LVS_NOCOLUMNHEADER | LVS_SINGLESEL | LVS_SHOWSELALWAYS, IdTicks, Px(12), Px(50), width - Px(24), height - Px(104));
                child(WC_BUTTONW, T::Ok(), WS_TABSTOP | BS_DEFPUSHBUTTON, IDOK, width - Px(188), height - Px(40), Px(84), Px(26));
                child(WC_BUTTONW, T::Cancel(), WS_TABSTOP, IDCANCEL, width - Px(96), height - Px(40), Px(84), Px(26));
                constexpr BOOL dark = TRUE;
                const COLORREF caption = Win;
                DwmSetWindowAttribute(window, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof dark);
                DwmSetWindowAttribute(window, DWMWA_CAPTION_COLOR, &caption, sizeof caption);
                ListView_SetExtendedListViewStyle(made, LVS_EX_CHECKBOXES | LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER);
                ListView_SetBkColor(made, Sheet); ListView_SetTextBkColor(made, Sheet); ListView_SetTextColor(made, Ink);
                LVCOLUMNW column{ LVCF_WIDTH, 0, width - Px(24) - GetSystemMetricsForDpi(SM_CXVSCROLL, static_cast<UINT>(g_dpi)) - Px(4) };
                ListView_InsertColumn(made, 0, &column);
                filling = true;
                for (int i = 0; i < static_cast<int>(ticks->Items.size()); i++)
                {
                    LVITEMW item{ LVIF_TEXT, i };
                    item.pszText = const_cast<wchar_t*>(ticks->Items[i].first.c_str());
                    ListView_InsertItem(made, &item);
                    ListView_SetCheckState(made, i, ticks->Items[i].second);
                }
                ListView_SetItemState(made, 0, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
                filling = false;
                SetFocus(made);
                return FALSE;
            }
            case WM_CTLCOLORDLG: case WM_CTLCOLORSTATIC: case WM_CTLCOLORBTN:
                SetTextColor(reinterpret_cast<HDC>(wParam), Ink);
                SetBkColor(reinterpret_cast<HDC>(wParam), Win);
                return reinterpret_cast<INT_PTR>(g_winBrush);
            case WM_NOTIFY:
            {
                const auto* change = reinterpret_cast<const NMLISTVIEW*>(lParam);
                if (!ticks || filling || !ticks->All || change->hdr.code != LVN_ITEMCHANGED || change->hdr.idFrom != IdTicks || !((change->uNewState ^ change->uOldState) & LVIS_STATEIMAGEMASK)) return FALSE;
                filling = true;
                const int count = ListView_GetItemCount(list);
                if (change->iItem == 0) { for (int i = 1; i < count; i++) { ListView_SetCheckState(list, i, ListView_GetCheckState(list, 0)); } }
                else
                {
                    bool all = true;
                    for (int i = 1; i < count; i++) all = all && ListView_GetCheckState(list, i);
                    ListView_SetCheckState(list, 0, all);
                }
                filling = false;
                return FALSE;
            }
            case WM_COMMAND:
                if (LOWORD(wParam) == IDCANCEL) { EndDialog(window, IDCANCEL); return TRUE; }
                if (LOWORD(wParam) == IDOK && ticks)
                {
                    bool any = false;
                    for (int i = 0; i < static_cast<int>(ticks->Items.size()); i++) any = (ticks->Items[i].second = ListView_GetCheckState(list, i) != 0) || any;
                    if (any) EndDialog(window, IDOK); else MessageBeep(MB_ICONWARNING); // no process runs nowhere, no table is without columns
                    return TRUE;
                }
                return FALSE;
            default: return FALSE;
        }
    }

    bool Tick(Ticks& ticks)
    {
        alignas(DWORD) struct { DLGTEMPLATE Template; WORD Nothing[3]; } dialog{};
        dialog.Template.style = WS_POPUP | WS_CAPTION | WS_SYSMENU | DS_MODALFRAME;
        return DialogBoxIndirectParamW(g_instance, &dialog.Template, g_window, TicksProc, reinterpret_cast<LPARAM>(&ticks)) == IDOK;
    }

    // ---------- the actions ----------

    /// What the open menu is about: the list may change under it.
    std::unique_ptr<Process> g_target;

    /// Anti-cheat compatibility, KOS's switch (docs/anticheat.md has every case; what can't be read counts as on).
    bool AntiCheatOn()
    {
        DWORD type = 0, value = 0, size = sizeof value;
        LONG error = RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\TheKOS", L"AntiCheatCompat", RRF_RT_ANY | RRF_SUBKEY_WOW6464KEY, &type, &value, &size);
        if (error == ERROR_SUCCESS && type == REG_DWORD) return value != 0;
        if (error != ERROR_FILE_NOT_FOUND) return true;
        wchar_t profile[32] = L"";
        size = sizeof profile;
        error = RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\TheKOS", L"Profile", RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, nullptr, profile, &size);
        return error == ERROR_SUCCESS ? _wcsicmp(profile, L"basic") == 0 : error != ERROR_FILE_NOT_FOUND;
    }

    const wchar_t* LeaveText(Leave leave) { return leave == Leave::Windows ? T::LeaveWindows() : leave == Leave::AntiCheat ? T::LeaveAntiCheat() : T::LeaveGame(); }
    std::wstring NameOf(const Process& p) { return !OnDetails() && !p.Title.empty() ? p.Title : p.Name; }

    /// Ends each; what fails is said once. A process that ended by itself meanwhile (an app closes its own) is no failure.
    void EndAll(const std::vector<Key>& keys, const std::vector<Process>& known, const std::wstring& name)
    {
        const bool games = AntiCheatOn();
        std::wstring who;
        DWORD why = 0;
        int failed = 0;
        for (const Key& key : keys)
        {
            const auto p = std::find_if(known.begin(), known.end(), [&](const Process& k) { return k.Id == key; });
            const DWORD error = p != known.end() && WhyLeave(*p, games) != Leave::Nothing ? ErrorCritical : End(key);
            if (!error || (error == ErrorGone && keys.size() > 1)) continue;
            if (!failed++) { why = error; who = p != known.end() ? p->Name : name; }
        }
        g_sampler->Soon();
        if (failed) Failed(who, why, failed - 1);
    }

    void EndTask(const Process& p)
    {
        std::vector<Key> keys{ p.Id };
        std::vector<Process> known{ p };
        if (g_page == Page::Processes && g_processes.CurrentView() == View::Tree) {} // a row there is one process
        else if (g_page == Page::Processes)
        {
            // an app's row is the app: everything that is in it
            const auto& nodes = g_processes.Nodes();
            for (size_t i = 0; i < nodes.size(); i++)
                if (nodes[i].Id == p.Id && nodes[i].App == static_cast<int>(i))
                    for (const auto& n : nodes) if (n.App == static_cast<int>(i) && n.Id != p.Id && !n.Ended) { keys.push_back(n.Id); known.push_back(n); }
            // other programs that the app opened go with it (an installer, a console): said first, by name
            const std::wstring folder = p.Path.substr(0, p.Path.rfind(L'\\') + 1);
            wchar_t windows[MAX_PATH] = L"";
            GetWindowsDirectoryW(windows, ARRAYSIZE(windows));
            const bool shared = _wcsnicmp(folder.c_str(), windows, wcslen(windows)) == 0; // cmd's folder is everybody's
            std::set<std::wstring> others;
            for (const Process& k : known) if ((shared && _wcsicmp(k.Name.c_str(), p.Name.c_str()) != 0) || CompareStringOrdinal(k.Path.c_str(), static_cast<int>((std::min)(folder.size(), k.Path.size())), folder.c_str(), static_cast<int>(folder.size()), TRUE) != CSTR_EQUAL) others.insert(k.Name);
            others.erase(L"conhost.exe"); // a console's own window
            if (!others.empty())
            {
                std::wstring names;
                int shown = 0;
                for (const std::wstring& name : others) { if (shown++ == 8) { names += L", ..."; break; } names += (names.empty() ? L"" : L", ") + name; }
                if (!Ask(Fmt(T::AskApp(), NameOf(p).c_str(), static_cast<int>(keys.size())), Upon(T::AskAppMore(), names).c_str(), Plain(T::ActEnd()))) return;
            }
        }
        else if (!Ask(Upon(T::AskEnd(), p.Name), T::AskEndMore(), Plain(T::ActEnd()))) return;
        EndAll(keys, known, p.Name);
    }

    void EndTree(const Process& p)
    {
        // a fresh list, with the paths this one knows
        std::vector<Process> now = ProcessesNow();
        const auto named = [&](std::vector<Process>& to) { for (Process& n : to) for (const auto& k : g_processes.Nodes()) if (k.Id == n.Id) n.Path = k.Path; for (Process& n : to) if (const auto* k = g_details.Find(n.Id); k && n.Path.empty()) n.Path = k->Path; for (Process& n : to) if (n.Path.empty() && n.Id.Pid > 4) n.Path = PathOf(n.Id.Pid); };
        named(now);
        const std::vector<Key> keys = Branch(now, p.Id);
        // all of it or nothing: services.exe is refused, and what it opened must not go in its place
        const bool games = AntiCheatOn();
        for (const Key& key : keys)
        {
            const auto n = std::find_if(now.begin(), now.end(), [&](const Process& k) { return k.Id == key; });
            if (n == now.end()) { Failed(p.Name, ErrorGone); return; }
            const DWORD error = WhyLeave(*n, games) != Leave::Nothing ? ErrorCritical : MayEnd(key);
            if (error && !(error == ErrorGone && key != p.Id)) { Failed(n->Name, error); return; }
        }
        if (!Ask(Fmt(T::AskTree(), p.Name.c_str(), static_cast<int>(keys.size())), T::AskEndMore(), Plain(T::ActTree()))) return;
        EndAll(keys, now, p.Name);
    }

    constexpr struct { DWORD Class; const T::Pair* Name; } Priorities[] = { { REALTIME_PRIORITY_CLASS, &T::PriorityRealtime }, { HIGH_PRIORITY_CLASS, &T::PriorityHigh }, { ABOVE_NORMAL_PRIORITY_CLASS, &T::PriorityAbove },
        { NORMAL_PRIORITY_CLASS, &T::PriorityNormal }, { BELOW_NORMAL_PRIORITY_CLASS, &T::PriorityBelow }, { IDLE_PRIORITY_CLASS, &T::PriorityLow } };

    void ChooseAffinity(const Process& p)
    {
        Now now;
        if (const DWORD error = Read(p.Id, now)) { Failed(p.Name, error); return; }
        Ticks ticks{ T::AffinityTitle(), Upon(T::AffinityWhich(), p.Name), { { T::AffinityAll(), now.Affinity == now.System } }, true };
        std::vector<int> bits;
        for (int bit = 0; bit < 64; bit++) if (now.System >> bit & 1) { bits.push_back(bit); ticks.Items.emplace_back(Fmt(T::CpuN(), bit), (now.Affinity >> bit & 1) != 0); }
        if (!Tick(ticks)) return;
        DWORD_PTR mask = 0;
        for (size_t i = 0; i < bits.size(); i++) if (ticks.Items[i + 1].second) mask |= DWORD_PTR{ 1 } << bits[i];
        if (const DWORD error = SetAffinity(p.Id, mask)) Failed(p.Name, error);
    }

    void ChooseFields()
    {
        Ticks ticks{ T::SelectColumnsTitle(), T::SelectColumnsWhich(), {}, false };
        const auto at = [](Field f) { return std::find_if(g_fields.begin(), g_fields.end(), [f](const FieldColumn& c) { return c.Is == static_cast<BYTE>(f); }); };
        for (const FieldInfo& f : Fields) if (f.Is != Field::Name) ticks.Items.emplace_back((*f.Name)(), at(f.Is) != g_fields.end());
        if (!Tick(ticks)) return;
        g_fields = ColumnsNow();
        for (size_t i = 0; i < ticks.Items.size(); i++)
        {
            const FieldInfo& f = Fields[i + 1];
            const auto have = at(f.Is);
            if (ticks.Items[i].second && have == g_fields.end()) g_fields.push_back({ static_cast<BYTE>(f.Is), 0, static_cast<WORD>(f.Width) });
            if (!ticks.Items[i].second && have != g_fields.end()) g_fields.erase(have);
        }
        MakeTableColumns(g_detailTable);
    }

    void ToggleStartup()
    {
        const StartupItem* chosen = ChosenStartup();
        if (!chosen || !chosen->Known || chosen->Policy) return;
        StartupItem& item = const_cast<StartupItem&>(*chosen);
        if (const LONG error = SetStartup(item, !item.On)) { Failed(item.Name, static_cast<DWORD>(error)); return; }
        item.On = !item.On; // SetStartup read it back
        InvalidateRect(g_startupTable.List, nullptr, FALSE);
        ShowActButton();
        ShowStrip();
    }

    void SearchOnline(const std::wstring& name)
    {
        std::wstring query;
        for (const wchar_t c : name) if (iswalnum(c) || c == L'.' || c == L'-' || c == L'_') query += c; else if (c == L' ') query += L'+'; // nothing else of a name goes into the address
        if (!OpenAddress(L"https://www.bing.com/search?q=" + query)) MessageBeep(MB_ICONWARNING);
    }

    void GoToDetails(const Key& id)
    {
        SetWindowTextW(g_search, L"");
        g_chosen = Chosen::Process; g_chosenId = id;
        ShowPage(Page::Details);
        g_chosen = Chosen::Process; g_chosenId = id;
        ShowTable(g_detailTable);
        if (const int row = g_details.RowOf(id); row >= 0) ListView_EnsureVisible(g_detailTable.List, row, FALSE);
        SetFocus(g_detailTable.List);
    }

    /// An item of the menu, on what the menu was opened on.
    void Act(int id)
    {
        if (g_page == Page::Services)
        {
            const ServiceItem* s = ChosenService();
            if (s && id == IdActSearch) SearchOnline(s->Name);
            if (s && id == IdActDetails) for (const auto& n : g_processes.Nodes()) if (n.Id.Pid == s->Pid && !n.Ended) { GoToDetails(Key{ n.Id }); return; }
            return;
        }
        if (id == IdActToggleStartup) { ToggleStartup(); return; }
        if (g_page == Page::Startup)
        {
            const StartupItem* item = ChosenStartup();
            if (!item) return;
            if (id == IdActFolder) OpenFolderOf(item->Path);
            if (id == IdActSearch) SearchOnline(item->Name);
            if (id == IdActProperties) ShowProperties(g_window, item->Path);
            return;
        }
        if (!g_target) return;
        const Process p = *std::exchange(g_target, nullptr);
        DWORD error = 0;
        if (id != IdActDetails && id != IdActFolder && id != IdActSearch && id != IdActProperties && id != IdActCopy && WhyLeave(p, AntiCheatOn()) != Leave::Nothing) return; // the menu had it gray
        if (id >= IdPriority && id < IdPriority + static_cast<int>(ARRAYSIZE(Priorities)))
        {
            DWORD now = 0;
            if (Ask(Upon(T::AskPriority(), NameOf(p)), T::AskPriorityMore(), Plain(T::ActPriority()))) error = SetPriority(p.Id, Priorities[id - IdPriority].Class, now);
        }
        switch (id)
        {
            case IdActEnd: EndTask(p); return;
            case IdActTree: EndTree(p); return;
            case IdActSuspend: case IdActResume: error = Suspend(p.Id, id == IdActSuspend); break;
            case IdActAffinity: ChooseAffinity(p); return;
            case IdActEfficient:
            {
                Now now;
                error = Read(p.Id, now);
                if (!error && Ask(Upon(T::AskEfficient(), NameOf(p)), T::AskEfficientMore(), Plain(T::ActEfficient()))) error = SetEfficient(p.Id, !now.Efficient);
                break;
            }
            case IdActDetails: GoToDetails(p.Id); return;
            case IdActFolder: OpenFolderOf(p.Path); return;
            case IdActSearch: SearchOnline(p.Name); return;
            case IdActProperties: ShowProperties(g_window, p.Path); return;
            case IdActCopy: CopyChosen(); return;
            default: break;
        }
        if (error) Failed(NameOf(p), error);
        g_sampler->Soon();
    }

    /// Whether the chosen process may be acted on, before trying.
    bool CanAct() { const Process* p = ChosenProcess(); return p && WhyLeave(*p, AntiCheatOn()) == Leave::Nothing; }

    void ShowActButton()
    {
        const StartupItem* item = g_page == Page::Startup ? ChosenStartup() : nullptr;
        const ServiceItem* service = g_page == Page::Services ? ChosenService() : nullptr;
        SetText(g_act, Plain(g_page == Page::Services ? service && service->Running() ? T::ServiceStop() : T::ServiceStart() : g_page != Page::Startup ? T::ActEnd() : item && !item->On ? T::TurnOn() : T::TurnOff()));
        const bool can = g_page == Page::Services ? service && MayService(*service, service->Running() ? IdServiceStop : IdServiceStart) : g_page == Page::Startup ? item && item->Known && !item->Policy : CanAct();
        if ((IsWindowEnabled(g_act) != FALSE) != can) { if (!can && Focused(g_act)) SetFocus(CurrentList()); EnableWindow(g_act, can); InvalidateRect(g_act, nullptr, FALSE); }
    }

    /// The process page's and the Details page's menu: Windows' own order.
    void ProcessMenu(HMENU menu, const Process& p, const Row* row)
    {
        const Leave leave = WhyLeave(p, AntiCheatOn());
        const UINT gray = leave == Leave::Nothing ? 0 : MF_GRAYED;
        const auto item = [&](UINT id, const wchar_t* text, UINT flags = 0) { AppendMenuW(menu, MF_STRING | flags, id, text); };
        const auto line = [&] { AppendMenuW(menu, MF_SEPARATOR, 0, nullptr); };
        const UINT file = IsDrivePath(p.Path) ? 0 : MF_GRAYED;
        if (gray) { item(0, LeaveText(leave), MF_GRAYED); line(); }
        if (row && row->HasChildren) { item(IdActExpand, row->Open ? T::Collapse() : T::Expand()); line(); }
        item(IdActEnd, T::ActEnd(), gray);
        item(IdActTree, T::ActTree(), gray);
        item(p.Suspended ? IdActResume : IdActSuspend, p.Suspended ? T::ActResume() : T::ActSuspend(), gray);
        line();
        Now now;
        if (!gray) Read(p.Id, now); // for the marks; a game or an anti-cheat isn't opened even for that
        const HMENU priority = CreatePopupMenu();
        for (UINT i = 0; i < ARRAYSIZE(Priorities); i++) AppendMenuW(priority, MF_STRING, IdPriority + i, (*Priorities[i].Name)());
        for (UINT i = 0; i < ARRAYSIZE(Priorities); i++) if (now.Priority == Priorities[i].Class) CheckMenuRadioItem(priority, 0, ARRAYSIZE(Priorities) - 1, i, MF_BYPOSITION);
        AppendMenuW(menu, MF_POPUP | gray, reinterpret_cast<UINT_PTR>(priority), T::ActPriority());
        item(IdActAffinity, T::ActAffinity(), gray);
        item(IdActEfficient, T::ActEfficient(), gray | (now.Efficient ? MF_CHECKED : 0));
        line();
        if (!OnDetails()) item(IdActDetails, T::ActDetails());
        item(IdActFolder, T::ActFolder(), file);
        item(IdActSearch, T::ActSearch());
        item(IdActProperties, T::ActProperties(), file);
        item(IdActCopy, T::ActCopy());
    }

    void StartupMenu(HMENU menu, const StartupItem& item)
    {
        const UINT file = IsDrivePath(item.Path) ? 0 : MF_GRAYED;
        AppendMenuW(menu, MF_STRING | (item.Known && !item.Policy ? 0 : MF_GRAYED), IdActToggleStartup, item.On ? T::TurnOff() : T::TurnOn());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING | file, IdActFolder, T::ActFolder());
        AppendMenuW(menu, MF_STRING, IdActSearch, T::ActSearch());
        AppendMenuW(menu, MF_STRING | file, IdActProperties, T::ActProperties());
    }

    /// Right click, or the keyboard's menu key (at: -1, -1), on the list of the page.
    void RowMenu(POINT at)
    {
        const HWND list = CurrentList();
        const int row = ListView_GetNextItem(list, -1, LVNI_SELECTED);
        RECT place;
        if (row < 0 || !ListView_GetItemRect(list, row, &place, LVIR_BOUNDS)) return;
        if (at.x == -1 && at.y == -1) { at = { Px(40), place.bottom }; ClientToScreen(list, &at); }
        else
        {
            POINT inside = at;
            ScreenToClient(list, &inside);
            if (inside.y < place.top || inside.y >= place.bottom) return; // the empty part
        }
        const HMENU menu = CreatePopupMenu();
        const Row* line = g_page == Page::Processes && row < static_cast<int>(g_processes.Rows().size()) ? &g_processes.Rows()[row] : nullptr;
        if (g_page == Page::Startup) { if (const StartupItem* item = ChosenStartup()) StartupMenu(menu, *item); }
        else if (g_page == Page::Services) { if (const ServiceItem* s = ChosenService()) ServiceMenu(menu, *s); }
        else if (line && line->IsGroup) AppendMenuW(menu, MF_STRING | (line->HasChildren ? 0 : MF_GRAYED), IdActExpand, line->Open ? T::Collapse() : T::Expand());
        else if (const Process* p = ChosenProcess()) { g_target = std::make_unique<Process>(*p); ProcessMenu(menu, *g_target, line); }
        if (GetMenuItemCount(menu) > 0) TrackPopupMenu(menu, TPM_RIGHTBUTTON, at.x, at.y, 0, g_window, nullptr); // what is chosen comes as WM_COMMAND
        DestroyMenu(menu);
    }

    // ---------- the tables' windows ----------

    LRESULT CALLBACK TableHeaderProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        const Table* t = TableOf(window);
        switch (message)
        {
            case WM_ERASEBKGND: return 1;
            case WM_PAINT: if (t) { PaintWindow(window, [&](HDC dc, const RECT& r) { DrawTableHeader(*t, dc, r); }); return 0; } break;
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                InvalidateRect(window, nullptr, FALSE);
                break;
            }
            case WM_MOUSELEAVE: InvalidateRect(window, nullptr, FALSE); break;
            case HDM_LAYOUT:
            {
                const auto* layout = reinterpret_cast<const HDLAYOUT*>(lParam);
                const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
                layout->pwpos->cy = TableHeaderHeight();
                layout->prc->top = TableHeaderHeight();
                return result;
            }
            default: break;
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    int g_menuColumn = -1; // the column whose menu is open

    LRESULT CALLBACK TableProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
    {
        Table* t = TableOf(window);
        const auto hot = [&](int row) { if (row == t->Hot) return; const int before = t->Hot; t->Hot = row; for (const int i : { before, row }) if (i >= 0) ListView_RedrawItems(window, i, i); };
        if (t) switch (message)
        {
            case WM_MOUSEMOVE:
            {
                TRACKMOUSEEVENT track{ sizeof track, TME_LEAVE, window, 0 };
                TrackMouseEvent(&track);
                LVHITTESTINFO hit{ { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) } };
                hot(ListView_HitTest(window, &hit));
                if (!g_mouseOver) { g_mouseOver = true; ShowStrip(); }
                return 0;
            }
            case WM_MOUSELEAVE:
                hot(-1);
                g_mouseOver = false;
                if (IsDetails(*t) && !g_paused) ApplyDetails(false); else ShowStrip();
                return 0;
            case WM_SETFOCUS: case WM_KILLFOCUS:
            {
                const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
                InvalidateRect(window, nullptr, FALSE);
                return result;
            }
            case WM_CONTEXTMENU:
                if (reinterpret_cast<HWND>(wParam) != t->Header) { RowMenu({ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) }); return 0; }
                if (IsDetails(*t))
                {
                    HDHITTESTINFO hit{ { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) } };
                    ScreenToClient(t->Header, &hit.pt);
                    g_menuColumn = static_cast<int>(SendMessageW(t->Header, HDM_HITTEST, 0, reinterpret_cast<LPARAM>(&hit)));
                    PopUp({ GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) }, [](HMENU menu)
                    {
                        const bool can = g_menuColumn >= 0 && g_menuColumn < static_cast<int>(g_fields.size()) && g_fields[g_menuColumn].Is != static_cast<BYTE>(Field::Name);
                        AppendMenuW(menu, MF_STRING | (can ? 0 : MF_GRAYED), IdHideField, T::HideColumn());
                        Item(menu, IdFields, T::SelectColumns());
                    });
                }
                return 0;
            default: break;
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    void HideField()
    {
        if (g_menuColumn < 0 || g_menuColumn >= static_cast<int>(g_fields.size()) || g_fields[g_menuColumn].Is == static_cast<BYTE>(Field::Name)) return;
        const BYTE hidden = g_fields[g_menuColumn].Is;
        g_fields = ColumnsNow();
        std::erase_if(g_fields, [&](const FieldColumn& c) { return c.Is == hidden; });
        MakeTableColumns(g_detailTable);
    }

    LRESULT TableNotify(Table& t, NMHDR* header)
    {
        const int count = TableCount(t);
        switch (header->code)
        {
            case LVN_GETDISPINFOW:
            {
                LVITEMW& item = reinterpret_cast<NMLVDISPINFOW*>(header)->item;
                if ((item.mask & LVIF_TEXT) && item.iItem >= 0 && item.iItem < count && item.iSubItem < TableColumns(t)) wcsncpy_s(item.pszText, static_cast<size_t>(item.cchTextMax), TableText(t, item.iItem, item.iSubItem).c_str(), _TRUNCATE);
                return 0;
            }
            case LVN_ODFINDITEMW: // letters typed on the list
            {
                const auto* find = reinterpret_cast<const NMLVFINDITEMW*>(header);
                if (!(find->lvfi.flags & (LVFI_STRING | LVFI_PARTIAL)) || !find->lvfi.psz) return -1;
                const int length = static_cast<int>(wcslen(find->lvfi.psz));
                for (int i = 0; i < count; i++)
                {
                    const int at = (find->iStart + i) % count;
                    const std::wstring name = IsDetails(t) ? g_details.At(at).Name : IsServices(t) ? g_services[at].Name : g_startup[at].Name;
                    if (static_cast<int>(name.size()) >= length && CompareStringOrdinal(name.c_str(), length, find->lvfi.psz, length, TRUE) == CSTR_EQUAL) return at;
                }
                return -1;
            }
            case LVN_ITEMCHANGED:
            {
                const auto* change = reinterpret_cast<const NMLISTVIEW*>(header);
                if (g_applying) return 0;
                if (IsDetails(t) && change->iItem >= 0 && change->iItem < count && (change->uNewState & LVIS_SELECTED)) { g_chosen = Chosen::Process; g_chosenId = g_details.At(change->iItem).Id; }
                if (IsServices(t) && change->iItem >= 0 && change->iItem < count && (change->uNewState & LVIS_SELECTED)) g_service = g_services[change->iItem].Name;
                ShowDetail();
                return 0;
            }
            case LVN_COLUMNCLICK:
            {
                const int column = reinterpret_cast<const NMLISTVIEW*>(header)->iSubItem;
                if (column < 0 || column >= TableColumns(t)) return 0;
                if (IsDetails(t)) { const Field f = static_cast<Field>(g_fields[column].Is); g_details.SetSort(f, g_details.SortField() == f ? !g_details.Descending() : !IsWords(f) && f != Field::Pid); }
                else if (IsServices(t)) { g_serviceDown = column == g_serviceSort && !g_serviceDown; g_serviceSort = column; ShowServices(); }
                else { const std::wstring chosen = StartupKey(ChosenStartup()); g_startupDown = column == g_startupSort && !g_startupDown; g_startupSort = column; SortStartup(); ChooseStartup(chosen); }
                ShowTable(t);
                InvalidateRect(t.Header, nullptr, FALSE);
                return 0;
            }
            case LVN_KEYDOWN:
            {
                const WORD key = reinterpret_cast<const NMLVKEYDOWN*>(header)->wVKey;
                if (key == 'C' && GetKeyState(VK_CONTROL) < 0 && IsDetails(t)) CopyChosen();
                if (key == VK_DELETE && IsDetails(t)) PressAct();
                return 0;
            }
            case NM_CUSTOMDRAW:
            {
                const auto* draw = reinterpret_cast<const NMLVCUSTOMDRAW*>(header);
                if (draw->nmcd.dwDrawStage == CDDS_PREPAINT) return CDRF_NOTIFYITEMDRAW | CDRF_NOTIFYPOSTPAINT;
                if (draw->nmcd.dwDrawStage == CDDS_POSTPAINT)
                {
                    RECT all, last{};
                    GetClientRect(t.List, &all);
                    if (count && !ListView_GetItemRect(t.List, count - 1, &last, LVIR_BOUNDS)) return CDRF_DODEFAULT;
                    all.top = (std::max)(last.bottom, static_cast<LONG>(TableHeaderHeight()));
                    if (all.top < all.bottom) Fill(draw->nmcd.hdc, all, Sheet);
                    return CDRF_DODEFAULT;
                }
                if (draw->nmcd.dwDrawStage != CDDS_ITEMPREPAINT) return CDRF_DODEFAULT;
                DrawTableRow(t, draw->nmcd.hdc, static_cast<int>(draw->nmcd.dwItemSpec));
                return CDRF_SKIPDEFAULT;
            }
            default: return 0;
        }
    }

    void MakeTable(Table& t, const wchar_t* name, int id)
    {
        t.List = Child(WC_LISTVIEWW, name, WS_TABSTOP | WS_GROUP | LVS_REPORT | LVS_OWNERDATA | LVS_SINGLESEL | LVS_SHOWSELALWAYS, id);
        t.Header = ListView_GetHeader(t.List);
        ListView_SetExtendedListViewStyle(t.List, LVS_EX_DOUBLEBUFFER | LVS_EX_FULLROWSELECT | (IsDetails(t) ? LVS_EX_HEADERDRAGDROP : 0));
        SetWindowSubclass(t.Header, TableHeaderProc, 1, 0);
        SetWindowSubclass(t.List, TableProc, 1, 0);
    }
