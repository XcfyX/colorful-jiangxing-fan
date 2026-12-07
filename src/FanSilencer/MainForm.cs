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

    public void Load(FanCurve c) { _pts = c.Points.Select(p => p.Clone()).ToList(); Invalidate(); }
    public void SaveTo(FanCurve c) { if (_pts.Count >= 2) c.Points = _pts.Select(p => p.Clone()).ToList(); }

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
            int d = (int)Math.Sqrt(Math.Pow(x - TempToX(_pts[i].T), 2) + Math.Pow(y - PctToY(_pts[i].D), 2));
            if (d <= bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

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
        catch (Exception ex) { Logger.Error("曲线绘制异常: " + ex.Message); }
        base.OnPaint(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) _drag = HitPoint(e.X, e.Y);
        else if (e.Button == MouseButtons.Right)
        {
            int hit = HitPoint(e.X, e.Y);
            if (hit >= 0 && _pts.Count > 2)
            {
                _pts.RemoveAt(hit); _hover = -1; Invalidate(); Changed?.Invoke(); EditSettled?.Invoke();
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
                ClampPoint(idx); Invalidate(); Changed?.Invoke(); EditSettled?.Invoke();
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
            _pts[_drag].T = XToTemp(e.X); _pts[_drag].D = YToPct(e.Y);
            ClampPoint(_drag); Invalidate(); Changed?.Invoke();
        }
        else
        {
            int h = HitPoint(e.X, e.Y);
            if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { if (_drag >= 0) EditSettled?.Invoke(); _drag = -1; base.OnMouseUp(e); }
    protected override void OnMouseLeave(EventArgs e) { if (_hover != -1) { _hover = -1; Cursor = Cursors.Default; Invalidate(); } base.OnMouseLeave(e); }
}

internal class MainForm : Form
{
    private readonly EcConfig _cfg;
    private readonly FanController _controller;
    private readonly MiniHudForm _hud = new();
    private LocalApiServer _api;
    private NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _uiTimer = new();
    private bool _reallyExit;
    private int _rightTab; // 0=CPU, 1=GPU, 2=Graph, 3=SmartRules
    private int _turboFlushRemainSec;
    private int _tickCounter;
    private string _lastScheduleSlot = "";
    private bool _manualOverrideThisSlot;
    private bool _appBoostActive;
    private bool _lastAcPlugged = true;
    private readonly FlatPillButton _tabTools = new();
    private readonly Panel _pnlTools = new();
    private readonly ListBox _lstProcs = new();
    private readonly Label _lblToolResult = new();
    private List<ProcMemItem> _topProcs = new();

    // Header
    private readonly Label _lblTitle = new();
    private readonly Label _lblStatus = new();
    private readonly Label _lblRam = new();
    private readonly FlatPillButton _btnHud = new();
    private readonly FlatPillButton _btnTurbo = new();
    private readonly FlatPillButton _btnTrimRam = new();
    private readonly FlatPillButton _btnAutostart = new();
    private readonly FlatPillButton _btnLog = new();
    private readonly FlatPillButton _btnStock = new();

    // Left column
    private readonly TelemetryCard _cardCpu = new();
    private readonly TelemetryCard _cardGpu = new();
    private readonly ProfileCardButton _profNight = new();
    private readonly ProfileCardButton _profBalanced = new();
    private readonly ProfileCardButton _profPerf = new();
    private readonly ComboBox _cmbFreq = new();
    private readonly ComboBox _cmbBoost = new();
    private readonly FlatPillButton _btnApplyPower = new();

    // Right column
    private readonly FlatPillButton _tabCpu = new();
    private readonly FlatPillButton _tabGpu = new();
    private readonly FlatPillButton _tabGraph = new();
    private readonly FlatPillButton _tabRules = new();
    private readonly FlatPillButton _btnApplyCurve = new();
    private readonly CurveEditor _editor = new();
    private readonly TelemetryGraph _graph = new();
    private readonly Panel _pnlRules = new();
    private readonly FlatPillButton _btnAppAuto = new();
    private readonly FlatPillButton _btnNightLock = new();
    private readonly TextBox _txtPerfApps = new();
    private readonly NumericUpDown _numNightStart = new();
    private readonly NumericUpDown _numNightEnd = new();
    private readonly Label _lblApiInfo = new();

    private readonly FlatPillButton _modeCustom = new();
    private readonly FlatPillButton _modeSilent = new();
    private readonly FlatPillButton _modeAuto = new();
    private readonly FlatPillButton _btnSchedule = new();
    private readonly FlatPillButton _btnGuard = new();
    private readonly Label _lblFooter = new();

    public MainForm()
    {
        string appDir = AppContext.BaseDirectory;
        Logger.Init(Path.Combine(appDir, "logs"));
        Logger.Info("===== X15 Control · Nako Edition v6.1 启动 =====");
        SensorSource.Init();

        _cfg = EcConfig.Load(Path.Combine(appDir, "config.json"));
        _controller = new FanController(_cfg);
        _controller.Alert += OnControllerAlert;

        if (_cfg.GuardFanConflict) SystemTools.KillConflictingFanTools();

        SetupUi();
        SetupTray();
        SetupHud();
        SetupLocalApi();
        SyncEditorToCurrentFan();

        _uiTimer.Interval = 1000;
        _uiTimer.Tick += (_, _) => OnUiTick();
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
                if (_cfg.AutoScheduleEnabled)
                    ApplyAutoSchedule(force: true);
                else if (_cfg.SyncPowerWithFan)
                {
                    if (Enum.TryParse<SyncProfile>(_cfg.ActiveProfile, true, out var prof) && prof != SyncProfile.Custom)
                        PowerProfileManager.ApplyPreset(prof);
                    else
                        PowerProfileManager.ApplyCustom(_cfg.CpuBoostMode, _cfg.CpuMaxFreqMhz);
                    SelectMode(_cfg.DefaultMode);
                }
            }
        }
        if (_cfg.ShowMiniHud) _hud.Show();
        SyncAllControls();
        SyncEditorToCurrentFan();
        RefreshUi();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyDarkTitleBar(Handle);
        if (_cfg.EnableHotkeys) RegisterGlobalHotkeys();
    }

    private void SetupHud()
    {
        _hud.RequestProfile += p => BeginInvoke(() => ApplySyncProfile(p, manual: true));
        _hud.RequestTurbo += () => BeginInvoke(ToggleTurboFlush);
        _hud.RequestTrim += () => BeginInvoke(RunMemoryTrim);
        _hud.RequestShowMain += () => BeginInvoke(ShowAndActivate);
    }

    private void SetupLocalApi()
    {
        _api = new LocalApiServer(
            getStatus: () =>
            {
                var t = _controller.Last;
                var (ramPct, ramUsed, ramTot) = SystemTools.GetRamInfo();
                return new
                {
                    version = "6.1.0-nako",
                    acPlugged = SystemTools.GetPowerInfo().acPlugged,
                    batteryPct = SystemTools.GetPowerInfo().batteryPct,
                    profile = PowerProfileManager.CurrentProfile.ToString(),
                    summary = PowerProfileManager.CurrentSummary,
                    cpuMaxFreqMhz = PowerProfileManager.CurrentMaxFreqMhz,
                    cpuBoostMode = PowerProfileManager.CurrentBoostMode,
                    cpuTempDts = _controller.CpuTempDts,
                    cpuTempEc = _controller.CpuTempFiltered,
                    cpuDutyPct = t.Valid ? t.CpuDuty * 100 / 255 : 0,
                    cpuRpm = t.Valid ? OemTelemetry.DisplayRpm(t.CpuRpmRaw) : 0,
                    gpuTemp = _controller.GpuTempFiltered,
                    gpuDutyPct = t.Valid ? t.Gpu1Duty * 100 / 255 : 0,
                    gpuRpm = t.Valid ? OemTelemetry.DisplayRpm(t.Gpu1RpmRaw) : 0,
                    ramPct,
                    ramUsedGb = ramUsed,
                    ramTotalGb = ramTot,
                    turboRemainSec = _turboFlushRemainSec,
                    autoSchedule = _cfg.AutoScheduleEnabled,
                    appAutoSwitch = _cfg.AppAutoSwitchEnabled,
                    nightSilentLock = _cfg.NightSilentLock
                };
            },
            setProfile: name => BeginInvoke(() =>
            {
                if (Enum.TryParse<SyncProfile>(name, true, out var prof) && prof != SyncProfile.Custom)
                    ApplySyncProfile(prof, manual: true);
            }),
            toggleTurbo: () => BeginInvoke(ToggleTurboFlush),
            trimRam: () => SystemTools.TrimMemoryMb()
        );
        _api.Start(_cfg.LocalApiPort);
    }

    private void RegisterGlobalHotkeys()
    {
        uint mod = SystemTools.MOD_CONTROL | SystemTools.MOD_ALT | SystemTools.MOD_NOREPEAT;
        bool ok1 = SystemTools.RegisterHotKey(Handle, 1, mod, (uint)Keys.D1);
        bool ok2 = SystemTools.RegisterHotKey(Handle, 2, mod, (uint)Keys.D2);
        bool ok3 = SystemTools.RegisterHotKey(Handle, 3, mod, (uint)Keys.D3);
        bool ok0 = SystemTools.RegisterHotKey(Handle, 4, mod, (uint)Keys.D0);
        Logger.Info($"全局快捷键已注册 (Ctrl+Alt+1/2/3/0): {ok1}/{ok2}/{ok3}/{ok0}");
    }

    private void UnregisterGlobalHotkeys()
    {
        for (int id = 1; id <= 4; id++) SystemTools.UnregisterHotKey(Handle, id);
    }

    private void SetupUi()
    {
        Text = "X15 Control · Nako Edition v6.1";
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextMain;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(880, 565);
        Font = Theme.FontBody;
        Icon = SystemIcons.Application;

        // ---- Header ----
        _lblTitle.SetBounds(20, 14, 110, 24);
        _lblTitle.Font = Theme.FontHeader;
        _lblTitle.ForeColor = Theme.TextMain;
        _lblTitle.Text = "X15 Control";

        _lblStatus.SetBounds(132, 18, 215, 20);
        _lblStatus.Font = Theme.FontBody;
        _lblStatus.ForeColor = Theme.AccentGrn;
        _lblStatus.Text = "● 初始化中…";

        _lblRam.SetBounds(350, 18, 92, 20);
        _lblRam.Font = Theme.FontSmall;
        _lblRam.ForeColor = Theme.TextSub;
        _lblRam.Text = "RAM --%";

        _btnHud.SetBounds(446, 14, 62, 26);
        _btnHud.Label = "悬浮窗";
        _btnHud.CustomAccent = Theme.AccentBlue;
        _btnHud.Click += (_, _) =>
        {
            _cfg.ShowMiniHud = !_hud.Visible;
            if (_cfg.ShowMiniHud) _hud.Show(); else _hud.Hide();
            SaveConfig();
            SyncAllControls();
        };

        _btnTurbo.SetBounds(514, 14, 74, 26);
        _btnTurbo.Label = "强冷 60s";
        _btnTurbo.CustomAccent = Theme.AccentCyan;
        _btnTurbo.Click += (_, _) => ToggleTurboFlush();

        _btnTrimRam.SetBounds(594, 14, 72, 26);
        _btnTrimRam.Label = "释放内存";
        _btnTrimRam.Click += (_, _) => RunMemoryTrim();

        _btnAutostart.SetBounds(672, 14, 72, 26);
        _btnAutostart.Label = AutostartTaskExists() ? "自启:开" : "自启:关";
        _btnAutostart.Selected = AutostartTaskExists();
        _btnAutostart.Click += (_, _) => { ToggleAutostart(!AutostartTaskExists()); SyncAllControls(); };

        _btnLog.SetBounds(750, 14, 52, 26);
        _btnLog.Label = "日志";
        _btnLog.Click += (_, _) => { try { Process.Start("explorer.exe", Logger.LogDir); } catch { } };

        _btnStock.SetBounds(808, 14, 52, 26);
        _btnStock.Label = "原厂";
        _btnStock.Click += (_, _) => RestoreAllStock();

        var div = new Panel { Bounds = new Rectangle(20, 50, 840, 1), BackColor = Theme.Border };

        // ---- Left Column ----
        _cardCpu.SetBounds(20, 64, 280, 82);
        _cardCpu.Title = "CPU";
        _cardCpu.BarColor = Theme.AccentBlue;

        _cardGpu.SetBounds(20, 156, 280, 82);
        _cardGpu.Title = "GPU";
        _cardGpu.BarColor = Theme.AccentGrn;

        var lblSec1 = new Label { Bounds = new Rectangle(20, 250, 280, 16), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "性能与风扇联动  ·  Ctrl+Alt+1/2/3" };

        _profNight.SetBounds(20, 270, 280, 50);
        _profNight.Title = "夜间极静";
        _profNight.Subtitle = "风扇 ≤35% · 3.2 GHz · 节能睿频";
        _profNight.Accent = Theme.AccentBlue;
        _profNight.Click += (_, _) => ApplySyncProfile(SyncProfile.NightSilent, manual: true);

        _profBalanced.SetBounds(20, 328, 280, 50);
        _profBalanced.Title = "日间均衡";
        _profBalanced.Subtitle = "均衡曲线 · 节能睿频 · 不限频";
        _profBalanced.Accent = Theme.AccentGrn;
        _profBalanced.Click += (_, _) => ApplySyncProfile(SyncProfile.DayBalanced, manual: true);

        _profPerf.SetBounds(20, 386, 280, 50);
        _profPerf.Title = "满血性能";
        _profPerf.Subtitle = "强冷曲线 · 激进睿频 · 全速释放";
        _profPerf.Accent = Theme.AccentAmb;
        _profPerf.Click += (_, _) => ApplySyncProfile(SyncProfile.Performance, manual: true);

        var lblSec2 = new Label { Bounds = new Rectangle(20, 448, 200, 16), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "CPU 实时微调" };

        _cmbFreq.SetBounds(20, 468, 96, 26);
        _cmbFreq.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbFreq.BackColor = Theme.BgCard;
        _cmbFreq.ForeColor = Theme.TextMain;
        _cmbFreq.FlatStyle = FlatStyle.Flat;
        _cmbFreq.Items.AddRange(new object[] { "不限频", "3800 MHz", "3200 MHz", "2800 MHz", "2400 MHz", "2000 MHz" });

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

        // ---- Right Column (x = 318..860, width 542) ----
        _tabCpu.SetBounds(318, 64, 78, 28); _tabCpu.Label = "CPU 曲线"; _tabCpu.Selected = true;
        _tabCpu.Click += (_, _) => SwitchRightTab(0);

        _tabGpu.SetBounds(402, 64, 78, 28); _tabGpu.Label = "GPU 曲线";
        _tabGpu.Click += (_, _) => SwitchRightTab(1);

        _tabGraph.SetBounds(486, 64, 78, 28); _tabGraph.Label = "实时监控"; _tabGraph.CustomAccent = Theme.AccentCyan;
        _tabGraph.Click += (_, _) => SwitchRightTab(2);

        _tabRules.SetBounds(570, 64, 78, 28); _tabRules.Label = "智能规则"; _tabRules.CustomAccent = Theme.AccentGrn;
        _tabRules.Click += (_, _) => SwitchRightTab(3);

        _tabTools.SetBounds(654, 64, 78, 28); _tabTools.Label = "系统工具"; _tabTools.CustomAccent = Theme.AccentAmb;
        _tabTools.Click += (_, _) => SwitchRightTab(4);

        _btnApplyCurve.SetBounds(760, 64, 100, 28); _btnApplyCurve.Label = "写入 EC"; _btnApplyCurve.Primary = true;
        _btnApplyCurve.Click += (_, _) => ApplyEditorCurve();

        _editor.SetBounds(318, 102, 542, 356);
        _editor.Changed += () => SaveEditorToCurrentFan();
        _editor.EditSettled += () => { SaveEditorToCurrentFan(); CurveManager.SaveToFile(); };

        _graph.SetBounds(318, 102, 542, 356);
        _graph.Visible = false;

        BuildRulesPanel();
        BuildToolsPanel();

        // Bottom control strip
        _modeCustom.SetBounds(318, 467, 86, 26); _modeCustom.Label = "自定义曲线";
        _modeCustom.Click += (_, _) => ApplyEditorCurve();

        _modeSilent.SetBounds(410, 467, 76, 26); _modeSilent.Label = "固件静音";
        _modeSilent.Click += (_, _) => SelectMode(3);

        _modeAuto.SetBounds(492, 467, 76, 26); _modeAuto.Label = "原厂自动";
        _modeAuto.Click += (_, _) => SelectMode(0);

        _btnSchedule.SetBounds(584, 467, 146, 26); _btnSchedule.CustomAccent = Theme.AccentGrn;
        _btnSchedule.Click += (_, _) =>
        {
            _cfg.AutoScheduleEnabled = !_cfg.AutoScheduleEnabled;
            _manualOverrideThisSlot = false;
            SaveConfig();
            if (_cfg.AutoScheduleEnabled) ApplyAutoSchedule(force: true);
            SyncAllControls();
        };

        _btnGuard.SetBounds(736, 467, 124, 26); _btnGuard.CustomAccent = Theme.AccentCyan;
        _btnGuard.Click += (_, _) =>
        {
            _cfg.GuardFanConflict = !_cfg.GuardFanConflict;
            SaveConfig();
            if (_cfg.GuardFanConflict) SystemTools.KillConflictingFanTools();
            SyncAllControls();
        };

        _lblFooter.SetBounds(20, 518, 840, 22);
        _lblFooter.Font = Theme.FontSmall;
        _lblFooter.ForeColor = Theme.TextMuted;
        _lblFooter.Text = "快捷键: Ctrl+Alt+1/2/3 切档 · 0 强冷60s  |  本机 API: http://127.0.0.1:18737/status";

        Controls.AddRange(new Control[]
        {
            _lblTitle, _lblStatus, _lblRam, _btnHud, _btnTurbo, _btnTrimRam, _btnAutostart, _btnLog, _btnStock, div,
            _cardCpu, _cardGpu, lblSec1, _profNight, _profBalanced, _profPerf,
            lblSec2, _cmbFreq, _cmbBoost, _btnApplyPower,
            _tabCpu, _tabGpu, _tabGraph, _tabRules, _tabTools, _btnApplyCurve, _editor, _graph, _pnlRules, _pnlTools,
            _modeCustom, _modeSilent, _modeAuto, _btnSchedule, _btnGuard, _lblFooter
        });
    }

    private void BuildRulesPanel()
    {
        _pnlRules.SetBounds(318, 102, 542, 356);
        _pnlRules.BackColor = Theme.BgInput;
        _pnlRules.Visible = false;

        var lbl1 = new Label { Bounds = new Rectangle(18, 16, 240, 20), Font = Theme.FontTitle, ForeColor = Theme.TextMain, Text = "应用感知自动切档" };
        _btnAppAuto.SetBounds(18, 44, 150, 28); _btnAppAuto.CustomAccent = Theme.AccentGrn;
        _btnAppAuto.Click += (_, _) => { _cfg.AppAutoSwitchEnabled = !_cfg.AppAutoSwitchEnabled; SaveConfig(); SyncAllControls(); };

        _btnNightLock.SetBounds(178, 44, 196, 28); _btnNightLock.CustomAccent = Theme.AccentBlue;
        _btnNightLock.Click += (_, _) => { _cfg.NightSilentLock = !_cfg.NightSilentLock; SaveConfig(); SyncAllControls(); };

        var lblApps = new Label { Bounds = new Rectangle(18, 84, 480, 18), Font = Theme.FontSmall, ForeColor = Theme.TextSub, Text = "性能白名单进程名（逗号分隔，日间启动自动切满血，退出自动回落均衡）：" };
        _txtPerfApps.SetBounds(18, 108, 412, 26);
        _txtPerfApps.BackColor = Theme.BgCard;
        _txtPerfApps.ForeColor = Theme.TextMain;
        _txtPerfApps.BorderStyle = BorderStyle.FixedSingle;
        _txtPerfApps.Text = string.Join(", ", _cfg.PerformanceApps ?? new List<string>());

        var btnSaveApps = new FlatPillButton { Bounds = new Rectangle(438, 107, 84, 26), Label = "保存规则", Primary = true };
        btnSaveApps.Click += (_, _) =>
        {
            _cfg.PerformanceApps = _txtPerfApps.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            _cfg.NightStartHour = (int)_numNightStart.Value;
            _cfg.NightEndHour = (int)_numNightEnd.Value;
            SaveConfig();
            SyncAllControls();
            _lblFooter.Text = "智能规则已保存并即时生效";
        };

        var lblSched = new Label { Bounds = new Rectangle(18, 154, 260, 20), Font = Theme.FontTitle, ForeColor = Theme.TextMain, Text = "昼夜静音时段" };
        var lblStart = new Label { Bounds = new Rectangle(18, 184, 72, 22), Font = Theme.FontBody, ForeColor = Theme.TextSub, Text = "夜间开始:" };
        _numNightStart.SetBounds(90, 181, 56, 24); _numNightStart.Minimum = 0; _numNightStart.Maximum = 23; _numNightStart.Value = Math.Clamp(_cfg.NightStartHour, 0, 23);
        _numNightStart.BackColor = Theme.BgCard; _numNightStart.ForeColor = Theme.TextMain;

        var lblEnd = new Label { Bounds = new Rectangle(162, 184, 72, 22), Font = Theme.FontBody, ForeColor = Theme.TextSub, Text = "夜间结束:" };
        _numNightEnd.SetBounds(234, 181, 56, 24); _numNightEnd.Minimum = 0; _numNightEnd.Maximum = 23; _numNightEnd.Value = Math.Clamp(_cfg.NightEndHour, 0, 23);
        _numNightEnd.BackColor = Theme.BgCard; _numNightEnd.ForeColor = Theme.TextMain;

        var lblApiTitle = new Label { Bounds = new Rectangle(18, 234, 260, 20), Font = Theme.FontTitle, ForeColor = Theme.TextMain, Text = "本机自动化 HTTP API" };
        _lblApiInfo.SetBounds(18, 262, 420, 44);
        _lblApiInfo.Font = Theme.FontSmall;
        _lblApiInfo.ForeColor = Theme.TextSub;
        _lblApiInfo.Text = $"GET  http://127.0.0.1:{_cfg.LocalApiPort}/status\r\nPOST /profile?name=NightSilent|DayBalanced|Performance  ·  /turbo  ·  /trim";

        var btnCopyApi = new FlatPillButton { Bounds = new Rectangle(438, 262, 84, 28), Label = "复制地址" };
        btnCopyApi.Click += (_, _) => { try { Clipboard.SetText($"http://127.0.0.1:{_cfg.LocalApiPort}/status"); _lblFooter.Text = "已复制 API 地址到剪贴板"; } catch { } };

        _pnlRules.Controls.AddRange(new Control[]
        {
            lbl1, _btnAppAuto, _btnNightLock, lblApps, _txtPerfApps, btnSaveApps,
            lblSched, lblStart, _numNightStart, lblEnd, _numNightEnd,
            lblApiTitle, _lblApiInfo, btnCopyApi
        });
    }

    private void BuildToolsPanel()
    {
        _pnlTools.SetBounds(318, 102, 542, 356);
        _pnlTools.BackColor = Theme.BgInput;
        _pnlTools.Visible = false;

        var lbl1 = new Label { Bounds = new Rectangle(18, 14, 300, 20), Font = Theme.FontTitle, ForeColor = Theme.TextMain, Text = "一键系统优化工具箱" };

        var btnClean = new FlatPillButton { Bounds = new Rectangle(18, 42, 122, 30), Label = "清理临时缓存", Primary = true };
        btnClean.Click += (_, _) =>
        {
            var (mb, cnt) = SystemTools.CleanTempCaches();
            _lblToolResult.Text = $"缓存清理完成：删除 {cnt} 个文件，释放 {mb} MB";
            RefreshUi();
        };

        var btnTrim = new FlatPillButton { Bounds = new Rectangle(148, 42, 114, 30), Label = "释放闲置内存" };
        btnTrim.Click += (_, _) =>
        {
            int mb = SystemTools.TrimMemoryMb();
            _lblToolResult.Text = $"内存瘦身完成：释放约 {mb} MB";
            RefreshTopProcs();
            RefreshUi();
        };

        var btnWeb = new FlatPillButton { Bounds = new Rectangle(270, 42, 126, 30), Label = "打开 Web 控制台", CustomAccent = Theme.AccentCyan, Selected = true };
        btnWeb.Click += (_, _) => { try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{_cfg.LocalApiPort}/") { UseShellExecute = true }); } catch { } };

        var btnBat = new FlatPillButton { Bounds = new Rectangle(404, 42, 120, 30), Label = _cfg.BatteryAutoSave ? "拔电省电:开" : "拔电省电:关", Selected = _cfg.BatteryAutoSave };
        btnBat.Click += (_, _) =>
        {
            _cfg.BatteryAutoSave = !_cfg.BatteryAutoSave;
            btnBat.Label = _cfg.BatteryAutoSave ? "拔电省电:开" : "拔电省电:关";
            btnBat.Selected = _cfg.BatteryAutoSave;
            btnBat.Invalidate();
            SaveConfig();
        };

        _lblToolResult.SetBounds(18, 80, 506, 18);
        _lblToolResult.Font = Theme.FontSmall;
        _lblToolResult.ForeColor = Theme.AccentGrn;
        _lblToolResult.Text = "提示：缓存清理会自动跳过近 15 分钟活跃文件，不影响正在进行的编译任务。";

        var lbl2 = new Label { Bounds = new Rectangle(18, 108, 260, 20), Font = Theme.FontTitle, ForeColor = Theme.TextMain, Text = "内存占用 Top 6 进程雷达" };
        var btnRef = new FlatPillButton { Bounds = new Rectangle(356, 104, 78, 26), Label = "刷新列表" };
        btnRef.Click += (_, _) => RefreshTopProcs();
        var btnKill = new FlatPillButton { Bounds = new Rectangle(442, 104, 82, 26), Label = "结束选中", CustomAccent = Theme.AccentAmb };
        btnKill.Click += (_, _) =>
        {
            int idx = _lstProcs.SelectedIndex;
            if (idx >= 0 && idx < _topProcs.Count)
            {
                var item = _topProcs[idx];
                if (SystemTools.KillProcessById(item.Pid))
                {
                    _lblToolResult.Text = $"已结束进程 {item.Name} (PID {item.Pid}，原占 {item.MemMb} MB)";
                    RefreshTopProcs();
                }
            }
        };

        _lstProcs.SetBounds(18, 138, 506, 198);
        _lstProcs.BackColor = Theme.BgCard;
        _lstProcs.ForeColor = Theme.TextMain;
        _lstProcs.BorderStyle = BorderStyle.FixedSingle;
        _lstProcs.Font = new Font("Cascadia Mono", 9F);

        _pnlTools.Controls.AddRange(new Control[] { lbl1, btnClean, btnTrim, btnWeb, btnBat, _lblToolResult, lbl2, btnRef, btnKill, _lstProcs });
    }

    private void RefreshTopProcs()
    {
        _topProcs = SystemTools.GetTopMemoryProcesses(6);
        _lstProcs.Items.Clear();
        foreach (var p in _topProcs)
            _lstProcs.Items.Add($"{p.MemMb,5} MB   PID {p.Pid,-6}   {p.Name}");
    }

    private void SwitchRightTab(int tab)
    {
        _rightTab = tab;
        _editor.Visible = tab is 0 or 1;
        _graph.Visible = tab == 2;
        _pnlRules.Visible = tab == 3;
        _pnlTools.Visible = tab == 4;
        if (tab == 4) RefreshTopProcs();
        if (tab is 0 or 1) SyncEditorToCurrentFan();
        SyncAllControls();
    }

    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开 X15 Control v6.1", null, (_, _) => ShowAndActivate());
        menu.Items.Add("显示/隐藏桌面悬浮窗", null, (_, _) => { if (_hud.Visible) _hud.Hide(); else _hud.Show(); SyncAllControls(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("夜间极静（≤35% + 3.2G 流畅）", null, (_, _) => ApplySyncProfile(SyncProfile.NightSilent, manual: true));
        menu.Items.Add("日间均衡（节能睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.DayBalanced, manual: true));
        menu.Items.Add("满血性能（激进睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.Performance, manual: true));
        menu.Items.Add("一键强冷 60 秒", null, (_, _) => ToggleTurboFlush());
        menu.Items.Add("释放空闲内存", null, (_, _) => RunMemoryTrim());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("还原原厂（风扇 + 电源）", null, (_, _) => RestoreAllStock());
        menu.Items.Add("退出", null, (_, _) => ReallyExit());

        _tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "X15 Control v6.1", Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => ShowAndActivate();
    }

    private FanCurve CurrentFanCurve => _rightTab == 1 ? CurveManager.Gpu : CurveManager.Cpu;
    private void SyncEditorToCurrentFan() { _editor.CurveColor = _rightTab == 1 ? Theme.AccentGrn : Theme.AccentBlue; _editor.Load(CurrentFanCurve); }
    private void SaveEditorToCurrentFan() => _editor.SaveTo(CurrentFanCurve);

    private bool IsNightNow()
    {
        int h = DateTime.Now.Hour;
        return _cfg.NightStartHour > _cfg.NightEndHour
            ? (h >= _cfg.NightStartHour || h < _cfg.NightEndHour)
            : (h >= _cfg.NightStartHour && h < _cfg.NightEndHour);
    }

    private void CheckPowerLineSwitch()
    {
        var (ac, pct) = SystemTools.GetPowerInfo();
        if (ac == _lastAcPlugged) return;
        _lastAcPlugged = ac;
        if (!_cfg.BatteryAutoSave) return;
        if (!ac)
        {
            Logger.Info($"检测到拔掉电源（当前电量 {pct}%），自动切至离电省电静音 (2400 MHz)");
            PowerProfileManager.ApplyCustom(4, 2400);
            CurveManager.ReplaceCurves(CurveManager.NightCpu(), CurveManager.NightGpu());
            ApplyEditorCurve();
        }
        else
        {
            Logger.Info($"检测到接通交流电源（电量 {pct}%），自动恢复时段联动档位");
            ApplyAutoSchedule(force: true);
        }
    }

    private void CheckAppAutoSwitch()
    {
        if (!_cfg.AppAutoSwitchEnabled || _cfg.PerformanceApps == null || _cfg.PerformanceApps.Count == 0) return;
        if (_cfg.NightSilentLock && IsNightNow()) return;

        bool hit = false;
        string matched = "";
        foreach (var app in _cfg.PerformanceApps)
        {
            if (string.IsNullOrWhiteSpace(app)) continue;
            var ps = Process.GetProcessesByName(app.Replace(".exe", "", StringComparison.OrdinalIgnoreCase));
            if (ps.Length > 0) { hit = true; matched = app; foreach (var x in ps) x.Dispose(); break; }
        }

        if (hit && !_appBoostActive)
        {
            _appBoostActive = true;
            Logger.Info($"应用感知触发：检测到 {matched} 运行，自动切至满血性能");
            ApplySyncProfile(SyncProfile.Performance, manual: false);
        }
        else if (!hit && _appBoostActive)
        {
            _appBoostActive = false;
            var fallback = IsNightNow() ? SyncProfile.NightSilent : SyncProfile.DayBalanced;
            Logger.Info($"应用感知回落：性能应用已退出，自动恢复至 {fallback}");
            ApplySyncProfile(fallback, manual: false);
        }
    }

    private void SyncAllControls()
    {
        var active = PowerProfileManager.CurrentProfile;
        _profNight.Active = active == SyncProfile.NightSilent;
        _profBalanced.Active = active == SyncProfile.DayBalanced;
        _profPerf.Active = active == SyncProfile.Performance;

        _cmbFreq.SelectedIndex = PowerProfileManager.CurrentMaxFreqMhz switch { 0 => 0, 3800 => 1, 3200 => 2, 2800 => 3, 2400 => 4, 2000 => 5, _ => 2 };
        _cmbBoost.SelectedIndex = PowerProfileManager.CurrentBoostMode switch { 0 => 0, 4 => 1, 2 => 2, _ => 0 };

        _tabCpu.Selected = _rightTab == 0; _tabCpu.Invalidate();
        _tabGpu.Selected = _rightTab == 1; _tabGpu.Invalidate();
        _tabGraph.Selected = _rightTab == 2; _tabGraph.Invalidate();
        _tabRules.Selected = _rightTab == 3; _tabRules.Invalidate();
        _tabTools.Selected = _rightTab == 4; _tabTools.Invalidate();

        int m = _controller.TargetMode;
        _modeCustom.Selected = m == 6 && _turboFlushRemainSec <= 0; _modeCustom.Invalidate();
        _modeSilent.Selected = m == 3 && _turboFlushRemainSec <= 0; _modeSilent.Invalidate();
        _modeAuto.Selected = (m == 0 || m < 0) && _turboFlushRemainSec <= 0; _modeAuto.Invalidate();

        _btnHud.Selected = _hud.Visible; _btnHud.Invalidate();
        _btnTurbo.Selected = _turboFlushRemainSec > 0;
        _btnTurbo.Label = _turboFlushRemainSec > 0 ? $"强冷 {_turboFlushRemainSec}s" : "强冷 60s";
        _btnTurbo.Invalidate();

        bool autoSt = AutostartTaskExists();
        _btnAutostart.Label = autoSt ? "自启:开" : "自启:关"; _btnAutostart.Selected = autoSt; _btnAutostart.Invalidate();

        _btnSchedule.Label = _cfg.AutoScheduleEnabled ? $"昼夜自动({_cfg.NightStartHour}-{_cfg.NightEndHour}):开" : "昼夜自动:关";
        _btnSchedule.Selected = _cfg.AutoScheduleEnabled; _btnSchedule.Invalidate();

        _btnGuard.Label = _cfg.GuardFanConflict ? "冲突守卫:开" : "冲突守卫:关";
        _btnGuard.Selected = _cfg.GuardFanConflict; _btnGuard.Invalidate();

        _btnAppAuto.Label = _cfg.AppAutoSwitchEnabled ? "应用感知自动切档: 开" : "应用感知自动切档: 关";
        _btnAppAuto.Selected = _cfg.AppAutoSwitchEnabled; _btnAppAuto.Invalidate();

        _btnNightLock.Label = _cfg.NightSilentLock ? "夜间静音锁(禁止拉高): 开" : "夜间静音锁: 关";
        _btnNightLock.Selected = _cfg.NightSilentLock; _btnNightLock.Invalidate();
    }

    private void ApplySyncProfile(SyncProfile profile, bool manual = false)
    {
        if (manual) _manualOverrideThisSlot = true;
        if (_turboFlushRemainSec > 0) _turboFlushRemainSec = 0;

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
        if (manual) _tray?.ShowBalloonTip(1800, "X15 Control", $"已切换：{PowerProfileManager.CurrentSummary}", ToolTipIcon.Info);
    }

    private void ApplyAutoSchedule(bool force = false)
    {
        bool isNight = IsNightNow();
        string slot = isNight ? "night" : "day";
        if (!force && slot == _lastScheduleSlot) return;
        if (slot != _lastScheduleSlot) { _lastScheduleSlot = slot; _manualOverrideThisSlot = false; }
        if (!force && _manualOverrideThisSlot) return;

        var target = isNight ? SyncProfile.NightSilent : SyncProfile.DayBalanced;
        Logger.Info($"昼夜自动调度触发 ({DateTime.Now:HH:mm} -> {slot}): 切换至 {target}");
        ApplySyncProfile(target, manual: false);
    }

    private void ToggleTurboFlush()
    {
        if (_turboFlushRemainSec > 0)
        {
            _turboFlushRemainSec = 0;
            ApplyEditorCurve();
            Logger.Info("已手动取消强冷排热，恢复自定义静音曲线");
        }
        else
        {
            _turboFlushRemainSec = 60;
            OemChannel.SetFanMode(1);
            Logger.Info("已开启一键强冷排热 60 秒");
        }
        SyncAllControls();
    }

    private void RunMemoryTrim()
    {
        int freed = SystemTools.TrimMemoryMb();
        _lblFooter.Text = $"内存瘦身完成：释放约 {freed} MB  |  本机 API: http://127.0.0.1:{_cfg.LocalApiPort}/status";
        RefreshUi();
    }

    private void ApplyCustomPowerFromUi()
    {
        _manualOverrideThisSlot = true;
        int freq = _cmbFreq.SelectedIndex switch { 0 => 0, 1 => 3800, 2 => 3200, 3 => 2800, 4 => 2400, 5 => 2000, _ => 3200 };
        int boost = _cmbBoost.SelectedIndex switch { 0 => 0, 1 => 4, 2 => 2, _ => 0 };
        if (PowerProfileManager.ApplyCustom(boost, freq))
        {
            _cfg.ActiveProfile = "Custom"; _cfg.CpuBoostMode = boost; _cfg.CpuMaxFreqMhz = freq;
            SaveConfig(); SyncAllControls(); RefreshUi();
        }
    }

    private void RestoreAllStock() { _turboFlushRemainSec = 0; PowerProfileManager.RestoreOriginalPlan(); SelectMode(0); SyncAllControls(); }

    private void ApplyEditorCurve()
    {
        if (!OemChannel.Available && !OemChannel.Init()) return;
        SaveEditorToCurrentFan();
        if (_controller.ApplyCurve(CurveManager.Cpu, CurveManager.Gpu))
        {
            CurveManager.SaveToFile(); SyncAllControls(); RefreshUi();
        }
    }

    private void SelectMode(int mode)
    {
        if (mode == 6) { ApplyEditorCurve(); return; }
        if (mode == 0) _controller.RestoreStock();
        else _controller.SetMode(mode);
        SyncAllControls(); RefreshUi();
    }

    private void OnControllerAlert(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => OnControllerAlert(msg)); return; }
        _tray?.ShowBalloonTip(2500, "X15 Control", msg, ToolTipIcon.Info);
    }

    private void OnUiTick()
    {
        _tickCounter++;
        if (_turboFlushRemainSec > 0)
        {
            _turboFlushRemainSec--;
            _btnTurbo.Label = _turboFlushRemainSec > 0 ? $"强冷 {_turboFlushRemainSec}s" : "强冷 60s";
            _btnTurbo.Selected = _turboFlushRemainSec > 0;
            _btnTurbo.Invalidate();
            if (_turboFlushRemainSec == 0) { Logger.Info("强冷 60 秒结束，恢复自定义曲线"); ApplyEditorCurve(); }
        }
        if (_tickCounter % 5 == 0)
        {
            CheckAppAutoSwitch();
            CheckPowerLineSwitch();
        }
        if (_tickCounter % 30 == 0)
        {
            if (_cfg.GuardFanConflict) SystemTools.KillConflictingFanTools();
            if (_cfg.AutoScheduleEnabled) ApplyAutoSchedule(force: false);
        }
        RefreshUi();
    }

    private void RefreshUi()
    {
        var (ramPct, ramUsed, _) = SystemTools.GetRamInfo();
        var (acNow, batPct) = SystemTools.GetPowerInfo();
        _lblRam.Text = $"{(acNow ? "AC" : "BAT")}{batPct}% · M{ramPct}%";
        _lblRam.ForeColor = ramPct >= 85 ? Theme.AccentAmb : Theme.TextSub;

        var st = _controller.State;
        bool ok = st == ControllerState.Managed && !_controller.TelemetryStale && !_controller.CurveOverridden;
        Color dotColor = _turboFlushRemainSec > 0 ? Theme.AccentCyan : (ok ? Theme.AccentGrn : Theme.AccentAmb);
        _lblStatus.ForeColor = dotColor;
        _lblStatus.Text = _turboFlushRemainSec > 0 ? $"● 强冷排热 ({_turboFlushRemainSec}s)" : $"● {PowerProfileManager.CurrentSummary}";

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

            int shownCpu = dts >= 0 ? dts : ec;
            _cardCpu.TempText = shownCpu >= 0 ? $"{shownCpu}°" : "--°";
            _cardCpu.SubBadge = ec >= 0 ? $"EC {ec}°" : "";
            _cardCpu.DutyPct = cpuDuty; _cardCpu.Rpm = cpuRpm;
            _cardCpu.BarColor = ec >= 90 ? Theme.AccentAmb : Theme.AccentBlue;
            _cardCpu.Invalidate();

            _cardGpu.TempText = gpuT >= 0 ? $"{gpuT}°" : "--°";
            _cardGpu.SubBadge = gpuT <= 58 ? "低负载" : "";
            _cardGpu.DutyPct = gpuDuty; _cardGpu.Rpm = gpuRpm;
            _cardGpu.BarColor = gpuT >= 88 ? Theme.AccentAmb : Theme.AccentGrn;
            _cardGpu.Invalidate();

            _editor.LiveTemp = _rightTab == 1 ? gpuT : ec;
            _editor.LiveDuty = _rightTab == 1 ? gpuDuty : cpuDuty;
            if (_editor.Visible) _editor.Invalidate();

            _graph.Push(shownCpu, gpuT, cpuDuty);

            string tag = _turboFlushRemainSec > 0 ? $"强冷{_turboFlushRemainSec}s" : PowerProfileManager.CurrentProfile switch
            {
                SyncProfile.NightSilent => "夜间",
                SyncProfile.DayBalanced => "均衡",
                SyncProfile.Performance => "满血",
                _ => "自定义"
            };
            if (_hud.Visible) _hud.UpdateTelemetry(tag, shownCpu, cpuDuty, gpuT, gpuDuty, ramPct, dotColor);

            string trayTxt = $"X15 {PowerProfileManager.CurrentSummary} | C:{shownCpu}° {cpuDuty}%";
            _tray.Text = trayTxt.Length > 63 ? trayTxt[..63] : trayTxt;
        }
    }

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
            var psi = new ProcessStartInfo("schtasks", "/Query /TN FanSilencer") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi); p.WaitForExit(3000); return p.ExitCode == 0;
        }
        catch { return false; }
    }

    private void ToggleAutostart(bool enable)
    {
        try
        {
            string exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            string args = enable ? $"/Create /TN FanSilencer /TR \"\\\"{exe}\\\"\" /SC ONLOGON /RL HIGHEST /F" : "/Delete /TN FanSilencer /F";
            var psi = new ProcessStartInfo("schtasks", args) { UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi); p.WaitForExit(3000);
        }
        catch (Exception ex) { Logger.Error("自启设置失败: " + ex.Message); }
    }

    private void ShowAndActivate() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    private void ReallyExit()
    {
        _reallyExit = true;
        _uiTimer.Stop();
        UnregisterGlobalHotkeys();
        _api?.Dispose();
        _hud?.Close();
        PowerProfileManager.RestoreOriginalPlan();
        _controller.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Exit();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == SystemTools.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == 1) ApplySyncProfile(SyncProfile.NightSilent, manual: true);
            else if (id == 2) ApplySyncProfile(SyncProfile.DayBalanced, manual: true);
            else if (id == 3) ApplySyncProfile(SyncProfile.Performance, manual: true);
            else if (id == 4) ToggleTurboFlush();
            return;
        }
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
        if (!_reallyExit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        base.OnFormClosing(e);
    }
}
