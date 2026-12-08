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
    public static readonly Color BgSidebar  = Color.FromArgb(13, 14, 17);      // #0D0E11
    public static readonly Color BgWindow   = Color.FromArgb(18, 19, 23);      // #121317
    public static readonly Color BgCard     = Color.FromArgb(25, 27, 33);      // #191B21
    public static readonly Color BgCardHov  = Color.FromArgb(32, 35, 43);      // #20232B
    public static readonly Color BgInput    = Color.FromArgb(20, 22, 27);      // #14161B
    public static readonly Color Border     = Color.FromArgb(38, 42, 52);      // #262A34
    public static readonly Color BorderSub  = Color.FromArgb(30, 33, 41);      // #1E2129
    public static readonly Color TextMain   = Color.FromArgb(240, 243, 248);   // #F0F3F8
    public static readonly Color TextSub    = Color.FromArgb(142, 151, 168);   // #8E97A8
    public static readonly Color TextMuted  = Color.FromArgb(92, 100, 115);    // #5C6473
    public static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);    // #3B82F6
    public static readonly Color AccentFill = Color.FromArgb(24, 42, 68);
    public static readonly Color AccentGrn  = Color.FromArgb(34, 197, 94);     // #22C55E
    public static readonly Color AccentAmb  = Color.FromArgb(245, 158, 11);    // #F59E0B
    public static readonly Color AccentCyan = Color.FromArgb(6, 182, 212);     // #06B6D4

    public static readonly Font FontBrand   = new("Microsoft YaHei UI", 11.5F, FontStyle.Bold);
    public static readonly Font FontHeader  = new("Microsoft YaHei UI", 13F, FontStyle.Bold);
    public static readonly Font FontMetric  = new("Segoe UI", 24F, FontStyle.Bold);
    public static readonly Font FontTitle   = new("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
    public static readonly Font FontBody    = new("Microsoft YaHei UI", 8.8F, FontStyle.Regular);
    public static readonly Font FontSmall   = new("Microsoft YaHei UI", 7.8F, FontStyle.Regular);
    public static readonly Font FontMono    = new("Cascadia Mono", 8.5F, FontStyle.Regular);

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
            int dark = 1; DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            int corner = 2; DwmSetWindowAttribute(handle, 33, ref corner, sizeof(int));
        }
        catch { }
    }
}

/// <summary>左侧导航栏项（带选中态左侧指示条与细腻悬停）。</summary>
internal class SidebarNavItem : Control
{
    public string Label { get; set; } = "";
    public string Glyph { get; set; } = "●";
    private bool _active, _hover;
    public bool Active { get => _active; set { if (_active != value) { _active = value; Invalidate(); } } }

    public SidebarNavItem()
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

        if (_active || _hover)
        {
            var r = new Rectangle(10, 2, Width - 20, Height - 4);
            using var path = Theme.RoundedRect(r, 8);
            using var bg = new SolidBrush(_active ? Color.FromArgb(26, 32, 44) : Color.FromArgb(22, 24, 30));
            g.FillPath(bg, path);
        }
        if (_active)
        {
            using var bar = new SolidBrush(Theme.AccentBlue);
            using var barPath = Theme.RoundedRect(new Rectangle(10, 10, 3, Height - 20), 2);
            g.FillPath(bar, barPath);
        }

        using var gBrush = new SolidBrush(_active ? Theme.AccentBlue : Theme.TextMuted);
        using var tBrush = new SolidBrush(_active ? Theme.TextMain : Theme.TextSub);
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        g.DrawString(Glyph, Theme.FontTitle, gBrush, new Rectangle(22, 0, 22, Height), sf);
        g.DrawString(Label, _active ? Theme.FontTitle : Theme.FontBody, tBrush, new Rectangle(46, 0, Width - 56, Height), sf);
    }
}

/// <summary>高精度环形仪表遥测卡片（CPU / GPU 温度 + 环形风扇占空比 + RPM）。</summary>
internal class ArcGaugeCard : Control
{
    public string Title { get; set; } = "CPU";
    public string TempText { get; set; } = "--°";
    public string SubBadge { get; set; } = "";
    public int DutyPct { get; set; }
    public int Rpm { get; set; }
    public Color Accent { get; set; } = Theme.AccentBlue;

    public ArcGaugeCard()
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
        using var path = Theme.RoundedRect(rect, 12);
        using var bg = new SolidBrush(Theme.BgCard);
        using var border = new Pen(Theme.Border, 1F);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        using var subBrush = new SolidBrush(Theme.TextSub);
        using var mainBrush = new SolidBrush(Theme.TextMain);
        using var mutedBrush = new SolidBrush(Theme.TextMuted);

        // Left metrics
        g.DrawString(Title, Theme.FontTitle, subBrush, 18, 14);
        if (!string.IsNullOrEmpty(SubBadge))
            g.DrawString(SubBadge, Theme.FontSmall, mutedBrush, 60, 16);

        g.DrawString(TempText, Theme.FontMetric, mainBrush, 15, 38);
        string rpmLine = Rpm > 0 ? $"{Rpm} RPM" : "-- RPM";
        g.DrawString(rpmLine, Theme.FontSmall, subBrush, 18, Height - 26);

        // Right circular arc gauge (240° sweep)
        int d = 74;
        var arcRect = new Rectangle(Width - d - 20, (Height - d) / 2 + 2, d, d);
        using var trackPen = new Pen(Color.FromArgb(38, 42, 52), 7F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(trackPen, arcRect, 150, 240);

        float sweep = Math.Clamp(DutyPct, 0, 100) / 100F * 240F;
        if (sweep > 1F)
        {
            using var valPen = new Pen(Accent, 7F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(valPen, arcRect, 150, sweep);
        }

        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString($"{DutyPct}%", Theme.FontTitle, mainBrush, arcRect, sf);
        g.DrawString("风扇", Theme.FontSmall, mutedBrush, new Rectangle(arcRect.X, arcRect.Bottom - 16, arcRect.Width, 16), sf);
    }
}

/// <summary>现代分段选择器（彻底替代丑陋的原生 WinForms 下拉框）。</summary>
internal class SegmentedControl : Control
{
    public string[] Items { get; set; } = Array.Empty<string>();
    private int _selectedIndex;
    private int _hoverIndex = -1;
    public event Action<int> SelectedIndexChanged;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set { if (_selectedIndex != value) { _selectedIndex = value; Invalidate(); } }
    }

    public SegmentedControl()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    private int HitIndex(int x) => Items.Length == 0 ? -1 : Math.Clamp(x * Items.Length / Math.Max(1, Width), 0, Items.Length - 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitIndex(e.X);
        if (h != _hoverIndex) { _hoverIndex = h; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int idx = HitIndex(e.X);
            if (idx >= 0 && idx != _selectedIndex) { _selectedIndex = idx; Invalidate(); SelectedIndexChanged?.Invoke(idx); }
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var outerPath = Theme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 8);
        using var bg = new SolidBrush(Theme.BgInput);
        using var bdr = new Pen(Theme.Border, 1F);
        g.FillPath(bg, outerPath);
        g.DrawPath(bdr, outerPath);

        if (Items.Length == 0) return;
        float segW = (Width - 6F) / Items.Length;
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

        for (int i = 0; i < Items.Length; i++)
        {
            var r = new Rectangle((int)(3 + i * segW), 3, (int)segW - 1, Height - 6);
            if (i == _selectedIndex)
            {
                using var p = Theme.RoundedRect(r, 6);
                using var fill = new SolidBrush(Theme.AccentBlue);
                g.FillPath(fill, p);
            }
            else if (i == _hoverIndex)
            {
                using var p = Theme.RoundedRect(r, 6);
                using var fill = new SolidBrush(Theme.BgCardHov);
                g.FillPath(fill, p);
            }
            using var fg = new SolidBrush(i == _selectedIndex ? Color.White : Theme.TextSub);
            g.DrawString(Items[i], i == _selectedIndex ? Theme.FontTitle : Theme.FontSmall, fg, r, sf);
        }
    }
}

internal class ProfileCardButton : Control
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string TagText { get; set; } = "";
    public Color Accent { get; set; } = Theme.AccentBlue;
    private bool _active, _hover;
    public bool Active { get => _active; set { if (_active != value) { _active = value; Invalidate(); } } }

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
        using var path = Theme.RoundedRect(rect, 11);
        Color fill = _active ? Color.FromArgb(24, 35, 54) : (_hover ? Theme.BgCardHov : Theme.BgCard);
        using var bg = new SolidBrush(fill);
        using var pen = new Pen(_active ? Accent : Theme.Border, _active ? 1.5F : 1F);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);

        using var dot = new SolidBrush(_active ? Accent : Theme.TextMuted);
        g.FillEllipse(dot, 14, 15, 8, 8);

        using var tBrush = new SolidBrush(Theme.TextMain);
        using var sBrush = new SolidBrush(_active ? Color.FromArgb(185, 208, 240) : Theme.TextSub);
        g.DrawString(Title, Theme.FontTitle, tBrush, 28, 11);
        g.DrawString(Subtitle, Theme.FontSmall, sBrush, 14, 36);

        if (!string.IsNullOrEmpty(TagText))
        {
            var sz = g.MeasureString(TagText, Theme.FontSmall);
            var tr = new Rectangle(Width - (int)sz.Width - 20, 10, (int)sz.Width + 10, 18);
            using var tp = Theme.RoundedRect(tr, 5);
            using var tbg = new SolidBrush(Color.FromArgb(30, Accent.R, Accent.G, Accent.B));
            using var tfg = new SolidBrush(_active ? Accent : Theme.TextMuted);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.FillPath(tbg, tp);
            g.DrawString(TagText, Theme.FontSmall, tfg, tr, sf);
        }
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
        using var path = Theme.RoundedRect(rect, 8);
        Color accent = CustomAccent ?? Theme.AccentBlue;
        Color fill, border, fg;
        if (Primary)
        {
            fill = _hover ? ControlPaint.Light(accent, 0.12F) : accent;
            border = fill; fg = Color.White;
        }
        else if (Selected)
        {
            fill = Color.FromArgb(34, accent.R, accent.G, accent.B);
            border = accent; fg = Theme.TextMain;
        }
        else
        {
            fill = _hover ? Theme.BgCardHov : Theme.BgCard;
            border = Theme.Border; fg = Theme.TextSub;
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

/// <summary>自定义绘制的暗色进程雷达卡片（无原生白色滚动条，每行带进度条与一键结束按钮）。</summary>
internal class ProcessRadarList : Control
{
    private List<ProcMemItem> _items = new();
    private int _hoverRow = -1;
    public event Action<ProcMemItem> KillRequested;

    public ProcessRadarList()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public void SetItems(List<ProcMemItem> items) { _items = items ?? new(); Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int r = (e.Y - 8) / 36;
        if (r < 0 || r >= _items.Count) r = -1;
        if (r != _hoverRow) { _hoverRow = r; Cursor = r >= 0 && e.X >= Width - 68 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverRow = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _hoverRow >= 0 && _hoverRow < _items.Count && e.X >= Width - 68)
            KillRequested?.Invoke(_items[_hoverRow]);
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var bgPath = Theme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 10);
        using var bg = new SolidBrush(Theme.BgCard);
        using var bdr = new Pen(Theme.Border, 1F);
        g.FillPath(bg, bgPath);
        g.DrawPath(bdr, bgPath);

        if (_items.Count == 0)
        {
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var mb = new SolidBrush(Theme.TextMuted);
            g.DrawString("点击「刷新」扫描内存大户", Theme.FontBody, mb, new Rectangle(0, 0, Width, Height), sf);
            return;
        }

        int maxMb = Math.Max(500, _items[0].MemMb);
        using var mainB = new SolidBrush(Theme.TextMain);
        using var subB = new SolidBrush(Theme.TextSub);
        using var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            int y = 8 + i * 36;
            if (i == _hoverRow)
            {
                using var rp = Theme.RoundedRect(new Rectangle(8, y, Width - 16, 32), 6);
                using var rbg = new SolidBrush(Theme.BgCardHov);
                g.FillPath(rbg, rp);
            }
            g.DrawString(it.Name, Theme.FontBody, mainB, 16, y + 6);
            string mbTxt = $"{it.MemMb} MB";
            g.DrawString(mbTxt, Theme.FontMono, subB, Width - 140, y + 7);

            // Mini bar
            int bw = Math.Clamp(it.MemMb * 56 / maxMb, 4, 56);
            using var bp = Theme.RoundedRect(new Rectangle(Width - 208, y + 14, bw, 4), 2);
            using var bb = new SolidBrush(it.MemMb >= 1000 ? Theme.AccentAmb : Theme.AccentBlue);
            g.FillPath(bb, bp);

            // Kill pill
            var kr = new Rectangle(Width - 62, y + 5, 48, 22);
            using var kp = Theme.RoundedRect(kr, 5);
            using var kbg = new SolidBrush(i == _hoverRow ? Color.FromArgb(65, 239, 68, 68) : Color.FromArgb(30, 239, 68, 68));
            using var kfg = new SolidBrush(Color.FromArgb(248, 113, 113));
            g.FillPath(kbg, kp);
            g.DrawString("结束", Theme.FontSmall, kfg, kr, sfC);
        }
    }
}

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

        using var bgPath = Theme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 12);
        using var bgBrush = new SolidBrush(Theme.BgCard);
        using var borderPen = new Pen(Theme.Border, 1F);
        g.FillPath(bgBrush, bgPath);
        g.DrawPath(borderPen, bgPath);

        int padL = 44, padR = 20, padT = 44, padB = 30;
        int plotW = Width - padL - padR;
        int plotH = Height - padT - padB;

        using var bBlue = new SolidBrush(Theme.AccentBlue);
        using var bGrn = new SolidBrush(Theme.AccentGrn);
        using var bAmb = new SolidBrush(Theme.AccentAmb);
        using var bSub = new SolidBrush(Theme.TextSub);
        using var bMuted = new SolidBrush(Theme.TextMuted);

        g.FillEllipse(bBlue, 18, 16, 8, 8);
        g.DrawString(_cpuTemp.Count > 0 ? $"CPU {_cpuTemp[^1]}° (峰{_cpuTemp.Max()}°)" : "CPU --°", Theme.FontSmall, bSub, 32, 13);
        g.FillEllipse(bGrn, 168, 16, 8, 8);
        g.DrawString(_gpuTemp.Count > 0 ? $"GPU {_gpuTemp[^1]}° (峰{_gpuTemp.Max()}°)" : "GPU --°", Theme.FontSmall, bSub, 182, 13);
        g.FillEllipse(bAmb, 318, 16, 8, 8);
        g.DrawString(_cpuDuty.Count > 0 ? $"风扇 {_cpuDuty[^1]}% (均{(int)_cpuDuty.Average()}%)" : "风扇 --%", Theme.FontSmall, bSub, 332, 13);

        using var gridPen = new Pen(Color.FromArgb(34, 38, 46), 1F) { DashStyle = DashStyle.Dot };
        for (int v = 0; v <= 100; v += 20)
        {
            int y = padT + (100 - v) * plotH / 100;
            g.DrawLine(gridPen, padL, y, Width - padR, y);
            g.DrawString(v.ToString(), Theme.FontSmall, bMuted, 12, y - 7);
        }
        g.DrawString("60s 前", Theme.FontSmall, bMuted, padL, Height - padB + 8);
        g.DrawString("现在", Theme.FontSmall, bMuted, Width - padR - 28, Height - padB + 8);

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
            using var pen = new Pen(color, dashed ? 1.8F : 2.4F);
            if (dashed) pen.DashStyle = DashStyle.Dash;
            g.DrawLines(pen, pts);
        }

        DrawSeries(_cpuDuty, Theme.AccentAmb, dashed: true);
        DrawSeries(_gpuTemp, Theme.AccentGrn, dashed: false);
        DrawSeries(_cpuTemp, Theme.AccentBlue, dashed: false);
    }
}
