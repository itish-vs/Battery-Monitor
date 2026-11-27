using System.Diagnostics;

namespace BatteryMonitor;

internal enum AlertState { None, Low, High }

internal sealed class AlertService : IDisposable
{
    private readonly System.Windows.Forms.Timer timer = new();
    private bool playing;
    private string? soundPath;
    private long endAt;
    public AlertState State { get; private set; }
    public AlertService() => timer.Tick += (_, _) => Tick();

    public static AlertState Evaluate(BatterySnapshot battery, Settings settings, AlertState current)
    {
        // A triggered episode is latched until AC power actually changes in the
        // required direction. Unknown readings or threshold/config changes do not unlock it.
        if (current == AlertState.High && battery.OnAcPower != false) return current;
        if (current == AlertState.Low && battery.OnAcPower != true) return current;
        if (battery.Percent is not int percent || battery.OnAcPower is not bool ac) return AlertState.None;
        if (ac && percent >= settings.UpperThreshold) return AlertState.High;
        if (!ac && percent <= settings.LowerThreshold) return AlertState.Low;
        return AlertState.None;
    }

    public bool Transition(AlertState next)
    {
        if (State == next) return false;
        Stop();
        State = next;
        return true;
    }

    public bool Play(Settings settings)
    {
        if (State == AlertState.None || settings.MuteAlerts) return true;
        Stop();
        try
        {
            soundPath = Settings.ResolveSound(State == AlertState.High ? settings.FullBatterySound : settings.LowBatterySound);
            if (!File.Exists(soundPath)) { soundPath = null; return false; }
            // Original WAV, asynchronous playback, two-second cadence, no idle timer.
            playing = Native.PlaySound(soundPath, IntPtr.Zero, 0x00020000 | 0x0001 | 0x0002);
            if (!playing) { soundPath = null; return false; }
            endAt = Environment.TickCount64 + settings.AlertDurationSeconds * 1000L;
            timer.Interval = Math.Min(2000, settings.AlertDurationSeconds * 1000);
            timer.Start();
            return true;
        }
        catch (Exception ex) { Debug.WriteLine(ex); Stop(); return false; }
    }

    private void Tick()
    {
        long left = endAt - Environment.TickCount64;
        if (left <= 0 || soundPath == null) { Stop(); return; }
        if (!Native.PlaySound(soundPath, IntPtr.Zero, 0x00020000 | 0x0001 | 0x0002)) { Stop(); return; }
        timer.Interval = (int)Math.Min(2000, left);
    }
    public void Stop()
    {
        timer.Stop();
        if (playing) Native.PlaySound(null, IntPtr.Zero, 0);
        playing = false; soundPath = null;
    }
    public void Dispose() { Stop(); timer.Dispose(); }
}
