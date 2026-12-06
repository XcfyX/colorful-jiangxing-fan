using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FanSilencer;

internal class CurveEditor : Control
{
    private List<FanPoint> _pts = new();
    public event Action Changed;
    public event Action EditSettled;

    public Color CurveColor { get; set; } = Theme.AccentBlue;
    public int LiveTemp { get; set; } = -1;
    public int LiveDuty { get; set; } = -1;

    private int _drag = -1, _hover = -1;
    private const int PadL = 42, PadR = 18, PadT = 18, PadB = 28;

    public CurveEditor()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    public void Load(FanCurve c)
    {
        _pts = c.Points.Select(p => p.Clone()).ToList();
        Invalidate();
    }

    public void SaveTo(FanCurve c)
    {
        if (_pts.Count >= 2)
            c.Points = _pts.Select(p => p.Clone()).ToList();
    }

    private List<FanPoint> Nodes()
    {
        var n = new List<FanPoint> { new(FanCurve.T1, FanCurve.D1) };
        n.AddRange(_pts);
        n.Add(new FanPoint(FanCurve.TEnd, FanCurve.DEnd));
        return n;
    }

    private int TempToX(int t) => PadL + (t - 35) * (Width - PadL - PadR) / 65;
    private int XToTemp(int x) => Math.Clamp(35 + (x - PadL) * 65 / Math.Max(1, Width - PadL - PadR), 35, 100);
    private int PctToY(int p) => PadT + (100 - p) * (Height - PadT - PadB) / 100;
    private int YToPct(int y) => Math.Clamp(100 - (y - PadT) * 100 / Math.Max(1, Height - PadT - PadB), 0, 100);

    private int HitPoint(int x, int y)
    {
        int best = -1, bestDist = 14;
        for (int i = 0; i < _pts.Count; i++)
        {
            int d = Dist(x, y, TempToX(_pts[i].T), PctToY(_pts[i].D));
            if (d <= bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    private static int Dist(int x1, int y1, int x2, int y2) =>
        (int)Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));

    protected override void OnPaint(PaintEventArgs e)
    {
        try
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

            using var gridPen = new Pen(Color.FromArgb(32, 36, 44), 1F) { DashStyle = DashStyle.Dot };
            using var dimBrush = new SolidBrush(Theme.TextMuted);
            for (int p = 0; p <= 100; p += 20)
            {
                int y = PctToY(p);
                g.DrawLine(gridPen, PadL, y, Width - PadR, y);
                g.DrawString(p + "%", Theme.FontSmall, dimBrush, 6, y - 7);
            }
            for (int t = 40; t <= 100; t += 10)
            {
                int x = TempToX(t);
                g.DrawLine(gridPen, x, PadT, x, Height - PadB);
                g.DrawString(t + "°", Theme.FontSmall, dimBrush, x - (t >= 100 ? 18 : 10), Height - PadB + 6);
            }

            int y50 = PctToY(50);
            using var refPen = new Pen(Color.FromArgb(55, 59, 130, 246), 1F) { DashStyle = DashStyle.Dash };
            g.DrawLine(refPen, PadL, y50, Width - PadR, y50);

            var nodes = Nodes();
            var pts = nodes.Select(p => new Point(TempToX(p.T), PctToY(p.D))).ToArray();

            var poly = new List<Point>(pts.Length + 2) { new(pts[0].X, PctToY(0)) };
            poly.AddRange(pts);
            poly.Add(new Point(pts[^1].X, PctToY(0)));
            using var fillBrush = new SolidBrush(Color.FromArgb(26, CurveColor.R, CurveColor.G, CurveColor.B));
            g.FillPolygon(fillBrush, poly.ToArray());

            using var curvePen = new Pen(CurveColor, 2.4F);
            g.DrawLines(curvePen, pts);

            if (LiveTemp >= 35 && LiveTemp <= 100)
            {
                int lx = TempToX(LiveTemp);
                int ly = PctToY(LiveDuty >= 0 ? Math.Clamp(LiveDuty, 0, 100) : new FanCurve { Points = _pts }.DutyAt(LiveTemp));
                using var livePen = new Pen(Color.FromArgb(90, Theme.AccentAmb.R, Theme.AccentAmb.G, Theme.AccentAmb.B), 1F) { DashStyle = DashStyle.Dash };
                g.DrawLine(livePen, lx, PadT, lx, Height - PadB);
                g.DrawLine(livePen, PadL, ly, Width - PadR, ly);
                using var halo = new SolidBrush(Color.FromArgb(55, Theme.AccentAmb));
                using var core = new SolidBrush(Theme.AccentAmb);
                g.FillEllipse(halo, lx - 9, ly - 9, 18, 18);
                g.FillEllipse(core, lx - 4, ly - 4, 8, 8);
            }

            using var fixedBrush = new SolidBrush(Theme.TextMuted);
            using var handleFill = new SolidBrush(Theme.BgInput);
            using var handlePen = new Pen(CurveColor, 2.2F);
            using var hoverFill = new SolidBrush(CurveColor);

            g.FillEllipse(fixedBrush, pts[0].X - 3, pts[0].Y - 3, 6, 6);
            g.FillEllipse(fixedBrush, pts[^1].X - 3, pts[^1].Y - 3, 6, 6);

            for (int i = 1; i < pts.Length - 1; i++)
            {
                bool active = (i - 1 == _drag || i - 1 == _hover);
                int r = active ? 7 : 5;
                g.FillEllipse(active ? hoverFill : handleFill, pts[i].X - r, pts[i].Y - r, r * 2, r * 2);
                g.DrawEllipse(handlePen, pts[i].X - r, pts[i].Y - r, r * 2, r * 2);
            }

            int tipIdx = _drag >= 0 ? _drag + 1 : (_hover >= 0 ? _hover + 1 : -1);
            if (tipIdx >= 0 && tipIdx < nodes.Count)
            {
                var np = nodes[tipIdx];
                string txt = $"{np.T}°C · {np.D}%";
                var sz = g.MeasureString(txt, Theme.FontSmall);
                int tx = Math.Clamp(pts[tipIdx].X - (int)sz.Width / 2 - 6, PadL, Width - PadR - (int)sz.Width - 14);
                int ty = pts[tipIdx].Y - 30;
                if (ty < PadT) ty = pts[tipIdx].Y + 12;
                var pill = new Rectangle(tx, ty, (int)sz.Width + 12, (int)sz.Height + 6);
                using var pPath = Theme.RoundedRect(pill, 5);
                using var pBg = new SolidBrush(Color.FromArgb(235, 28, 32, 40));
                using var pBdr = new Pen(CurveColor, 1F);
                using var pFg = new SolidBrush(Theme.TextMain);
                g.FillPath(pBg, pPath);
                g.DrawPath(pBdr, pPath);
                g.DrawString(txt, Theme.FontSmall, pFg, tx + 6, ty + 3);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("曲线绘制异常: " + ex.Message);
        }
        base.OnPaint(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            _drag = HitPoint(e.X, e.Y);
        else if (e.Button == MouseButtons.Right)
        {
            int hit = HitPoint(e.X, e.Y);
            if (hit >= 0 && _pts.Count > 2)
            {
                _pts.RemoveAt(hit);
                _hover = -1;
                Invalidate();
                Changed?.Invoke();
                EditSettled?.Invoke();
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _pts.Count < FanCurve.MaxPoints)
        {
            int t = XToTemp(e.X);
            if (t > FanCurve.T1 + 1 && t < FanCurve.TEnd - 1)
            {
                int d = new FanCurve { Points = _pts.Select(p => p.Clone()).ToList() }.DutyAt(t);
                int idx = _pts.Count(p => p.T < t);
                _pts.Insert(idx, new FanPoint(t, d));
                ClampPoint(idx);
                Invalidate();
                Changed?.Invoke();
                EditSettled?.Invoke();
            }
        }
        base.OnMouseDoubleClick(e);
    }

    private void ClampPoint(int idx)
    {
        var p = _pts[idx];
        int tMin = idx == 0 ? FanCurve.T1 + 1 : _pts[idx - 1].T + 1;
        int tMax = idx == _pts.Count - 1 ? FanCurve.TEnd - 1 : _pts[idx + 1].T - 1;
        p.T = Math.Clamp(p.T, tMin, Math.Max(tMin, tMax));
        int dMin = idx == 0 ? FanCurve.D1 + 1 : _pts[idx - 1].D + 1;
        int dMax = idx == _pts.Count - 1 ? FanCurve.DEnd - 1 : _pts[idx + 1].D - 1;
        p.D = Math.Clamp(p.D, dMin, Math.Max(dMin, dMax));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag >= 0)
        {
            _pts[_drag].T = XToTemp(e.X);
            _pts[_drag].D = YToPct(e.Y);
            ClampPoint(_drag);
            Invalidate();
            Changed?.Invoke();
        }
        else
        {
            int h = HitPoint(e.X, e.Y);
            if (h != _hover)
            {
                _hover = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_drag >= 0) EditSettled?.Invoke();
        _drag = -1;
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover != -1) { _hover = -1; Cursor = Cursors.Default; Invalidate(); }
        base.OnMouseLeave(e);
    }
}

internal class MainForm : Form
{
    private readonly EcConfig _cfg;
    private readonly FanController _controller;
    private NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _uiTimer = new();
    private bool _reallyExit;
    private bool _editingGpu;

    private readonly Label _lblTitle = new();
    private readonly Label _lblStatus = new();
    private readonly FlatPillButton _btnAutostart = new();
    private readonly FlatPillButton _btnLog = new();
    private readonly FlatPillButton _btnStock = new();

    private readonly TelemetryCard _cardCpu = new();
    private readonly TelemetryCard _cardGpu = new();
    private readonly ProfileCardButton _profNight = new();
    private readonly ProfileCardButton _profBalanced = new();
    private readonly ProfileCardButton _profPerf = new();
    private readonly ComboBox _cmbFreq = new();
    private readonly ComboBox _cmbBoost = new();
    private readonly FlatPillButton _btnApplyPower = new();

    private readonly FlatPillButton _tabCpu = new();
    private readonly FlatPillButton _tabGpu = new();
    private readonly FlatPillButton _btnApplyCurve = new();
    private readonly CurveEditor _editor = new();
    private readonly FlatPillButton _modeCustom = new();
    private readonly FlatPillButton _modeSilent = new();
    private readonly FlatPillButton _modeAuto = new();
    private readonly FlatPillButton _btnAutoApply = new();
    private readonly Label _lblCurveSummary = new();

    public MainForm()
    {
        string appDir = AppContext.BaseDirectory;
        Logger.Init(Path.Combine(appDir, "logs"));
        Logger.Info("===== X15 Control · Nako Edition v3.0 启动 =====");
        SensorSource.Init();

        _cfg = EcConfig.Load(Path.Combine(appDir, "config.json"));
        _controller = new FanController(_cfg);
        _controller.Alert += OnControllerAlert;

        SetupUi();
        SetupTray();
        SyncEditorToCurrentFan();

        _uiTimer.Interval = 1000;
        _uiTimer.Tick += (_, _) => RefreshUi();
        _uiTimer.Start();

        if (!OemChannel.Init())
        {
            MessageBox.Show(this,
                "未找到 Control Center 的 InsydeDCHU.dll（C:\\Program Files (x86)\\ControlCenter）。",
                "OEM 通道不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            PowerProfileManager.CaptureOriginalPlan();
            _controller.CaptureControlCenterState();

            if (!CurveManager.LoadFromFile())
                CurveManager.LoadCurrent();
            _controller.StartTelemetry();

            var appData = OemChannel.GetAppData(4, 0, 256);
            int fwMode = appData.Length > 5 ? appData[5] : 0;
            if (fwMode is 3 or 6)
                _controller.AdoptMode(fwMode);

            if (_cfg.ApplyModeOnStart)
            {
                if (_cfg.SyncPowerWithFan)
                {
                    if (Enum.TryParse<SyncProfile>(_cfg.ActiveProfile, true, out var prof) && prof != SyncProfile.Custom)
                        PowerProfileManager.ApplyPreset(prof);
                    else
                        PowerProfileManager.ApplyCustom(_cfg.CpuBoostMode, _cfg.CpuMaxFreqMhz);
                }
                SelectMode(_cfg.DefaultMode);
            }
        }
        SyncAllControls();
        SyncEditorToCurrentFan();
        RefreshUi();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyDarkTitleBar(Handle);
    }

    private void SetupUi()
    {
        Text = "X15 Control · Nako Edition v3.0";
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextMain;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(840, 540);
        Font = Theme.FontBody;
        Icon = SystemIcons.Application;

        _lblTitle.SetBounds(20, 14, 112, 24);
        _lblTitle.Font = Theme.FontHeader;
        _lblTitle.ForeColor = Theme.TextMain;
        _lblTitle.Text = "X15 Control";

        _lblStatus.SetBounds(136, 18, 415, 20);
        _lblStatus.Font = Theme.FontBody;
        _lblStatus.ForeColor = Theme.AccentGrn;
        _lblStatus.Text = "● 初始化中…";

        _btnAutostart.SetBounds(564, 14, 84, 26);
        _btnAutostart.Label = AutostartTaskExists() ? "自启: 开" : "自启: 关";
        _btnAutostart.Selected = AutostartTaskExists();
        _btnAutostart.Click += (_, _) => { ToggleAutostart(!AutostartTaskExists()); SyncAllControls(); };

        _btnLog.SetBounds(656, 14, 72, 26);
        _btnLog.Label = "日志";
        _btnLog.Click += (_, _) => { try { Process.Start("explorer.exe", Logger.LogDir); } catch { } };

        _btnStock.SetBounds(736, 14, 84, 26);
        _btnStock.Label = "还原原厂";
        _btnStock.Click += (_, _) => RestoreAllStock();

        var div = new Panel { Bounds = new Rectangle(20, 50, 800, 1), BackColor = Theme.Border };

        _cardCpu.SetBounds(20, 64, 280, 82);
        _cardCpu.Title = "CPU";
        _cardCpu.BarColor = Theme.AccentBlue;

        _cardGpu.SetBounds(20, 156, 280, 82);
        _cardGpu.Title = "GPU";
        _cardGpu.BarColor = Theme.AccentGrn;

        var lblSec1 = new Label { Bounds = new Rectangle(20, 250, 200, 16), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "性能与风扇联动" };

        _profNight.SetBounds(20, 270, 280, 50);
        _profNight.Title = "夜间极静";
        _profNight.Subtitle = "风扇 ≤35% · 1.7 GHz · 关睿频";
        _profNight.Accent = Theme.AccentBlue;
        _profNight.Click += (_, _) => ApplySyncProfile(SyncProfile.NightSilent);

        _profBalanced.SetBounds(20, 328, 280, 50);
        _profBalanced.Title = "日间均衡";
        _profBalanced.Subtitle = "均衡曲线 · 节能睿频 · 不限频";
        _profBalanced.Accent = Theme.AccentGrn;
        _profBalanced.Click += (_, _) => ApplySyncProfile(SyncProfile.DayBalanced);

        _profPerf.SetBounds(20, 386, 280, 50);
        _profPerf.Title = "满血性能";
        _profPerf.Subtitle = "强冷曲线 · 激进睿频 · 全速释放";
        _profPerf.Accent = Theme.AccentAmb;
        _profPerf.Click += (_, _) => ApplySyncProfile(SyncProfile.Performance);

        var lblSec2 = new Label { Bounds = new Rectangle(20, 448, 200, 16), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "CPU 实时微调" };

        _cmbFreq.SetBounds(20, 468, 96, 26);
        _cmbFreq.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbFreq.BackColor = Theme.BgCard;
        _cmbFreq.ForeColor = Theme.TextMain;
        _cmbFreq.FlatStyle = FlatStyle.Flat;
        _cmbFreq.Items.AddRange(new object[] { "不限频", "3500 MHz", "2800 MHz", "2200 MHz", "1700 MHz", "1400 MHz" });

        _cmbBoost.SetBounds(122, 468, 96, 26);
        _cmbBoost.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbBoost.BackColor = Theme.BgCard;
        _cmbBoost.ForeColor = Theme.TextMain;
        _cmbBoost.FlatStyle = FlatStyle.Flat;
        _cmbBoost.Items.AddRange(new object[] { "关睿频", "节能睿频", "激进睿频" });

        _btnApplyPower.SetBounds(224, 467, 76, 26);
        _btnApplyPower.Label = "应用";
        _btnApplyPower.Primary = true;
        _btnApplyPower.Click += (_, _) => ApplyCustomPowerFromUi();

        _tabCpu.SetBounds(318, 64, 96, 28);
        _tabCpu.Label = "CPU 曲线";
        _tabCpu.Selected = true;
        _tabCpu.Click += (_, _) => { _editingGpu = false; SyncEditorToCurrentFan(); SyncAllControls(); };

        _tabGpu.SetBounds(420, 64, 96, 28);
        _tabGpu.Label = "GPU 曲线";
        _tabGpu.Click += (_, _) => { _editingGpu = true; SyncEditorToCurrentFan(); SyncAllControls(); };

        var lblDrag = new Label
        {
            Bounds = new Rectangle(528, 70, 176, 18),
            Font = Theme.FontSmall,
            ForeColor = Theme.TextMuted,
            Text = "拖动调点 · 双击加点 · 右键删点"
        };

        _btnApplyCurve.SetBounds(712, 64, 108, 28);
        _btnApplyCurve.Label = "写入 EC";
        _btnApplyCurve.Primary = true;
        _btnApplyCurve.Click += (_, _) => ApplyEditorCurve();

        _editor.SetBounds(318, 102, 502, 354);
        _editor.Changed += () => SaveEditorToCurrentFan();
        _editor.EditSettled += () => { SaveEditorToCurrentFan(); CurveManager.SaveToFile(); };

        _modeCustom.SetBounds(318, 467, 94, 26);
        _modeCustom.Label = "自定义曲线";
        _modeCustom.Click += (_, _) => ApplyEditorCurve();

        _modeSilent.SetBounds(418, 467, 84, 26);
        _modeSilent.Label = "固件静音";
        _modeSilent.Click += (_, _) => SelectMode(3);

        _modeAuto.SetBounds(508, 467, 84, 26);
        _modeAuto.Label = "原厂自动";
        _modeAuto.Click += (_, _) => SelectMode(0);

        _btnAutoApply.SetBounds(688, 467, 132, 26);
        _btnAutoApply.Label = _cfg.ApplyModeOnStart ? "启动自动联动: 开" : "启动自动联动: 关";
        _btnAutoApply.Selected = _cfg.ApplyModeOnStart;
        _btnAutoApply.Click += (_, _) =>
        {
            _cfg.ApplyModeOnStart = !_cfg.ApplyModeOnStart;
            SaveConfig();
            SyncAllControls();
        };

        _lblCurveSummary.SetBounds(318, 502, 502, 20);
        _lblCurveSummary.Font = Theme.FontSmall;
        _lblCurveSummary.ForeColor = Theme.TextMuted;
        _lblCurveSummary.Text = "";

        Controls.AddRange(new Control[]
        {
            _lblTitle, _lblStatus, _btnAutostart, _btnLog, _btnStock, div,
            _cardCpu, _cardGpu, lblSec1, _profNight, _profBalanced, _profPerf,
            lblSec2, _cmbFreq, _cmbBoost, _btnApplyPower,
            _tabCpu, _tabGpu, lblDrag, _btnApplyCurve, _editor,
            _modeCustom, _modeSilent, _modeAuto, _btnAutoApply, _lblCurveSummary
        });
    }

    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开 X15 Control", null, (_, _) => ShowAndActivate());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("夜间极静（≤35% + 1.7G）", null, (_, _) => ApplySyncProfile(SyncProfile.NightSilent));
        menu.Items.Add("日间均衡（节能睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.DayBalanced));
        menu.Items.Add("满血性能（激进睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.Performance));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("还原原厂（风扇 + 电源）", null, (_, _) => RestoreAllStock());
        menu.Items.Add("退出", null, (_, _) => ReallyExit());

        _tray = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "X15 Control v3.0",
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => ShowAndActivate();
    }

    private FanCurve CurrentFanCurve => _editingGpu ? CurveManager.Gpu : CurveManager.Cpu;

    private void SyncEditorToCurrentFan()
    {
        _editor.CurveColor = _editingGpu ? Theme.AccentGrn : Theme.AccentBlue;
        _editor.Load(CurrentFanCurve);
    }

    private void SaveEditorToCurrentFan() => _editor.SaveTo(CurrentFanCurve);

    private void SyncAllControls()
    {
        var active = PowerProfileManager.CurrentProfile;
        _profNight.Active = active == SyncProfile.NightSilent;
        _profBalanced.Active = active == SyncProfile.DayBalanced;
        _profPerf.Active = active == SyncProfile.Performance;

        _cmbFreq.SelectedIndex = PowerProfileManager.CurrentMaxFreqMhz switch
        {
            0 => 0, 3500 => 1, 2800 => 2, 2200 => 3, 1700 => 4, 1400 => 5, _ => 4
        };
        _cmbBoost.SelectedIndex = PowerProfileManager.CurrentBoostMode switch
        {
            0 => 0, 4 => 1, 2 => 2, _ => 0
        };

        _tabCpu.Selected = !_editingGpu; _tabCpu.Invalidate();
        _tabGpu.Selected = _editingGpu; _tabGpu.Invalidate();

        int m = _controller.TargetMode;
        _modeCustom.Selected = m == 6; _modeCustom.Invalidate();
        _modeSilent.Selected = m == 3; _modeSilent.Invalidate();
        _modeAuto.Selected = m == 0 || m < 0; _modeAuto.Invalidate();

        bool autoSt = AutostartTaskExists();
        _btnAutostart.Label = autoSt ? "自启: 开" : "自启: 关";
        _btnAutostart.Selected = autoSt;
        _btnAutostart.Invalidate();

        _btnAutoApply.Label = _cfg.ApplyModeOnStart ? "启动自动联动: 开" : "启动自动联动: 关";
        _btnAutoApply.Selected = _cfg.ApplyModeOnStart;
        _btnAutoApply.Invalidate();
    }

    private void ApplySyncProfile(SyncProfile profile)
    {
        PowerProfileManager.ApplyPreset(profile);
        var (cpu, gpu) = profile switch
        {
            SyncProfile.NightSilent => (CurveManager.NightCpu(), CurveManager.NightGpu()),
            SyncProfile.Performance => (CurveManager.PerfCpu(), CurveManager.PerfGpu()),
            _ => (CurveManager.DefaultCpu(), CurveManager.DefaultGpu())
        };
        CurveManager.ReplaceCurves(cpu, gpu);
        SyncEditorToCurrentFan();
        CurveManager.SaveToFile();

        _cfg.ActiveProfile = profile.ToString();
        _cfg.CpuBoostMode = PowerProfileManager.CurrentBoostMode;
        _cfg.CpuMaxFreqMhz = PowerProfileManager.CurrentMaxFreqMhz;
        SaveConfig();

        ApplyEditorCurve();
        SyncAllControls();
        RefreshUi();
    }

    private void ApplyCustomPowerFromUi()
    {
        int freq = _cmbFreq.SelectedIndex switch { 0 => 0, 1 => 3500, 2 => 2800, 3 => 2200, 4 => 1700, 5 => 1400, _ => 1700 };
        int boost = _cmbBoost.SelectedIndex switch { 0 => 0, 1 => 4, 2 => 2, _ => 0 };
        if (PowerProfileManager.ApplyCustom(boost, freq))
        {
            _cfg.ActiveProfile = "Custom";
            _cfg.CpuBoostMode = boost;
            _cfg.CpuMaxFreqMhz = freq;
            SaveConfig();
            SyncAllControls();
            RefreshUi();
        }
    }

    private void RestoreAllStock()
    {
        PowerProfileManager.RestoreOriginalPlan();
        SelectMode(0);
        SyncAllControls();
    }

    private void ApplyEditorCurve()
    {
        if (!OemChannel.Available && !OemChannel.Init()) return;
        SaveEditorToCurrentFan();
        if (_controller.ApplyCurve(CurveManager.Cpu, CurveManager.Gpu))
        {
            CurveManager.SaveToFile();
            SyncAllControls();
            RefreshUi();
        }
    }

    private void SelectMode(int mode)
    {
        if (mode == 6) { ApplyEditorCurve(); return; }
        if (mode == 0) _controller.RestoreStock();
        else _controller.ApplyMode(mode);
        SyncAllControls();
        RefreshUi();
    }

    private void OnControllerAlert(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => OnControllerAlert(msg)); return; }
        _tray?.ShowBalloonTip(2500, "X15 Control", msg, ToolTipIcon.Info);
    }

    private void RefreshUi()
    {
        var st = _controller.State;
        bool ok = st == ControllerState.Managed && !_controller.TelemetryStale && !_controller.CurveOverridden;
        _lblStatus.ForeColor = ok ? Theme.AccentGrn : (_controller.TelemetryStale || _controller.CurveOverridden ? Theme.AccentAmb : Theme.TextSub);
        string statusStr = $"● {PowerProfileManager.CurrentSummary}";
        if (_controller.TelemetryStale) statusStr += " · 遥测恢复中";
        if (_controller.CurveOverridden) statusStr += " · 外部覆盖";
        _lblStatus.Text = statusStr;

        var t = _controller.Last;
        if (t.Valid)
        {
            int dts = _controller.CpuTempDts;
            int ec = _controller.CpuTempFiltered >= 0 ? _controller.CpuTempFiltered : t.CpuTemp;
            int gpuT = _controller.GpuTempFiltered >= 0 ? _controller.GpuTempFiltered : t.Gpu1Temp;

            int cpuDuty = t.CpuDuty * 100 / 255;
            int gpuDuty = t.Gpu1Duty * 100 / 255;
            int cpuRpm = OemTelemetry.DisplayRpm(t.CpuRpmRaw);
            int gpuRpm = OemTelemetry.DisplayRpm(t.Gpu1RpmRaw);

            _cardCpu.TempText = dts >= 0 ? $"{dts}°" : (ec >= 0 ? $"{ec}°" : "--°");
            _cardCpu.SubBadge = ec >= 0 ? $"EC {ec}°" : "";
            _cardCpu.DutyPct = cpuDuty;
            _cardCpu.Rpm = cpuRpm;
            _cardCpu.BarColor = ec >= 90 ? Theme.AccentAmb : Theme.AccentBlue;
            _cardCpu.Invalidate();

            _cardGpu.TempText = gpuT >= 0 ? $"{gpuT}°" : "--°";
            _cardGpu.SubBadge = gpuT <= 58 ? "低负载" : "";
            _cardGpu.DutyPct = gpuDuty;
            _cardGpu.Rpm = gpuRpm;
            _cardGpu.BarColor = gpuT >= 88 ? Theme.AccentAmb : Theme.AccentGrn;
            _cardGpu.Invalidate();

            _editor.LiveTemp = _editingGpu ? gpuT : ec;
            _editor.LiveDuty = _editingGpu ? gpuDuty : cpuDuty;
            _editor.Invalidate();

            _lblCurveSummary.Text = $"{(_editingGpu ? "GPU" : "CPU")} 节点: {Pts(CurrentFanCurve)}";
            string trayTxt = $"X15 {PowerProfileManager.CurrentSummary} | C:{(dts >= 0 ? dts : ec)}° {cpuDuty}%";
            _tray.Text = trayTxt.Length > 63 ? trayTxt[..63] : trayTxt;
        }
    }

    private static string Pts(FanCurve c) => string.Join("  ", c.Points.Select(p => $"{p.T}°→{p.D}%"));

    private void SaveConfig()
    {
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(_cfg,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "config.json"), json);
        }
        catch (Exception ex) { Logger.Error("保存配置失败: " + ex.Message); }
    }

    private bool AutostartTaskExists()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks", "/Query /TN FanSilencer")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi);
            p.WaitForExit(3000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    private void ToggleAutostart(bool enable)
    {
        try
        {
            string exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            string args = enable
                ? $"/Create /TN FanSilencer /TR \"\\\"{exe}\\\"\" /SC ONLOGON /RL HIGHEST /F"
                : "/Delete /TN FanSilencer /F";
            var psi = new ProcessStartInfo("schtasks", args) { UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi);
            p.WaitForExit(3000);
        }
        catch (Exception ex) { Logger.Error("自启设置失败: " + ex.Message); }
    }

    private void ShowAndActivate()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ReallyExit()
    {
        _reallyExit = true;
        _uiTimer.Stop();
        PowerProfileManager.RestoreOriginalPlan();
        _controller.Stop();
        SensorSource.Close();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_POWERBROADCAST = 0x0218;
        const int PBT_APMRESUMESUSPEND = 0x07;
        const int PBT_APMRESUMEAUTOMATIC = 0x12;
        if (m.Msg == WM_POWERBROADCAST && (m.WParam.ToInt64() is PBT_APMRESUMESUSPEND or PBT_APMRESUMEAUTOMATIC))
        {
            OemChannel.Reset();
            Logger.Info("系统从睡眠唤醒，OEM 通道已重置");
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }
}
