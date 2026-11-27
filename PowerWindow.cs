using System.Runtime.InteropServices;
using System.Diagnostics;

namespace BatteryMonitor;

internal readonly record struct BatterySnapshot(int? Percent, bool? OnAcPower, bool Charging, int? RemainingSeconds, BatteryChargeStatus? ChargeStatus)
{
    public static BatterySnapshot Read()
    {
        if (!Native.GetSystemPowerStatus(out var s)) return default;
        bool flagKnown = s.BatteryFlag != 255;
        bool absent = flagKnown && (s.BatteryFlag & 128) != 0;
        int? percent = !absent && s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : null;
        bool? ac = s.ACLineStatus switch { 0 => false, 1 => true, _ => null };
        bool charging = percent is < 100 && flagKnown && (s.BatteryFlag & 8) != 0 && ac != false;
        int? remaining = !absent && s.BatteryLifeTime <= int.MaxValue ? (int)s.BatteryLifeTime : null;
        return new(percent, ac, charging, remaining, (BatteryChargeStatus)s.BatteryFlag);
    }
}

internal sealed class PowerWindow : NativeWindow, IDisposable
{
    private const string Caption = "BatteryMonitor.PowerWindow.2";
    private const int WM_POWERBROADCAST = 0x0218, ActivateMessage = 0x8001;
    private const int PBT_POWERSETTINGCHANGE = 0x8013, PBT_APMPOWERSTATUSCHANGE = 0x000A,
        PBT_APMRESUMEAUTOMATIC = 0x0012, PBT_APMRESUMESUSPEND = 0x0007;
    private readonly List<IntPtr> registrations = new(2);
    public event Action<bool>? PowerChanged;
    public event Action? ActivateRequested;

    public PowerWindow()
    {
        // Hidden top-level window, not HWND_MESSAGE: receives resume broadcasts.
        CreateHandle(new CreateParams { Caption = Caption, Style = 0, ExStyle = 0x80 });
        Register(new Guid("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1")); // Battery percentage
        Register(new Guid("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548")); // AC/DC source
    }

    private void Register(Guid setting)
    {
        IntPtr registration = Native.RegisterPowerSettingNotification(Handle, ref setting, 0);
        if (registration != IntPtr.Zero) registrations.Add(registration);
        else Debug.WriteLine("Power notification unavailable; fallback polling remains active.");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_POWERBROADCAST)
        {
            int kind = m.WParam.ToInt32();
            if (kind is PBT_POWERSETTINGCHANGE or PBT_APMPOWERSTATUSCHANGE or PBT_APMRESUMEAUTOMATIC or PBT_APMRESUMESUSPEND)
                PowerChanged?.Invoke(kind is PBT_APMRESUMEAUTOMATIC or PBT_APMRESUMESUSPEND);
            m.Result = (IntPtr)1;
            return;
        }
        if (m.Msg == ActivateMessage)
        {
            ActivateRequested?.Invoke();
            return;
        }
        base.WndProc(ref m);
    }

    public static void ActivateExisting()
    {
        IntPtr hwnd = Native.FindWindow(null, Caption);
        if (hwnd != IntPtr.Zero) Native.PostMessage(hwnd, ActivateMessage, IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        foreach (IntPtr handle in registrations) Native.UnregisterPowerSettingNotification(handle);
        registrations.Clear();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PlaySound(string? sound, IntPtr module, uint flags);
}
