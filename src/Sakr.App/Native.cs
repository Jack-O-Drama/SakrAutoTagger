using System.Runtime.InteropServices;

namespace Sakr.App;

/// Chamadas do Windows que o WPF não oferece.
internal static class Native
{
    public const int ChildWindow = 0x40000000, Visible = 0x10000000, ClipSiblings = 0x04000000, ClipChildren = 0x02000000, NotifyParent = 0x0100;

    public const int Size = 0x0005, Paint = 0x000F, EraseBackground = 0x0014, HitTest = 0x0084, MouseMove = 0x0200, LeftDown = 0x0201, LeftUp = 0x0202, LeftDouble = 0x0203,
        RightDown = 0x0204, RightUp = 0x0205, MiddleDown = 0x0207, MiddleUp = 0x0208, MouseWheel = 0x020A, CaptureChanged = 0x0215, Beat = 0x0401;

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWindowExW(int extended, string type, string title, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);

    [DllImport("user32.dll")]
    public static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    public static extern bool PostMessageW(nint window, int message, nint wide, nint @long);

    [DllImport("user32.dll")]
    public static extern bool ValidateRect(nint window, nint area);

    [DllImport("user32.dll")]
    public static extern nint SetCapture(nint window);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern bool ScreenToClient(nint window, ref Point point);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(nint window, out Rect area);

    [DllImport("user32.dll")]
    public static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    public static extern int ReleaseDC(nint window, nint device);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    /// Espera o Windows terminar de compor a tela.
    [DllImport("dwmapi.dll")]
    public static extern int DwmFlush();

    [DllImport("gdi32.dll")]
    public static extern nint CreateCompatibleDC(nint device);

    [DllImport("gdi32.dll")]
    public static extern nint CreateCompatibleBitmap(nint device, int width, int height);

    [DllImport("gdi32.dll")]
    public static extern nint SelectObject(nint device, nint item);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(nint item);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteDC(nint device);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    [DllImport("winmm.dll")]
    public static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll")]
    public static extern uint timeEndPeriod(uint milliseconds);

    /// Barra de título escura. Windows antigos ignoram.
    public static void UseDarkTitleBar(nint window)
    {
        int dark = 1;
        _ = DwmSetWindowAttribute(window, 20, ref dark, sizeof(int));
    }
}
