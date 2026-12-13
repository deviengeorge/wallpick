using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.Graphics.Imaging;

namespace Wallpick;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        Rect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaper { }

    public static string CurrentWallpaper()
    {
        try
        {
            var desktop = (IDesktopWallpaper)new DesktopWallpaper();
            return desktop.GetWallpaper(desktop.GetMonitorDevicePathAt(0));
        }
        catch (COMException) { return ""; }
    }

    /// <summary>screen = null sets every monitor, otherwise only the one at those bounds.</summary>
    public static async Task SetWallpaper(string path, RectInt32? screen)
    {
        // Windows 10 cannot use webp as a wallpaper on every machine, so hand it a png.
        if (Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase)) path = await ToPng(path);
        var desktop = (IDesktopWallpaper)new DesktopWallpaper();
        string? monitor = null;
        if (screen is { } s)
            for (uint i = 0; i < desktop.GetMonitorDevicePathCount(); i++)
            {
                var id = desktop.GetMonitorDevicePathAt(i);
                try
                {
                    var r = desktop.GetMonitorRECT(id);
                    if (r.Left == s.X && r.Top == s.Y) monitor = id;
                }
                catch (COMException) { } // disconnected monitors are still listed
            }
        desktop.SetWallpaper(monitor, path);
    }

    static async Task<string> ToPng(string path)
    {
        var target = Path.Combine(Config.CacheDir, "current-" + Path.GetFileNameWithoutExtension(path) + ".png");
        using var source = File.OpenRead(path);
        var decoder = await BitmapDecoder.CreateAsync(source.AsRandomAccessStream());
        using var bitmap = await decoder.GetSoftwareBitmapAsync();
        using var output = File.Create(target);
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output.AsRandomAccessStream());
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        return target;
    }

    public delegate IntPtr SubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] public static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, IntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] public static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLong(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out PointInt32 point);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Parses "Alt+W", "Ctrl+Shift+F9" into RegisterHotKey arguments.</summary>
    public static bool TryParseHotkey(string text, out uint modifiers, out uint key)
    {
        modifiers = 0x4000; // no auto-repeat
        key = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            switch (part.ToUpperInvariant())
            {
                case "ALT": modifiers |= 1; break;
                case "CTRL": modifiers |= 2; break;
                case "SHIFT": modifiers |= 4; break;
                case "WIN": modifiers |= 8; break;
                case var p when p.Length == 1 && char.IsAsciiLetterOrDigit(p[0]): key = p[0]; break;
                case var p when p.StartsWith('F') && uint.TryParse(p[1..], out var n) && n is >= 1 and <= 24: key = 0x6F + n; break;
                default: return false;
            }
        return key != 0;
    }
}
