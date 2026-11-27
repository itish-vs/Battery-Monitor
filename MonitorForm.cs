using System.Diagnostics;

namespace BatteryMonitor;

internal sealed class MonitorForm : Form
{
    private readonly Label percent = new() { AutoSize = true, Text = "--%" };
    private readonly Label status = new() { AutoSize = true, Text = "Battery unavailable" };
    private readonly Label time = new() { AutoSize = true, Text = "Time remaining: N/A" };
    private readonly Label health = new() { AutoSize = true, Text = "Battery health: N/A" };
    private readonly Label thresholdText = new() { AutoSize = true, Margin = Padding.Empty };
    private readonly Label alertText = new() { AutoSize = true, Margin = Padding.Empty };
    private readonly BatteryControl battery = new() { Size = new Size(148, 88), Margin = new Padding(0, 0, 12, 0) };
    private readonly GradientProgressBar progress = new() { Height = 14, Dock = DockStyle.Top, Margin = new Padding(0, 9, 0, 12) };
    private readonly ToggleSwitch mute = new() { Text = "Mute alerts" };
    private readonly ToggleSwitch config = new() { Text = "View config" };
    private readonly TableLayoutPanel root = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(20) };
    private readonly TableLayoutPanel limits = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Top, Padding = new Padding(10), BackColor = Color.FromArgb(239, 242, 246), Margin = new Padding(0, 3, 0, 7) };
    private readonly System.Windows.Forms.Timer animation = new() { Interval = 40 };
    private readonly FlowLayoutPanel alertPanel = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Top, Padding = new Padding(10), Margin = new Padding(0, 6, 0, 5) };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Font percentFont = new("Segoe UI", 30, FontStyle.Bold);
    private readonly Font statusFont = new("Segoe UI Semibold", 11, FontStyle.Regular);
    private readonly Font baseFont = new("Segoe UI", 11, FontStyle.Regular);
    private BatterySnapshot cached, lastRendered;
    private int? lastRenderedTime, lastRenderedHealth;
    private bool lastRenderedHealthEnabled, lastRenderedHealthLoading;
    private int? cachedTime, cachedHealth;
    private bool cachedHealthEnabled, cachedHealthLoading, canClose, syncing, initialized, rendered;
    private long lastTick, lastBatteryFrame, chargingStart;
    private bool wasCharging, disposingForm, windowActive;
    private FormWindowState previousWindowState;
    private AlertState lockedAlert;
    public event Action<bool>? MuteChanged, ConfigChanged;
    public event Action? ExitRequested, AboutRequested;

    public MonitorForm(Icon icon, Settings settings, bool showConfig)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = baseFont;
        Text = "Battery Monitor";
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        BackColor = Color.White;
        ForeColor = Color.Black;
        percent.Font = percentFont;
        status.Font = statusFont;
        thresholdText.Font = statusFont;
        alertText.Font = statusFont;
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(root);
        var hero = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Top, Margin = Padding.Empty };
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hero.Controls.Add(battery, 0, 0);
        var detail = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
        detail.Controls.Add(percent); detail.Controls.Add(status);
        hero.Controls.Add(detail, 1, 0);
        AddRow(hero); AddRow(progress); AddRow(time); AddRow(health);
        alertPanel.Controls.Add(alertText);
        AddRow(alertPanel);
        alertPanel.Visible = false;
        var switches = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 0) };
        mute.Margin = new Padding(0, 0, 14, 0); config.Margin = Padding.Empty;
        switches.Controls.Add(mute); switches.Controls.Add(config); AddRow(switches);
        limits.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        limits.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        limits.Controls.Add(thresholdText, 0, 0); AddRow(limits);
        var footer = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, 12, 0, 0) };
        var credit = new Label { Text = "© Itish Nigam", AutoSize = true, ForeColor = Color.Black, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        var about = new Button { Text = "?", AccessibleName = "About Battery Monitor", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, ForeColor = Color.Black, Cursor = Cursors.Hand, Margin = new Padding(3, 0, 0, 0), Padding = Padding.Empty, TabStop = true };
        about.FlatAppearance.BorderSize = 0;
        about.Click += (_, _) => AboutRequested?.Invoke();
        footer.Controls.Add(credit);
        footer.Controls.Add(about);
        AddRow(footer);
        config.Checked = showConfig;
        limits.Visible = showConfig;
        ApplySettings(settings);
        mute.CheckedChanged += (_, _) => { if (!syncing) MuteChanged?.Invoke(mute.Checked); };
        config.CheckedChanged += (_, _) =>
        {
            // Instant autosized reveal: no fixed 30-pixel cap or intermediate clipping.
            limits.Visible = config.Checked;
            ConfigChanged?.Invoke(config.Checked);
            root.PerformLayout();
            PerformLayout();
        };
        animation.Tick += Animate;
        initialized = true;
        ResumeLayout(true);
    }

    private void AddRow(Control control)
    {
        int row = root.RowCount++;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(control, 0, row);
    }

    public void ApplySettings(Settings settings)
    {
        SetText(thresholdText, $"Upper limit: {settings.UpperThreshold:G}%   |   Lower limit: {settings.LowerThreshold:G}%");
        health.Visible = settings.ShowBatteryHealth;
        SetMute(settings.MuteAlerts);
    }
    public void SetMute(bool value) { syncing = true; try { mute.Checked = value; } finally { syncing = false; } }
    private bool CanRender => Visible && WindowState != FormWindowState.Minimized && !IsDisposed && !disposingForm;
    private bool CanAnimate => CanRender && windowActive;
    private static void SetText(Control label, string value) { if (label.Text != value) label.Text = value; }

    public void Cache(BatterySnapshot snapshot, int? estimate, int? batteryHealth, bool showHealth, bool loading)
    {
        cached = snapshot; cachedTime = estimate; cachedHealth = batteryHealth; cachedHealthEnabled = showHealth; cachedHealthLoading = loading;
        UpdateWindowTitle();
    }

    // Windows shares the native caption with the taskbar label.
    // Keep the application name visible when restored and live status when minimised.
    private void UpdateWindowTitle() => SetText(this,
        WindowState == FormWindowState.Minimized
            ? BatteryMonitorContext.WindowTitle(cached)
            : "Battery Monitor");
    public void Render(BatterySnapshot snapshot, int? estimate, int? batteryHealth, bool showHealth, bool loading)
    {
        Cache(snapshot, estimate, batteryHealth, showHealth, loading);
        if (rendered && snapshot == lastRendered && estimate == lastRenderedTime && batteryHealth == lastRenderedHealth &&
            showHealth == lastRenderedHealthEnabled && loading == lastRenderedHealthLoading)
        {
            UpdateAnimation();
            return;
        }
        lastRendered = snapshot; lastRenderedTime = estimate; lastRenderedHealth = batteryHealth;
        lastRenderedHealthEnabled = showHealth; lastRenderedHealthLoading = loading;
        bool activeCharging = snapshot.Charging && snapshot.Percent is < 100;
        if (activeCharging && !wasCharging) chargingStart = clock.ElapsedMilliseconds;
        wasCharging = activeCharging;
        SetText(percent, snapshot.Percent is int p ? $"{p}%" : "--%");
        SetText(status, $"Status: {(activeCharging ? "Charging" : BatteryMonitorContext.StatusText(snapshot))}");
        string duration = activeCharging ? $"Time to full: {(estimate is int seconds ? FormatTime(seconds) : "Calculating…")}" :
            snapshot.OnAcPower == true ? "Connected to AC power" : $"Time remaining: {FormatTime(snapshot.RemainingSeconds)}";
        SetText(time, duration);
        health.Visible = showHealth;
        if (showHealth) SetText(health, $"Battery health: {(loading ? "Checking…" : batteryHealth is int h ? $"{h}%" : "N/A")}");
        battery.SetBattery(snapshot.Percent, activeCharging);
        progress.SetValue(snapshot.Percent, rendered && CanAnimate);
        rendered = true;
        UpdateAnimation();
    }
    private static string FormatTime(int? seconds)
    {
        if (seconds is not int value || value <= 0) return "N/A";
        var span = TimeSpan.FromSeconds(value);
        return $"{(int)span.TotalHours}h {span.Minutes}m";
    }
    private void UpdateAnimation()
    {
        if (!CanAnimate)
        {
            animation.Stop();
            // A visible inactive window still shows the actual charge, without motion.
            if (CanRender && rendered)
            {
                progress.SetValue(lastRendered.Percent, animate: false);
                if (wasCharging) battery.Animate(0);
            }
            return;
        }
        bool enable = wasCharging || progress.NeedsAnimation;
        if (enable && !animation.Enabled)
        {
            lastTick = clock.ElapsedMilliseconds;
            chargingStart = lastTick;
            lastBatteryFrame = lastTick - 100;
            animation.Interval = progress.NeedsAnimation ? 40 : 100;
            animation.Start();
        }
        else if (!enable) animation.Stop();
    }
    private void Animate(object? sender, EventArgs e)
    {
        if (!CanAnimate) { UpdateAnimation(); return; }
        long now = clock.ElapsedMilliseconds;
        progress.Advance(Math.Min(0.2f, (now - lastTick) / 1000f)); lastTick = now;
        if (wasCharging && now - lastBatteryFrame >= 95) { battery.Animate(now - chargingStart); lastBatteryFrame = now; }
        int interval = progress.NeedsAnimation ? 40 : 100;
        if (animation.Interval != interval) animation.Interval = interval;
        UpdateAnimation();
    }
    protected override void OnActivated(EventArgs e)
    {
        windowActive = true;
        base.OnActivated(e);
        if (initialized && CanRender)
            Render(cached, cachedTime, cachedHealth, cachedHealthEnabled, cachedHealthLoading);
    }
    protected override void OnDeactivate(EventArgs e)
    {
        windowActive = false;
        if (initialized) UpdateAnimation();
        base.OnDeactivate(e);
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!initialized) return;
        if (CanRender) Render(cached, cachedTime, cachedHealth, cachedHealthEnabled, cachedHealthLoading); else animation.Stop();
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!initialized) return;
        if (lockedAlert != AlertState.None && WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
            return;
        }
        if (previousWindowState == WindowState) return;
        previousWindowState = WindowState;
        UpdateWindowTitle();
        if (!CanRender) animation.Stop();
        else Render(cached, cachedTime, cachedHealth, cachedHealthEnabled, cachedHealthLoading);
    }

    // Native minimise button, system menu, keyboard and taskbar minimise requests.
    protected override void WndProc(ref Message m)
    {
        const int WM_SYSCOMMAND = 0x0112, SC_MINIMIZE = 0xF020;
        if (lockedAlert != AlertState.None && m.Msg == WM_SYSCOMMAND &&
            (m.WParam.ToInt64() & 0xFFF0) == SC_MINIMIZE)
        {
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    // Called only when a new threshold episode begins, never on recurring fallback polls.
    public void PresentThresholdAlert(Rectangle workArea, AlertState episode)
    {
        SetAlertLock(episode);
        WindowState = FormWindowState.Normal;
        StartPosition = FormStartPosition.Manual;
        // Move onto the target screen before measuring final size: PerMonitorV2 may rescale it.
        Location = new Point(workArea.Left + workArea.Width / 2 - Width / 2,
            workArea.Top + workArea.Height / 2 - Height / 2);
        Show();
        PerformLayout();
        Location = new Point(workArea.Left + Math.Max(0, (workArea.Width - Width) / 2),
            workArea.Top + Math.Max(0, (workArea.Height - Height) / 2));
        // Stay above ordinary windows until the required charger action.
        // Windows may still deny keyboard focus or hide windows in special desktops.
        TopMost = true;
        BringToFront();
        Activate();
        Focus();
        WindowAttention.RequestForeground(Handle);
    }

    public void SetAlertLock(AlertState episode)
    {
        if (lockedAlert == episode) return;
        lockedAlert = episode;
        bool active = episode != AlertState.None;
        MinimizeBox = !active;
        TopMost = active;
        if (active)
        {
            alertPanel.BackColor = episode == AlertState.High
                ? Color.FromArgb(230, 246, 236) : Color.FromArgb(255, 235, 234);
            SetText(alertText, episode == AlertState.High
                ? "Upper limit reached. Unplug charger."
                : "Lower limit reached. Connect charger.");
            alertPanel.AccessibleName = alertText.Text;
        }
        alertPanel.Visible = active;
        root.PerformLayout();
        PerformLayout();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!canClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            BeginInvoke(new Action(() => ExitRequested?.Invoke()));
        }
        base.OnFormClosing(e);
    }
    public void CloseForTray() { canClose = true; Close(); }
    protected override void Dispose(bool disposing)
    {
        bool release = disposing && !disposingForm;
        if (release) { disposingForm = true; initialized = false; animation.Stop(); animation.Dispose(); }
        base.Dispose(disposing);
        if (release) { percentFont.Dispose(); statusFont.Dispose(); baseFont.Dispose(); }
    }
}
