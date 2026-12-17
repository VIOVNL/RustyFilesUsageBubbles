using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>The hover text. All trackers share one Windows tooltip.</summary>
static unsafe class Tip
{
    const int MaxWidth = 500, StaysFor = 20_000; // pixels, milliseconds

    static nint _hwnd, _text;

    /// <summary>Creates the shared tooltip window.</summary>
    public static void Create()
    {
        _hwnd = CreateWindowEx(WS_EX_TOPMOST, "tooltips_class32", null, WS_POPUP | TTS_ALWAYSTIP | TTS_NOPREFIX,
            0, 0, 0, 0, 0, 0, PluginApp.Instance, 0);
        SendMessage(_hwnd, TTM_SETMAXTIPWIDTH, 0, MaxWidth); // a width also allows several lines
        SendMessage(_hwnd, TTM_SETDELAYTIME, TTDT_AUTOPOP, StaysFor);
    }

    /// <summary>Follows the dark or light theme.</summary>
    public static void SetTheme(bool dark) => SetWindowTheme(_hwnd, dark ? "DarkMode_Explorer" : null, null);

    /// <summary>Shows hover text for a tracker window, which is asked for the text when it is needed.</summary>
    public static void Add(nint hwnd)
    {
        var info = Info(hwnd);
        SendMessage(_hwnd, TTM_ADDTOOL, 0, (nint)(&info));
    }

    /// <summary>Stops showing hover text for a tracker window.</summary>
    public static void Remove(nint hwnd)
    {
        var info = Info(hwnd);
        SendMessage(_hwnd, TTM_DELTOOL, 0, (nint)(&info));
    }

    /// <summary>Takes the hover text away now, for example because a menu opens.</summary>
    public static void Hide() => SendMessage(_hwnd, TTM_POP, 0, 0);

    /// <summary>Copies text to memory that Windows can read until the next call.</summary>
    public static char* Text(string text)
    {
        Marshal.FreeHGlobal(_text);
        _text = Marshal.StringToHGlobalUni(text);
        return (char*)_text;
    }

    static TOOLINFO Info(nint hwnd) => new()
    {
        Size = (uint)sizeof(TOOLINFO), Flags = TTF_IDISHWND | TTF_SUBCLASS, Hwnd = hwnd, Id = hwnd, Text = LPSTR_TEXTCALLBACK
    };
}
