using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FanSilencer;

internal static class Theme
{
    public static readonly Color BgWindow   = Color.FromArgb(17, 18, 20);
    public static readonly Color BgCard     = Color.FromArgb(24, 26, 31);
    public static readonly Color BgCardHov  = Color.FromArgb(30, 33, 40);
    public static readonly Color BgInput    = Color.FromArgb(20, 22, 27);
    public static readonly Color Border     = Color.FromArgb(40, 44, 54);
    public static readonly Color TextMain   = Color.FromArgb(237, 240, 245);
    public static readonly Color TextSub    = Color.FromArgb(138, 147, 162);
    public static readonly Color TextMuted  = Color.FromArgb(94, 102, 116);
    public static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentFill = Color.FromArgb(24, 42, 68);
    public static readonly Color AccentGrn  = Color.FromArgb(34, 197, 94);
    public static readonly Color AccentAmb  = Color.FromArgb(245, 158, 11);
    public static readonly Color AccentCyan = Color.FromArgb(6, 182, 212);

    public static readonly Font FontHeader  = new("Microsoft YaHei UI", 11F, FontStyle.Bold);
    public static readonly Font FontMetric  = new("Segoe UI", 22F, FontStyle.Bold);
    public static readonly Font FontTitle   = new("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
    public static readonly Font FontBody    = new("Microsoft YaHei UI", 8.8F, FontStyle.Regular);
    public static readonly Font FontSmall   = new("Microsoft YaHei UI", 7.8F, FontStyle.Regular);

    public static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyDarkTitleBar(IntPtr handle)
    {
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            int corner = 2;
            DwmSetWindowAttribute(handle, 33, ref corner, sizeof(int));
        }
        catch { }
    }
}

internal class TelemetryCard : Control
{
    public string Title { get; set; } = "CPU";
    public string TempText { get; set; } = "--°";
    public string SubBadge { get; set; } = "";
    public int DutyPct { get; set; } = 0;
    public int Rpm { get; set; } = 0;
    public Color BarColor { get; set; } = Theme.AccentBlue;

    public TelemetryCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundedRect(rect, 10);
        using var bg = new SolidBrush(Theme.BgCard);
        using var border = new Pen(Theme.Border, 1F);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        using var subBrush = new SolidBrush(Theme.TextSub);
        using var mainBrush = new SolidBrush(Theme.TextMain);
        using var mutedBrush = new SolidBrush(Theme.TextMuted);
        g.DrawString(Title, Theme.FontSmall, subBrush, 14, 10);

        if (!string.IsNullOrEmpty(SubBadge))
        {
            var sz = g.MeasureString(SubBadge, Theme.FontSmall);
            g.DrawString(SubBadge, Theme.FontSmall, mutedBrush, Width - sz.Width - 12, 10);
        }

        g.DrawString(TempText, Theme.FontMetric, mainBrush, 11, 24);

        string dutyStr = $"{DutyPct}%";
        string rpmStr = Rpm > 0 ? $"{Rpm} RPM" : "-- RPM";
        var szDuty = g.MeasureString(dutyStr, Theme.FontTitle);
        var szRpm = g.MeasureString(rpmStr, Theme.FontSmall);
        g.DrawString(dutyStr, Theme.FontTitle, mainBrush, Width - szDuty.Width - 13, 29);
        g.DrawString(rpmStr, Theme.FontSmall, subBrush, Width - szRpm.Width - 13, 48);

        int barY = Height - 13;
        int barW = Width - 28;
        using var trackPath = Theme.RoundedRect(new Rectangle(14, barY, barW, 5), 2);
        using var trackBrush = new SolidBrush(Color.FromArgb(35, 39, 48));
        g.FillPath(trackBrush, trackPath);

        int fillW = Math.Clamp((int)Math.Round(barW * Math.Clamp(DutyPct, 0, 100) / 100.0), 0, barW);
        if (fillW > 2)
        {
            using var fillPath = Theme.RoundedRect(new Rectangle(14, barY, fillW, 5), 2);
            using var fillBrush = new SolidBrush(BarColor);
            g.FillPath(fillBrush, fillPath);
        }
    }
}

internal class ProfileCardButton : Control
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public Color Accent { get; set; } = Theme.AccentBlue;
    private bool _active;
    private bool _hover;

    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Invalidate(); } }
    }

    public ProfileCardButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundedRect(rect, 9);
        Color fill = _active ? Color.FromArgb(24, 34, 52) : (_hover ? Theme.BgCardHov : Theme.BgCard);
        Color bdr = _active ? Accent : Theme.Border;
        using var bg = new SolidBrush(fill);
        using var pen = new Pen(bdr, _active ? 1.5F : 1F);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);

        using var dotBrush = new SolidBrush(_active ? Accent : Theme.TextMuted);
        g.FillEllipse(dotBrush, 14, Height / 2 - 4, 8, 8);

        using var tBrush = new SolidBrush(Theme.TextMain);
        using var sBrush = new SolidBrush(_active ? Color.FromArgb(180, 205, 240) : Theme.TextSub);
        g.DrawString(Title, Theme.FontTitle, tBrush, 30, 8);
        g.DrawString(Subtitle, Theme.FontSmall, sBrush, 30, 27);
    }
}

internal class FlatPillButton : Control
{
    public string Label { get; set; } = "";
    public bool Primary { get; set; }
    public bool Selected { get; set; }
    public Color? CustomAccent { get; set; }
    private bool _hover;

    public FlatPillButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundedRect(rect, 7);

        Color accent = CustomAccent ?? Theme.AccentBlue;
        Color fill, border, fg;
        if (Primary)
        {
            fill = _hover ? ControlPaint.Light(accent, 0.12F) : accent;
            border = fill;
            fg = Color.White;
        }
        else if (Selected)
        {
            fill = Color.FromArgb(35, accent.R, accent.G, accent.B);
            border = accent;
            fg = Theme.TextMain;
        }
        else
        {
            fill = _hover ? Theme.BgCardHov : Theme.BgCard;
            border = Theme.Border;
            fg = Theme.TextSub;
        }

        using var bg = new SolidBrush(fill);
        using var pen = new Pen(border, 1F);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);

        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var fgBrush = new SolidBrush(fg);
        g.DrawString(Label, Primary || Selected ? Theme.FontTitle : Theme.FontBody, fgBrush, rect, sf);
    }
}

/// <summary>60 秒实时温度与风扇转速滚动趋势图。</summary>
internal class TelemetryGraph : Control
{
    private const int Capacity = 60;
    private readonly List<int> _cpuTemp = new();
    private readonly List<int> _gpuTemp = new();
    private readonly List<int> _cpuDuty = new();

    public TelemetryGraph()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public void Push(int cpuT, int gpuT, int dutyPct)
    {
        _cpuTemp.Add(Math.Clamp(cpuT, 0, 105));
        _gpuTemp.Add(Math.Clamp(gpuT, 0, 105));
        _cpuDuty.Add(Math.Clamp(dutyPct, 0, 100));
        if (_cpuTemp.Count > Capacity) { _cpuTemp.RemoveAt(0); _gpuTemp.RemoveAt(0); _cpuDuty.RemoveAt(0); }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        using var bgPath = Theme.RoundedRect(outer, 10);
        using var bgBrush = new SolidBrush(Theme.BgInput);
        using var borderPen = new Pen(Theme.Border, 1F);
        g.FillPath(bgBrush, bgPath);
        g.DrawPath(borderPen, bgPath);

        int padL = 42, padR = 18, padT = 36, padB = 28;
        int plotW = Width - padL - padR;
        int plotH = Height - padT - padB;

        // Legend & stats bar at top
        using var bBlue = new SolidBrush(Theme.AccentBlue);
        using var bGrn = new SolidBrush(Theme.AccentGrn);
        using var bAmb = new SolidBrush(Theme.AccentAmb);
        using var bSub = new SolidBrush(Theme.TextSub);
        using var bMuted = new SolidBrush(Theme.TextMuted);

        g.FillEllipse(bBlue, 16, 13, 8, 8);
        g.DrawString(_cpuTemp.Count > 0 ? $"CPU {_cpuTemp[^1]}° (峰{_cpuTemp.Max()}°)" : "CPU --°", Theme.FontSmall, bSub, 28, 10);
        g.FillEllipse(bGrn, 152, 13, 8, 8);
        g.DrawString(_gpuTemp.Count > 0 ? $"GPU {_gpuTemp[^1]}° (峰{_gpuTemp.Max()}°)" : "GPU --°", Theme.FontSmall, bSub, 164, 10);
        g.FillEllipse(bAmb, 290, 13, 8, 8);
        g.DrawString(_cpuDuty.Count > 0 ? $"风扇 {_cpuDuty[^1]}% (均{(int)_cpuDuty.Average()}%)" : "风扇 --%", Theme.FontSmall, bSub, 302, 10);

        using var gridPen = new Pen(Color.FromArgb(32, 36, 44), 1F) { DashStyle = DashStyle.Dot };
        for (int v = 0; v <= 100; v += 20)
        {
            int y = padT + (100 - v) * plotH / 100;
            g.DrawLine(gridPen, padL, y, Width - padR, y);
            g.DrawString(v.ToString(), Theme.FontSmall, bMuted, 10, y - 7);
        }
        g.DrawString("60s 前", Theme.FontSmall, bMuted, padL, Height - padB + 6);
        g.DrawString("现在", Theme.FontSmall, bMuted, Width - padR - 28, Height - padB + 6);

        if (_cpuTemp.Count < 2) return;

        void DrawSeries(List<int> data, Color color, bool dashed)
        {
            var pts = new Point[data.Count];
            for (int i = 0; i < data.Count; i++)
            {
                int x = padL + i * plotW / (Capacity - 1);
                int y = padT + (100 - Math.Clamp(data[i], 0, 100)) * plotH / 100;
                pts[i] = new Point(x, y);
            }
            using var pen = new Pen(color, dashed ? 1.8F : 2.2F);
            if (dashed) pen.DashStyle = DashStyle.Dash;
            g.DrawLines(pen, pts);
        }

        DrawSeries(_cpuDuty, Theme.AccentAmb, dashed: true);
        DrawSeries(_gpuTemp, Theme.AccentGrn, dashed: false);
        DrawSeries(_cpuTemp, Theme.AccentBlue, dashed: false);
    }
}
