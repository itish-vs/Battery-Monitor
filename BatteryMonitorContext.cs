using System.Diagnostics;
using System.Reflection;

namespace BatteryMonitor;

internal sealed class BatteryMonitorContext : ApplicationContext
{
    private Settings settings;
    private readonly PowerWindow power;
    private readonly System.Windows.Forms.Timer fallback = new();
    private readonly AlertService alerts = new();
    private readonly ChargeEstimator estimator = new();
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem muteItem, hideItem;
    private readonly Icon icon;
    private MonitorForm? form;
    private AboutForm? aboutForm;
    private BatterySnapshot snapshot;
    private int? estimate, health;
    private Task<int?>? healthTask;
    private bool healthAttempted, disposed, closing, refreshing, confirmingExit;
    private bool configVisible;
    private string? lastTooltip;

    public BatteryMonitorContext(Settings settings, bool startInTray)
    {
        this.settings = settings;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BatteryMonitor.battery.ico")!)
        using (var original = new Icon(stream)) icon = (Icon)original.Clone();
        power = new PowerWindow();
        power.PowerChanged += reset => { if (reset) estimator.Reset(); RefreshBattery(); };
        power.ActivateRequested += ShowWindow;
        menu.Items.Add("Open Battery Monitor", null, (_, _) => ShowWindow());
        muteItem = new ToolStripMenuItem("Mute alerts") { Checked = settings.MuteAlerts };
        muteItem.Click += (_, _) => SetMute(!settings.MuteAlerts);
        menu.Items.Add(muteItem);
        menu.Items.Add("Reload config", null, (_, _) => ReloadConfig());
        hideItem = new ToolStripMenuItem("Minimise to tray");
        hideItem.Click += (_, _) => HideWindow();
        menu.Items.Add(hideItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => RequestExit());
        tray = new NotifyIcon { Icon = icon, Text = "Battery Monitor", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowWindow();
        tray.BalloonTipClicked += (_, _) => ShowWindow();
        fallback.Interval = settings.FallbackPollSeconds * 1000;
        fallback.Tick += (_, _) => RefreshBattery();
        // First read after initialization; registration can post an initial power event.
        RefreshBattery();
        fallback.Start();
        if (form == null && !startInTray && settings.ShowOnStartup) ShowWindow();
    }

    private void RefreshBattery()
    {
        if (closing || refreshing) return;
        refreshing = true;
        try
        {
            snapshot = BatterySnapshot.Read();
            estimate = estimator.Update(snapshot);
            string tooltip = $"Battery: {WindowTitle(snapshot)}";
            if (tooltip != lastTooltip) { tray.Text = tooltip; lastTooltip = tooltip; }
            AlertState next = AlertService.Evaluate(snapshot, settings, alerts.State);
            if (alerts.Transition(next))
            {
                hideItem.Enabled = next == AlertState.None;
                if (next == AlertState.None) form?.SetAlertLock(AlertState.None);
                else
                {
                    // Capture the active monitor before this process shows or activates any UI.
                    Rectangle workArea = WindowAttention.ForegroundWorkArea();
                    string title = next == AlertState.High ? "Upper battery limit reached" : "Low battery warning";
                    tray.ShowBalloonTip(5000, title, $"Battery is at {snapshot.Percent}%.", ToolTipIcon.Info);
                    PresentAlert(workArea, next);
                    if (!alerts.Play(settings)) tray.ShowBalloonTip(5000, "Battery Monitor", "Alert sound unavailable. Check WAV path in appsettings.json.", ToolTipIcon.Warning);
                }
            }
            UpdateForm();
        }
        finally { refreshing = false; }
    }

    // Match the original Windows battery status flags and title format.
    internal static string StatusText(BatterySnapshot state)
    {
        if (state.Percent == null) return state.ChargeStatus == BatteryChargeStatus.NoSystemBattery ? "No battery" : "Unavailable";
        if (state.ChargeStatus is BatteryChargeStatus flags && flags != BatteryChargeStatus.Unknown)
            return flags == 0 ? "Discharging" : flags.ToString();
        return state.Charging ? "Charging" : state.OnAcPower == true ? "Plugged in" :
            state.OnAcPower == false ? "Discharging" : "Power source unknown";
    }

    internal static string WindowTitle(BatterySnapshot state) =>
        $"{(state.Percent is int p ? $"{p}%" : "N/A")} | {StatusText(state)}";

    private void ShowWindow() => ShowWindowCore(null);

    private void PresentAlert(Rectangle workArea, AlertState episode)
    {
        if (aboutForm is { IsDisposed: false } dialog && form is { IsDisposed: false } owner)
        {
            // An owned modal dialog disables the monitor. Unwind it before foreground activation.
            dialog.Close();
            owner.BeginInvoke(new Action(() =>
            {
                if (!closing && alerts.State == episode) ShowWindowCore(workArea);
            }));
            return;
        }
        ShowWindowCore(workArea);
    }

    private void ShowWindowCore(Rectangle? alertArea)
    {
        if (closing) return;
        if (alertArea == null && aboutForm is { IsDisposed: false } dialog) { dialog.Activate(); return; }
        if (form == null || form.IsDisposed)
        {
            form = new MonitorForm(icon, settings, configVisible);
            form.MuteChanged += SetMute;
            form.ConfigChanged += value => configVisible = value;
            form.ExitRequested += RequestExit;
            form.AboutRequested += ShowAbout;
            var created = form;
            created.FormClosed += (_, _) => { if (ReferenceEquals(form, created)) form = null; };
        }
        UpdateForm(force: true);
        if (alertArea is Rectangle area) form.PresentThresholdAlert(area, alerts.State);
        else
        {
            form.SetAlertLock(alerts.State);
            form.Show();
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            form.Activate();
        }
        if (settings.ShowBatteryHealth && !healthAttempted) ReadHealth();
    }

    private void HideWindow()
    {
        if (!closing && alerts.State != AlertState.None) return;
        var old = form;
        if (old == null) return;
        form = null;
        if (aboutForm is { IsDisposed: false } dialog) dialog.Close();
        if (!old.IsDisposed) old.CloseForTray();
        if (!old.IsDisposed) old.Dispose();
    }

    private void UpdateForm(bool force = false)
    {
        if (form == null || form.IsDisposed) return;
        if (force || (form.Visible && form.WindowState != FormWindowState.Minimized))
            form.Render(snapshot, estimate, health, settings.ShowBatteryHealth, healthAttempted && healthTask != null);
        else form.Cache(snapshot, estimate, health, settings.ShowBatteryHealth, healthAttempted && healthTask != null);
    }

    private void ReadHealth()
    {
        healthAttempted = true;
        var pending = Task.Run(BatteryHealth.Read);
        healthTask = pending;
        // Marshal via the captured WinForms synchronization context; do not hold a form reference.
        _ = FinishHealthAsync(pending);
        UpdateForm();
    }

    private async Task FinishHealthAsync(Task<int?> pending)
    {
        try { health = await pending; }
        catch (Exception ex) { Debug.WriteLine(ex); health = null; }
        if (closing) return;
        healthTask = null;
        UpdateForm();
    }

    private void SetMute(bool value)
    {
        settings.MuteAlerts = value;
        muteItem.Checked = value;
        form?.SetMute(value);
        if (value) alerts.Stop();
        // Unmuting never replays an alert already delivered for this threshold episode.
    }

    private void ReloadConfig()
    {
        try
        {
            var next = Settings.Load();
            settings = next;
            fallback.Interval = next.FallbackPollSeconds * 1000;
            SetMute(next.MuteAlerts);
            form?.ApplySettings(next);
            RefreshBattery();
            if (form != null && next.ShowBatteryHealth && !healthAttempted) ReadHealth();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Invalid configuration", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void ShowAbout()
    {
        if (closing || form is not { IsDisposed: false } owner || aboutForm != null) return;
        using var dialog = new AboutForm();
        aboutForm = dialog;
        try { dialog.ShowDialog(owner); }
        finally { aboutForm = null; }
    }

    private void RequestExit()
    {
        if (closing || confirmingExit) return;
        confirmingExit = true;
        try
        {
            if (MessageBox.Show("Exit Battery Monitor? Battery alerts will stop.", "Confirm exit", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) ExitThread();
        }
        finally { confirmingExit = false; }
    }

    protected override void ExitThreadCore()
    {
        closing = true;
        HideWindow();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = closing = true;
            fallback.Stop(); fallback.Dispose();
            alerts.Dispose(); power.Dispose();
            HideWindow(); tray.Visible = false; tray.Dispose(); menu.Dispose(); icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
