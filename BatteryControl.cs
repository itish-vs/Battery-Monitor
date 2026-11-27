using System.Drawing.Drawing2D;

namespace BatteryMonitor;

internal static class BatteryPalette
{
    public static Color For(int? percent) => percent switch
    {
        null => Color.FromArgb(145, 155, 163),
        >= 90 => Color.FromArgb(22, 130, 76),
        > 50 => Color.FromArgb(93, 183, 80),
        > 25 => Color.FromArgb(230, 137, 20),
        _ => Color.FromArgb(211, 48, 55)
    };

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) return path;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class BatteryControl : Control
{
    private int? percent;
    private bool charging;
    private float phase;
    private Bitmap? shell;
    private GraphicsPath? outline, inner;
    private LinearGradientBrush? staticFill, chargingFill;
    private RectangleF interior;
    private PointF[]? bolt;
    private Pen? boltPen;
    private readonly SolidBrush boltBrush = new(Color.White);

    public BatteryControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleName = "Battery level";
        AccessibleRole = AccessibleRole.Graphic;
    }

    public void SetBattery(int? level, bool isCharging)
    {
        if (percent == level && charging == isCharging) return;
        bool colourChanged = BatteryPalette.For(percent) != BatteryPalette.For(level);
        percent = level;
        if (charging != isCharging) phase = 0;
        charging = isCharging;
        if (colourChanged) { staticFill?.Dispose(); staticFill = null; }
        AccessibleDescription = level is int n ? $"{n}%{(charging ? ", charging" : "")}" : "Battery unavailable";
        Invalidate();
    }

    public void Animate(long elapsedMs)
    {
        if (!charging) return;
        // Smooth triangular wave, 2.4-second loop. Actual percentage is always the minimum fill.
        float position = (elapsedMs % 2400) / 2400f;
        float next = 1 - Math.Abs(position * 2 - 1);
        if (Math.Abs(next - phase) < .001f) return;
        phase = next;
        Invalidate();
    }

    private void ClearGeometry()
    {
        shell?.Dispose(); shell = null;
        outline?.Dispose(); outline = null;
        inner?.Dispose(); inner = null;
        staticFill?.Dispose(); staticFill = null;
        chargingFill?.Dispose(); chargingFill = null;
        bolt = null;
        boltPen?.Dispose(); boltPen = null;
    }

    protected override void OnSizeChanged(EventArgs e) { ClearGeometry(); base.OnSizeChanged(e); }
    protected override void OnBackColorChanged(EventArgs e) { ClearGeometry(); base.OnBackColorChanged(e); }

    private void EnsureGeometry()
    {
        if (shell != null || Width < 20 || Height < 20) return;
        float scale = Math.Min((Width - 4) / 146f, (Height - 4) / 78f);
        float x = (Width - 146 * scale) / 2, y = (Height - 78 * scale) / 2;
        RectangleF R(float a, float b, float w, float h) => new(x + a * scale, y + b * scale, w * scale, h * scale);
        var body = R(2, 5, 130, 68);
        interior = R(8, 11, 118, 56);
        outline = BatteryPalette.Rounded(body, 11 * scale);
        inner = BatteryPalette.Rounded(interior, 6 * scale);
        shell = new Bitmap(Width, Height);
        using (var g = Graphics.FromImage(shell))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            using var empty = new SolidBrush(Color.FromArgb(231, 239, 235));
            using var cap = BatteryPalette.Rounded(R(135, 26, 9, 26), 3 * scale);
            using var edge = new Pen(Color.FromArgb(67, 86, 83), Math.Max(1, 2.8f * scale));
            using var capBrush = new SolidBrush(edge.Color);
            g.FillPath(empty, inner);
            g.DrawPath(edge, outline);
            g.FillPath(capBrush, cap);
        }
        PointF P(float a, float b) => new(x + a * scale, y + b * scale);
        bolt = [P(73, 16), P(52, 42), P(65, 42), P(59, 63), P(84, 33), P(70, 33)];
        boltPen = new Pen(Color.FromArgb(21, 115, 71), Math.Max(1, scale));
        chargingFill = new LinearGradientBrush(interior, Color.FromArgb(21, 140, 83), Color.FromArgb(134, 239, 172), LinearGradientMode.Horizontal);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureGeometry();
        if (shell == null || inner == null) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImageUnscaled(shell, 0, 0);
        if (percent is int n && n > 0 || charging)
        {
            float fraction = (percent ?? 0) / 100f;
            if (charging) fraction += (1 - fraction) * phase;
            float width = interior.Width * Math.Clamp(fraction, 0, 1);
            if (width > 0)
            {
                if (staticFill == null)
                {
                    Color c = BatteryPalette.For(percent);
                    staticFill = new LinearGradientBrush(interior, ControlPaint.Light(c, .45f), c, LinearGradientMode.Vertical);
                }
                var saved = g.Save();
                g.SetClip(inner, CombineMode.Intersect);
                g.FillRectangle(charging ? chargingFill! : staticFill, interior.X, interior.Y, width, interior.Height);
                g.Restore(saved);
            }
        }
        if (charging && bolt != null && boltPen != null)
        {
            g.FillPolygon(boltBrush, bolt);
            g.DrawPolygon(boltPen, bolt);
        }
        base.OnPaint(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ClearGeometry(); boltBrush.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class GradientProgressBar : Control
{
    private int target;
    private float shown;
    private Color color = BatteryPalette.For(null);
    private LinearGradientBrush? gradient;
    private GraphicsPath? track;
    private readonly SolidBrush trackBrush = new(Color.FromArgb(231, 234, 239));
    public bool NeedsAnimation => Math.Abs(shown - target) > .05f;
    public GradientProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Battery percentage";
    }
    public void SetValue(int? percent, bool animate)
    {
        int next = percent ?? 0;
        var nextColor = BatteryPalette.For(percent);
        bool changed = target != next || color != nextColor || (!animate && shown != next);
        if (color != nextColor) { color = nextColor; gradient?.Dispose(); gradient = null; }
        target = next;
        if (!animate) shown = target;
        if (changed) { AccessibleDescription = percent is int p ? $"{p}%" : "Unavailable"; Invalidate(); }
    }
    public void Advance(float dt)
    {
        if (!NeedsAnimation) return;
        float step = Math.Max(1, dt * 220);
        shown = Math.Abs(target - shown) <= step ? target : shown + Math.Sign(target - shown) * step;
        Invalidate();
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        track?.Dispose(); track = null;
        gradient?.Dispose(); gradient = null;
        base.OnSizeChanged(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2) return;
        RectangleF r = new(1, 1, Width - 2, Height - 2);
        track ??= BatteryPalette.Rounded(r, r.Height / 2);
        gradient ??= new LinearGradientBrush(r, ControlPaint.Light(color, .5f), color, LinearGradientMode.Horizontal);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(trackBrush, track);
        if (shown > 0)
        {
            var saved = e.Graphics.Save();
            e.Graphics.SetClip(track, CombineMode.Intersect);
            e.Graphics.FillRectangle(gradient, r.X, r.Y, r.Width * shown / 100f, r.Height);
            e.Graphics.Restore(saved);
        }
        base.OnPaint(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { track?.Dispose(); gradient?.Dispose(); trackBrush.Dispose(); }
        base.Dispose(disposing);
    }
}

// Native checkbox semantics (keyboard and accessibility), custom switch visuals.
internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        AutoSize = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }
    public override Size GetPreferredSize(Size proposedSize)
    {
        float scale = DeviceDpi / 96f;
        Size text = TextRenderer.MeasureText(Text, Font);
        return new Size(text.Width + (int)Math.Ceiling(48 * scale), Math.Max(text.Height + 4, (int)Math.Ceiling(26 * scale)));
    }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f, w = 36 * s, h = 20 * s, y = (Height - h) / 2;
        using var path = BatteryPalette.Rounded(new RectangleF(1, y, w, h), h / 2);
        using var brush = new SolidBrush(Checked ? Color.FromArgb(22, 140, 91) : Color.FromArgb(122, 129, 139));
        e.Graphics.FillPath(brush, path);
        float knob = h - 4 * s;
        e.Graphics.FillEllipse(Brushes.White, Checked ? 1 + w - knob - 2 * s : 1 + 2 * s, y + 2 * s, knob, knob);
        int left = (int)Math.Ceiling(w + 8 * s);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left, 0, Math.Max(0, Width - left), Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
    }
}
