using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FanSilencer;

/// <summary>桌面极简置顶悬浮状态条（可拖动，右键秒切档位）。</summary>
internal class MiniHudForm : Form
{
    private Point _dragStart;
    private bool _dragging;
    private string _text = "● X15  C --°  G --°  RAM --%";
    private Color _dotColor = Theme.AccentBlue;

    public event Action<SyncProfile> RequestProfile;
    public event Action RequestTurbo;
    public event Action RequestTrim;
    public event Action RequestShowMain;

    public MiniHudForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(276, 34);
        BackColor = Color.FromArgb(18, 20, 25);
        Opacity = 0.92;
        Cursor = Cursors.SizeAll;

        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(wa.Right - Width - 18, wa.Bottom - Height - 18);

        var menu = new ContextMenuStrip();
        menu.Items.Add("打开主窗口", null, (_, _) => RequestShowMain?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("夜间极静 (≤35% / 1.7G)", null, (_, _) => RequestProfile?.Invoke(SyncProfile.NightSilent));
        menu.Items.Add("日间均衡 (节能睿频)", null, (_, _) => RequestProfile?.Invoke(SyncProfile.DayBalanced));
        menu.Items.Add("满血性能 (全速释放)", null, (_, _) => RequestProfile?.Invoke(SyncProfile.Performance));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("强冷 60s", null, (_, _) => RequestTurbo?.Invoke());
        menu.Items.Add("释放内存", null, (_, _) => RequestTrim?.Invoke());
        menu.Items.Add("隐藏悬浮窗", null, (_, _) => Hide());
        ContextMenuStrip = menu;
    }

    protected override bool ShowWithoutActivation => true;

    public void UpdateTelemetry(string modeTag, int cpuT, int cpuDuty, int gpuT, int gpuDuty, int ramPct, Color dotColor)
    {
        _dotColor = dotColor;
        _text = $"{modeTag}  C {cpuT}°/{cpuDuty}%  G {gpuT}°/{gpuDuty}%  M {ramPct}%";
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        using var path = Theme.RoundedRect(new Rectangle(0, 0, Width, Height), 10);
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundedRect(rect, 10);
        using var bg = new SolidBrush(Color.FromArgb(20, 22, 28));
        using var border = new Pen(Color.FromArgb(52, 58, 72), 1F);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        using var dot = new SolidBrush(_dotColor);
        g.FillEllipse(dot, 11, Height / 2 - 4, 8, 8);

        using var fg = new SolidBrush(Theme.TextMain);
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        g.DrawString(_text, Theme.FontSmall, fg, new Rectangle(24, 0, Width - 28, Height), sf);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { _dragging = true; _dragStart = e.Location; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) Location = new Point(Left + e.X - _dragStart.X, Top + e.Y - _dragStart.Y);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _dragging = false; base.OnMouseUp(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) RequestShowMain?.Invoke(); base.OnMouseDoubleClick(e); }
}
