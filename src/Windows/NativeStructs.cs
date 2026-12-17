using System.Runtime.InteropServices;

namespace UsageBubbles;

// Data that Windows functions read or fill in. The layouts follow Microsoft's documentation.

[StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
[StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
[StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
[StructLayout(LayoutKind.Sequential)] struct RectF { public float X, Y, W, H; }
[StructLayout(LayoutKind.Sequential)] struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public POINT Pt; }
[StructLayout(LayoutKind.Sequential)] unsafe struct WNDCLASSEX
{
    public uint Size, Style; public delegate* unmanaged<nint, uint, nint, nint, nint> Proc;
    public int ClsExtra, WndExtra; public nint Instance, Icon, Cursor, Background; public char* Menu, Name; public nint IconSm;
}
[StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public uint Size; public RECT Monitor, Work; public uint Flags; }
[StructLayout(LayoutKind.Sequential)] struct BITMAPINFO
{
    public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, SizeImage;
    public int Xppm, Yppm; public uint ClrUsed, ClrImportant, Colors;
}
[StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
[StructLayout(LayoutKind.Sequential)] unsafe struct TOOLINFO
{
    public uint Size, Flags; public nint Hwnd, Id; public RECT Rect; public nint Instance; public char* Text; public nint Param, Reserved;
}
[StructLayout(LayoutKind.Sequential)] unsafe struct NMTTDISPINFO
{
    public nint From, IdFrom; public int Code; public char* Text; public fixed char Buffer[80]; public nint Instance; public uint Flags; public nint Param;
}
[StructLayout(LayoutKind.Sequential)] struct NMCUSTOMDRAW
{
    public nint From, IdFrom; public int Code, Padding; public uint Stage; public nint Dc; public RECT Rect; public nint Item; public uint State; public nint Param;
}
[StructLayout(LayoutKind.Sequential)] unsafe struct CHOOSECOLOR
{
    public uint Size; public nint Owner, Instance; public uint Result; public uint* Custom; public uint Flags; public nint Data, Hook, Template;
}
[StructLayout(LayoutKind.Sequential)] unsafe struct BROWSEINFO
{
    public nint Owner, Root; public char* Display, Title; public uint Flags; public nint Callback, Param; public int Image;
}
[StructLayout(LayoutKind.Sequential)] struct GdiplusInput { public uint Version; public nint Callback; public int NoThread, NoCodecs; }
[StructLayout(LayoutKind.Sequential)] unsafe struct MONITORINFOEX
{
    public uint Size; public RECT Monitor, Work; public uint Flags; public fixed char Device[32];
}
[StructLayout(LayoutKind.Sequential)] struct TRACKMOUSEEVENT { public uint Size, Flags; public nint Hwnd; public uint HoverTime; }
[StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint GradientColor; public int AnimationId; }
[StructLayout(LayoutKind.Sequential)] struct WindowCompositionAttribData { public int Attrib; public nint Data; public uint Size; }
[StructLayout(LayoutKind.Sequential)] unsafe struct PAINTSTRUCT
{
    public nint Dc; public int Erase; public RECT Paint; public int Restore, IncUpdate; public fixed byte Reserved[32];
}
