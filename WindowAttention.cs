using System.Runtime.InteropServices;

namespace BatteryMonitor;

internal static class WindowAttention
{
    public static Rectangle ForegroundWorkArea()
    {
        IntPtr foreground = GetForegroundWindow();
        return (foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.FromPoint(Cursor.Position)).WorkingArea;
    }

    public static void RequestForeground(IntPtr hwnd)
    {
        // Windows may deny foreground activation; never inject input or attach other threads.
        SetForegroundWindow(hwnd);
        if (GetForegroundWindow() == hwnd) return;
        var flash = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = hwnd,
            Flags = 3, Count = 5, Timeout = 0 // FLASHW_ALL, bounded fallback
        };
        FlashWindowEx(ref flash);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags, Count, Timeout;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
}
