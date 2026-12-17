using System.Runtime.InteropServices;

namespace UsageBubbles;

/// <summary>The Windows functions the app calls directly. Doing without a UI framework keeps it small and light.</summary>
static unsafe partial class Native
{
    const string User = "user32.dll", Gdi = "gdi32.dll", Plus = "gdiplus.dll", Kernel = "kernel32.dll";

    // The names below are the ones Microsoft's documentation uses, so each can be looked up there.

    // window messages
    public const uint WM_DESTROY = 0x2, WM_CLOSE = 0x10, WM_QUIT = 0x12, WM_ERASEBKGND = 0x14, WM_SETTINGCHANGE = 0x1A,
        WM_MOUSEACTIVATE = 0x21, WM_SETFONT = 0x30, WM_NOTIFY = 0x4E, WM_DISPLAYCHANGE = 0x7E, WM_SETICON = 0x80,
        WM_SETCURSOR = 0x20, WM_NCDESTROY = 0x82, WM_GETDLGCODE = 0x87, WM_KEYDOWN = 0x100, WM_CHANGEUISTATE = 0x127,
        WM_UPDATEUISTATE = 0x128, WM_QUERYUISTATE = 0x129,
        WM_COMMAND = 0x111, WM_TIMER = 0x113, WM_CTLCOLOREDIT = 0x133,
        WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205,
        WM_MOUSEWHEEL = 0x20A, WM_CAPTURECHANGED = 0x215, WM_POWERBROADCAST = 0x218, WM_DPICHANGED = 0x2E0, WM_APP = 0x8000,
        WM_ACTIVATE = 0x6, WM_PAINT = 0xF, WM_QUERYENDSESSION = 0x11, WM_MOUSELEAVE = 0x2A3, WM_THEMECHANGED = 0x31A;
    public const nint ICON_SMALL = 0, ICON_BIG = 1, PBT_POWERSETTINGCHANGE = 0x8013, MA_NOACTIVATE = 3, WA_INACTIVE = 0;
    public const uint CS_DROPSHADOW = 0x20000, TME_LEAVE = 2, WDA_EXCLUDEFROMCAPTURE = 0x11, CAPTUREBLT = 0x40000000;

    // window styles and placement
    public const uint WS_POPUP = 0x80000000, WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CAPTION = 0xC00000,
        WS_SYSMENU = 0x80000, WS_TABSTOP = 0x10000, WS_GROUP = 0x20000, WS_CLIPCHILDREN = 0x2000000, WS_CLIPSIBLINGS = 0x4000000,
        WS_BORDER = 0x800000;
    public const uint WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_CONTROLPARENT = 0x10000, WS_EX_LAYERED = 0x80000,
        WS_EX_NOACTIVATE = 0x8000000;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    public const int SW_SHOWNOACTIVATE = 4, SW_SHOW = 5, SW_SHOWNORMAL = 1;
    public const uint MONITOR_DEFAULTTONEAREST = 2, ULW_ALPHA = 2;
    public const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_CAPTION_COLOR = 35, DWMWA_TEXT_COLOR = 36,
        DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
    public const byte AC_SRC_ALPHA = 1;

    // controls: styles, messages and notifications
    public const uint BS_DEFPUSHBUTTON = 1, BS_AUTOCHECKBOX = 3, BS_AUTORADIOBUTTON = 9, BS_NOTIFY = 0x4000, ES_AUTOHSCROLL = 0x80;
    public const uint BM_GETCHECK = 0xF0, BM_SETCHECK = 0xF1, EM_SETSEL = 0xB1, EM_LIMITTEXT = 0xC5;
    public const int IDCANCEL = 2, BN_CLICKED = 0, BN_SETFOCUS = 6, BN_KILLFOCUS = 7, NM_CUSTOMDRAW = -12;
    public const uint CDIS_HOT = 0x40, CC_RGBINIT = 1, CC_FULLOPEN = 2;
    public const nint CDRF_SKIPDEFAULT = 4, UIS_SET = 1, UISF_HIDEFOCUS = 1, DLGC_WANTARROWS = 1, DLGC_BUTTON = 0x2000;
    public const nint VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;

    // drawing with GDI
    public const uint DEFAULT_CHARSET = 1, CLEARTYPE_QUALITY = 5, SRCCOPY = 0xCC0020, RDW_INVALIDATE = 1, RDW_ERASE = 4, RDW_ALLCHILDREN = 0x80,
        DT_VCENTER = 4, DT_SINGLELINE = 0x20, DT_NOPREFIX = 0x800;
    public const int TRANSPARENT = 1;

    // tooltips
    public const uint TTS_ALWAYSTIP = 1, TTS_NOPREFIX = 2, TTF_IDISHWND = 1, TTF_SUBCLASS = 0x10, TTM_SETDELAYTIME = 0x403,
        TTM_SETMAXTIPWIDTH = 0x418, TTM_POP = 0x41C, TTM_ADDTOOL = 0x432, TTM_DELTOOL = 0x433;
    public const int TTDT_AUTOPOP = 2, TTN_GETDISPINFO = -530;
    public static char* LPSTR_TEXTCALLBACK => (char*)-1;

    // menus, message boxes and the folder picker
    public const uint MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800, TPM_RIGHTBUTTON = 2, TPM_RETURNCMD = 0x100,
        MB_ICONINFORMATION = 0x40, BIF_RETURNONLYFSDIRS = 1, BIF_NONEWFOLDERBUTTON = 0x200;

    // waiting, timers and system settings
    public const uint PM_REMOVE = 1, QS_ALLINPUT = 0x4FF, MWMO_INPUTAVAILABLE = 4, WAIT_OBJECT_0 = 0, INFINITE = uint.MaxValue,
        CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 2, TIMER_ALL_ACCESS = 0x1F0003, SPI_GETCLIENTAREAANIMATION = 0x1042;
    public const uint FILE_NOTIFY_CHANGE_FILE_NAME = 1, FILE_NOTIFY_CHANGE_SIZE = 8, FILE_NOTIFY_CHANGE_LAST_WRITE = 0x10;
    public static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    // pictures
    public const nint IDC_ARROW = 32512, IDC_SIZEWE = 32644;
    public const nint AppIcon = 32512; // the number the .NET build gives the .exe's own icon
    public const uint IMAGE_ICON = 1;
    public const int PixelFormat32bppPARGB = 0xE200B, SmoothingModeAntiAlias = 4, PixelOffsetModeHalf = 4, FillModeWinding = 1;

    [LibraryImport(User, EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClassEx(WNDCLASSEX* c);
    [LibraryImport(User, EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport(User, EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint h, uint m, nint w, nint l);
    [LibraryImport(User)] public static partial int DestroyWindow(nint h);
    [LibraryImport(User)] public static partial int ShowWindow(nint h, int cmd);
    [LibraryImport(User)] public static partial int SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);
    [LibraryImport(User)] public static partial nint BeginDeferWindowPos(int n);
    [LibraryImport(User)] public static partial nint DeferWindowPos(nint d, nint h, nint after, int x, int y, int w, int hh, uint flags);
    [LibraryImport(User)] public static partial int EndDeferWindowPos(nint d);
    [LibraryImport(User, EntryPoint = "PeekMessageW")] public static partial int PeekMessage(MSG* m, nint h, uint min, uint max, uint remove);
    [LibraryImport(User)] public static partial int WaitMessage();
    [LibraryImport(User)] public static partial uint MsgWaitForMultipleObjectsEx(uint n, nint* handles, uint ms, uint wake, uint flags);
    [LibraryImport(User, EntryPoint = "SystemParametersInfoW")] public static partial int SystemParametersInfo(uint what, uint n, int* v, uint flags);
    [LibraryImport(User)] public static partial nint RegisterPowerSettingNotification(nint h, Guid* setting, uint flags);
    [LibraryImport(Kernel, EntryPoint = "CreateWaitableTimerExW")] public static partial nint CreateWaitableTimerEx(nint sec, nint name, uint flags, uint access);
    [LibraryImport(Kernel)] public static partial int SetWaitableTimer(nint t, long* due, int period, nint done, nint arg, int resume);
    [LibraryImport(User)] public static partial int TranslateMessage(MSG* m);
    [LibraryImport(User, EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(MSG* m);
    [LibraryImport(User, EntryPoint = "IsDialogMessageW")] public static partial int IsDialogMessage(nint h, MSG* m);
    [LibraryImport(User, EntryPoint = "PostMessageW")] public static partial int PostMessage(nint h, uint m, nint w, nint l);
    [LibraryImport(User, EntryPoint = "SendMessageW")] public static partial nint SendMessage(nint h, uint m, nint w, nint l);
    [LibraryImport(User)] public static partial void PostQuitMessage(int code);
    [LibraryImport(User)] public static partial nint SetCapture(nint h);
    [LibraryImport(User)] public static partial int ReleaseCapture();
    [LibraryImport(User)] public static partial int GetCursorPos(POINT* p);
    [LibraryImport(User, EntryPoint = "LoadCursorW")] public static partial nint LoadCursor(nint inst, nint id);
    [LibraryImport(User, EntryPoint = "LoadImageW")] public static partial nint LoadImage(nint inst, nint id, uint type, int w, int h, uint flags);
    [LibraryImport(User)] public static partial int DestroyIcon(nint icon);
    [LibraryImport(User)] public static partial nint SetCursor(nint cursor);
    [LibraryImport(User)] public static partial nint GetFocus();
    [LibraryImport(User)] public static partial int RedrawWindow(nint h, RECT* r, nint region, uint flags);
    [LibraryImport(User, EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DrawText(nint dc, string text, int n, RECT* r, uint format);
    [LibraryImport(User)] public static partial uint GetDpiForSystem();
    [LibraryImport(User)] public static partial uint GetDpiForWindow(nint h);
    [LibraryImport(User)] public static partial int AdjustWindowRectExForDpi(RECT* r, uint style, int menu, uint ex, uint dpi);
    [LibraryImport(User)] public static partial nint MonitorFromRect(RECT* r, uint flags);
    [LibraryImport(User, EntryPoint = "GetMonitorInfoW")] public static partial int GetMonitorInfo(nint m, MONITORINFO* i);
    [LibraryImport(User)] public static partial int UpdateLayeredWindow(nint h, nint dst, POINT* pos, SIZE* size, nint src, POINT* sp, uint key, BLENDFUNCTION* b, uint flags);
    [LibraryImport(User)] public static partial int SetForegroundWindow(nint h);
    [LibraryImport(User)] public static partial nint SetFocus(nint h);
    [LibraryImport(User)] public static partial nint CreatePopupMenu();
    [LibraryImport(User)] public static partial int DestroyMenu(nint m);
    [LibraryImport(User, EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)] public static partial int AppendMenu(nint m, uint flags, nint id, string? text);
    [LibraryImport(User)] public static partial int TrackPopupMenuEx(nint m, uint flags, int x, int y, nint h, nint p);
    [LibraryImport(User, EntryPoint = "GetWindowTextW")] public static partial int GetWindowText(nint h, char* buf, int n);
    [LibraryImport(User, EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetWindowText(nint h, string s);
    [LibraryImport(User)] public static partial nint SetTimer(nint h, nint id, uint ms, nint proc);
    [LibraryImport(User)] public static partial int KillTimer(nint h, nint id);
    [LibraryImport(User, EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)] public static partial int MessageBox(nint h, string text, string title, uint type);

    [LibraryImport(Gdi)] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport(Gdi)] public static partial nint CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [LibraryImport(User)] public static partial int SetWindowRgn(nint h, nint region, int redraw);
    [LibraryImport(Gdi)] public static partial int DeleteDC(nint dc);
    [LibraryImport(Gdi)] public static partial nint CreateDIBSection(nint dc, BITMAPINFO* bi, uint usage, void** bits, nint sec, uint off);
    [LibraryImport(Gdi)] public static partial nint SelectObject(nint dc, nint o);
    [LibraryImport(Gdi)] public static partial int DeleteObject(nint o);
    [LibraryImport(Gdi)] public static partial int BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint op);
    [LibraryImport(Gdi)] public static partial int GdiFlush();
    [LibraryImport(Gdi, EntryPoint = "GetTextExtentPoint32W", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetTextExtentPoint32(nint dc, string text, int count, SIZE* size);
    [LibraryImport(Gdi)] public static partial int SetBkMode(nint dc, int mode);
    [LibraryImport(Gdi)] public static partial nint CreateSolidBrush(uint c);
    [LibraryImport(Gdi)] public static partial uint SetTextColor(nint dc, uint c);
    [LibraryImport(Gdi)] public static partial uint SetBkColor(nint dc, uint c);
    [LibraryImport(Gdi, EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFont(int h, int w, int e, int o, int weight, uint i, uint u, uint s, uint cs, uint op, uint cp, uint q, uint pf, string face);

    [LibraryImport(Kernel, EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(nint n);
    [LibraryImport(Kernel, EntryPoint = "LoadLibraryW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint LoadLibrary(string n);
    [LibraryImport(Kernel)] public static partial nint GetProcAddress(nint m, nint ordinal);
    [LibraryImport(Kernel, EntryPoint = "FindFirstChangeNotificationW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindFirstChangeNotification(string path, int subtree, uint filter);
    [LibraryImport(Kernel)] public static partial int FindNextChangeNotification(nint h);
    [LibraryImport(Kernel)] public static partial int FindCloseChangeNotification(nint h);
    [LibraryImport(Kernel)] public static partial uint WaitForSingleObject(nint h, uint ms);

    // ---- rustyfiles Dock integration: window discovery, placement, layered panels and the settings flyout

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const int WCA_ACCENT_POLICY = 19, ACCENT_DISABLED = 0, ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, MONITOR_DEFAULTTOPRIMARY = 1;

    [LibraryImport(User)] public static partial int EnumWindows(delegate* unmanaged<nint, nint, int> proc, nint lparam);
    [LibraryImport(User)] public static partial int EnumDisplayMonitors(nint hdc, RECT* clip, delegate* unmanaged<nint, nint, RECT*, nint, int> proc, nint lparam);
    [LibraryImport(User, EntryPoint = "GetMonitorInfoW")] public static partial int GetMonitorInfoEx(nint m, MONITORINFOEX* i);
    [LibraryImport(User)] public static partial int GetWindowRect(nint h, RECT* r);
    [LibraryImport(User)] public static partial int GetClientRect(nint h, RECT* r);
    [LibraryImport(User)] public static partial int ClientToScreen(nint h, POINT* p);
    [LibraryImport(User)] public static partial int IsWindowVisible(nint h);
    [LibraryImport(User)] public static partial int IsWindow(nint h);
    [LibraryImport(User, EntryPoint = "GetClassNameW")] public static partial int GetClassName(nint h, char* buf, int n);
    [LibraryImport(User, EntryPoint = "GetWindowLongPtrW")] public static partial nint GetWindowLongPtr(nint h, int index);
    [LibraryImport(User)] public static partial uint GetWindowThreadProcessId(nint h, uint* pid);
    [LibraryImport(User)] public static partial nint MonitorFromWindow(nint h, uint flags);
    [LibraryImport(User)] public static partial int TrackMouseEvent(TRACKMOUSEEVENT* e);
    [LibraryImport(User)] public static partial int InvalidateRect(nint h, RECT* r, int erase);
    [LibraryImport(User)] public static partial nint BeginPaint(nint h, PAINTSTRUCT* ps);
    [LibraryImport(User)] public static partial int EndPaint(nint h, PAINTSTRUCT* ps);
    [LibraryImport(User)] public static partial nint GetDC(nint h);
    [LibraryImport(User)] public static partial int ReleaseDC(nint h, nint dc);
    [LibraryImport(User)] public static partial int SetProcessDPIAware();
    [LibraryImport(User)] public static partial int SetWindowDisplayAffinity(nint hwnd, uint affinity);
    [LibraryImport(User)] public static partial int SetWindowCompositionAttribute(nint hwnd, WindowCompositionAttribData* data);
    [LibraryImport(User)] public static partial int SetProcessDpiAwarenessContext(nint value);
    [LibraryImport(User, EntryPoint = "GetMessageW")] public static partial int GetMessage(MSG* m, nint h, uint min, uint max);

    [LibraryImport(Kernel)] public static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport(Kernel)] public static partial int CloseHandle(nint h);
    [LibraryImport(Kernel, EntryPoint = "QueryFullProcessImageNameW")] public static partial int QueryFullProcessImageName(nint h, uint flags, char* buf, uint* size);

    [LibraryImport("shcore.dll")] public static partial int GetDpiForMonitor(nint monitor, int dpiType, uint* dx, uint* dy);
    [LibraryImport("dwmapi.dll")] public static partial int DwmGetColorizationColor(uint* color, int* opaque);
    [LibraryImport("dwmapi.dll")] public static partial int DwmSetWindowAttribute(nint h, uint attr, uint* v, uint size);
    [LibraryImport("uxtheme.dll", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetWindowTheme(nint h, string? app, string? ids);
    [LibraryImport("comctl32.dll")]
    public static partial int SetWindowSubclass(nint h, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);
    [LibraryImport("comctl32.dll")] public static partial nint DefSubclassProc(nint h, uint m, nint w, nint l);
    [LibraryImport("comdlg32.dll", EntryPoint = "ChooseColorW")] public static partial int ChooseColor(CHOOSECOLOR* c);
    [LibraryImport("shell32.dll", EntryPoint = "SHBrowseForFolderW")] public static partial nint SHBrowseForFolder(BROWSEINFO* b);
    [LibraryImport("shell32.dll", EntryPoint = "SHGetPathFromIDListW")] public static partial int SHGetPathFromIDList(nint pidl, char* path);
    [LibraryImport("ole32.dll")] public static partial void CoTaskMemFree(nint p);

    [LibraryImport(Plus)] public static partial int GdiplusStartup(nint* token, GdiplusInput* i, nint o);
    [LibraryImport(Plus)] public static partial int GdipCreateBitmapFromScan0(int w, int h, int stride, int fmt, void* scan, nint* bmp);
    [LibraryImport(Plus)] public static partial int GdipDisposeImage(nint i);
    [LibraryImport(Plus)] public static partial int GdipGetImageGraphicsContext(nint i, nint* g);
    [LibraryImport(Plus)] public static partial int GdipCreateFromHDC(nint dc, nint* g);
    [LibraryImport(Plus)] public static partial int GdipGraphicsClear(nint g, uint argb);
    [LibraryImport(Plus)] public static partial int GdipSetClipRect(nint g, float x, float y, float w, float h, int combine);
    [LibraryImport(Plus)] public static partial int GdipResetClip(nint g);
    [LibraryImport(Plus)] public static partial int GdipDrawPath(nint g, nint pen, nint path);
    [LibraryImport(Plus)] public static partial int GdipDeleteFontFamily(nint f);
    [LibraryImport(Plus)] public static partial int GdipDeleteGraphics(nint g);
    [LibraryImport(Plus)] public static partial int GdipSetSmoothingMode(nint g, int m);
    [LibraryImport(Plus)] public static partial int GdipSetPixelOffsetMode(nint g, int m);
    [LibraryImport(Plus)] public static partial int GdipTranslateWorldTransform(nint g, float x, float y, int order);
    [LibraryImport(Plus)] public static partial int GdipResetWorldTransform(nint g);
    [LibraryImport(Plus)] public static partial int GdipScaleWorldTransform(nint g, float x, float y, int order);
    [LibraryImport(Plus)] public static partial int GdipCreateSolidFill(uint argb, nint* b);
    [LibraryImport(Plus)] public static partial int GdipDeleteBrush(nint b);
    [LibraryImport(Plus)] public static partial int GdipCreatePen1(uint argb, float w, int unit, nint* p);
    [LibraryImport(Plus)] public static partial int GdipDeletePen(nint p);
    [LibraryImport(Plus)] public static partial int GdipFillEllipse(nint g, nint b, float x, float y, float w, float h);
    [LibraryImport(Plus)] public static partial int GdipDrawEllipse(nint g, nint p, float x, float y, float w, float h);
    [LibraryImport(Plus)] public static partial int GdipCreatePath(int mode, nint* p);
    [LibraryImport(Plus)] public static partial int GdipCreatePath2(float* points, byte* types, int count, int mode, nint* p);
    [LibraryImport(Plus)] public static partial int GdipDeletePath(nint p);
    [LibraryImport(Plus)] public static partial int GdipAddPathArc(nint p, float x, float y, float w, float h, float start, float sweep);
    [LibraryImport(Plus)] public static partial int GdipAddPathLine(nint p, float x1, float y1, float x2, float y2);
    [LibraryImport(Plus)] public static partial int GdipClosePathFigure(nint p);
    [LibraryImport(Plus)] public static partial int GdipFillPath(nint g, nint b, nint p);
    [LibraryImport(Plus)] public static partial int GdipGetPathWorldBounds(nint p, RectF* r, nint m, nint pen);
    [LibraryImport(Plus, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GdipAddPathString(nint p, string s, int len, nint family, int style, float em, RectF* layout, nint fmt);
    [LibraryImport(Plus, StringMarshalling = StringMarshalling.Utf16)] public static partial int GdipCreateFontFamilyFromName(string n, nint coll, nint* f);
    [LibraryImport(Plus)] public static partial int GdipGetEmHeight(nint f, int style, ushort* v);
    [LibraryImport(Plus)] public static partial int GdipGetCellAscent(nint f, int style, ushort* v);
    [LibraryImport(Plus)] public static partial int GdipStringFormatGetGenericTypographic(nint* f);

    /// <summary>
    /// Makes native menus and tooltips follow the app theme. These two exports have no names, so they may be missing on some Windows versions.
    /// </summary>
    public static void SetMenuTheme(bool dark)
    {
        nint ux = LoadLibrary("uxtheme.dll"), set = GetProcAddress(ux, 135), flush = GetProcAddress(ux, 136);
        if (set == 0 || flush == 0) return;
        ((delegate* unmanaged<int, int>)set)(dark ? 2 : 3);
        ((delegate* unmanaged<void>)flush)();
    }

    /// <summary>Reads the text of a window or control, up to 127 characters.</summary>
    public static string TextOf(nint h)
    {
        char* text = stackalloc char[128];
        int length = GetWindowText(h, text, 128);
        return new string(text, 0, length);
    }
}
