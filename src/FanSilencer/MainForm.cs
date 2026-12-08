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
    private const int PadL = 44, PadR = 20, PadT = 20, PadB = 30;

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

            using var bgPath = Theme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 12);
            using var bgBrush = new SolidBrush(Theme.BgCard);
            using var borderPen = new Pen(Theme.Border, 1F);
            g.FillPath(bgBrush, bgPath);
            g.DrawPath(borderPen, bgPath);

            using var gridPen = new Pen(Color.FromArgb(34, 38, 46), 1F) { DashStyle = DashStyle.Dot };
            using var dimBrush = new SolidBrush(Theme.TextMuted);
            for (int p = 0; p <= 100; p += 20)
            {
                int y = PctToY(p);
                g.DrawLine(gridPen, PadL, y, Width - PadR, y);
                g.DrawString(p + "%", Theme.FontSmall, dimBrush, 8, y - 7);
            }
            for (int t = 40; t <= 100; t += 10)
            {
                int x = TempToX(t);
                g.DrawLine(gridPen, x, PadT, x, Height - PadB);
                g.DrawString(t + "°", Theme.FontSmall, dimBrush, x - (t >= 100 ? 18 : 10), Height - PadB + 8);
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

            using var curvePen = new Pen(CurveColor, 2.5F);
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
            using var handleFill = new SolidBrush(Theme.BgCard);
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
                using var pBg = new SolidBrush(Color.FromArgb(240, 28, 32, 40));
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
            if (hit >= 0 && _pts.Count > 2) { _pts.RemoveAt(hit); _hover = -1; Invalidate(); Changed?.Invoke(); EditSettled?.Invoke(); }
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
        if (_drag >= 0) { _pts[_drag].T = XToTemp(e.X); _pts[_drag].D = YToPct(e.Y); ClampPoint(_drag); Invalidate(); Changed?.Invoke(); }
        else { int h = HitPoint(e.X, e.Y); if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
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
    private int _page; // 0=Overview, 1=Curves, 2=Monitor, 3=Smart&Tools
    private bool _editingGpu;
    private int _turboFlushRemainSec;
    private int _tickCounter;
    private string _lastScheduleSlot = "";
    private bool _manualOverrideThisSlot;
    private bool _appBoostActive;
    private bool _lastAcPlugged = true;

    // Sidebar
    private readonly SidebarNavItem _navOverview = new();
    private readonly SidebarNavItem _navCurves = new();
    private readonly SidebarNavItem _navMonitor = new();
    private readonly SidebarNavItem _navTools = new();
    private readonly Label _lblSideSys = new();
    private readonly FlatPillButton _btnTurbo = new();
    private readonly FlatPillButton _btnHud = new();
    private readonly FlatPillButton _btnAutostart = new();
    private readonly FlatPillButton _btnStock = new();

    // Pages
    private readonly Panel _pgOverview = new();
    private readonly Panel _pgCurves = new();
    private readonly Panel _pgMonitor = new();
    private readonly Panel _pgTools = new();

    // Overview page
    private readonly Label _lblStatus = new();
    private readonly ArcGaugeCard _gaugeCpu = new();
    private readonly ArcGaugeCard _gaugeGpu = new();
    private readonly ProfileCardButton _profNight = new();
    private readonly ProfileCardButton _profBalanced = new();
    private readonly ProfileCardButton _profPerf = new();
    private readonly SegmentedControl _segFreq = new();
    private readonly SegmentedControl _segBoost = new();

    // Curves page
    private readonly SegmentedControl _segFanSelect = new();
    private readonly FlatPillButton _btnApplyCurve = new();
    private readonly CurveEditor _editor = new();
    private readonly SegmentedControl _segEcMode = new();
    private readonly Label _lblCurveNodes = new();

    // Monitor page
    private readonly TelemetryGraph _graph = new();
    private readonly Label _lblMonStats = new();

    // Smart & Tools page
    private readonly FlatPillButton _btnSchedule = new();
    private readonly FlatPillButton _btnAppAuto = new();
    private readonly FlatPillButton _btnNightLock = new();
    private readonly FlatPillButton _btnGuard = new();
    private readonly FlatPillButton _btnBatSave = new();
    private readonly TextBox _txtPerfApps = new();
    private readonly ProcessRadarList _procRadar = new();
    private readonly Label _lblToolMsg = new();

    private static readonly int[] FreqOptions = { 0, 4000, 3500, 3000, 2500, 2000 };
    private static readonly int[] BoostOptions = { 0, 4, 2 };

    public MainForm()
    {
        string appDir = AppContext.BaseDirectory;
        Logger.Init(Path.Combine(appDir, "logs"));
        Logger.Info("===== X15 Control · Nako Edition v7.1 启动 =====");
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
            MessageBox.Show(this, "未找到 Control Center 的 InsydeDCHU.dll。", "OEM 通道不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            PowerProfileManager.CaptureOriginalPlan();
            _controller.CaptureControlCenterState();
            if (!CurveManager.LoadFromFile()) CurveManager.LoadCurrent();
            _controller.StartTelemetry();

            var appData = OemChannel.GetAppData(4, 0, 256);
            int fwMode = appData.Length > 5 ? appData[5] : 0;
            if (fwMode is 3 or 6) _controller.AdoptMode(fwMode);

            if (_cfg.ApplyModeOnStart)
            {
                if (_cfg.AutoScheduleEnabled) ApplyAutoSchedule(force: true);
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
                var (ac, bat) = SystemTools.GetPowerInfo();
                return new
                {
                    version = "7.1.0-nako",
                    acPlugged = ac,
                    batteryPct = bat,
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
            setProfile: name => BeginInvoke(() => { if (Enum.TryParse<SyncProfile>(name, true, out var prof) && prof != SyncProfile.Custom) ApplySyncProfile(prof, manual: true); }),
            toggleTurbo: () => BeginInvoke(ToggleTurboFlush),
            trimRam: () => SystemTools.TrimMemoryMb()
        );
        _api.Start(_cfg.LocalApiPort);
    }

    private void RegisterGlobalHotkeys()
    {
        uint mod = SystemTools.MOD_CONTROL | SystemTools.MOD_ALT | SystemTools.MOD_NOREPEAT;
        SystemTools.RegisterHotKey(Handle, 1, mod, (uint)Keys.D1);
        SystemTools.RegisterHotKey(Handle, 2, mod, (uint)Keys.D2);
        SystemTools.RegisterHotKey(Handle, 3, mod, (uint)Keys.D3);
        SystemTools.RegisterHotKey(Handle, 4, mod, (uint)Keys.D0);
    }

    private void SetupUi()
    {
        Text = "X15 Control · v7.1";
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextMain;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(920, 560);
        Font = Theme.FontBody;
        Icon = SystemIcons.Application;

        // ===== Left Sidebar (0..186) =====
        var sidebar = new Panel { Bounds = new Rectangle(0, 0, 186, 560), BackColor = Theme.BgSidebar };
        var sideBorder = new Panel { Bounds = new Rectangle(185, 0, 1, 560), BackColor = Theme.BorderSub };

        var lblBrand = new Label { Bounds = new Rectangle(22, 20, 146, 26), Font = Theme.FontBrand, ForeColor = Theme.TextMain, Text = "X15 Control" };
        var lblVer = new Label { Bounds = new Rectangle(22, 46, 140, 16), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "Nako Edition · v7.1" };

        _navOverview.SetBounds(0, 84, 184, 40); _navOverview.Glyph = "◉"; _navOverview.Label = "仪表总览"; _navOverview.Active = true;
        _navOverview.Click += (_, _) => SwitchPage(0);

        _navCurves.SetBounds(0, 128, 184, 40); _navCurves.Glyph = "∿"; _navCurves.Label = "风扇曲线";
        _navCurves.Click += (_, _) => SwitchPage(1);

        _navMonitor.SetBounds(0, 172, 184, 40); _navMonitor.Glyph = "▤"; _navMonitor.Label = "实时监控";
        _navMonitor.Click += (_, _) => SwitchPage(2);

        _navTools.SetBounds(0, 216, 184, 40); _navTools.Glyph = "⚙"; _navTools.Label = "智能与工具";
        _navTools.Click += (_, _) => SwitchPage(3);

        // Sidebar bottom utility dock
        _lblSideSys.SetBounds(18, 412, 152, 34);
        _lblSideSys.Font = Theme.FontSmall;
        _lblSideSys.ForeColor = Theme.TextSub;
        _lblSideSys.Text = "AC --% · RAM --%";

        _btnTurbo.SetBounds(16, 452, 152, 30); _btnTurbo.Label = "强冷排热 60s"; _btnTurbo.CustomAccent = Theme.AccentCyan;
        _btnTurbo.Click += (_, _) => ToggleTurboFlush();

        _btnHud.SetBounds(16, 490, 72, 26); _btnHud.Label = "悬浮窗";
        _btnHud.Click += (_, _) => { _cfg.ShowMiniHud = !_hud.Visible; if (_cfg.ShowMiniHud) _hud.Show(); else _hud.Hide(); SaveConfig(); SyncAllControls(); };

        _btnAutostart.SetBounds(96, 490, 72, 26); _btnAutostart.Label = "自启";
        _btnAutostart.Click += (_, _) => { ToggleAutostart(!AutostartTaskExists()); SyncAllControls(); };

        _btnStock.SetBounds(16, 522, 152, 26); _btnStock.Label = "还原原厂默认";
        _btnStock.Click += (_, _) => RestoreAllStock();

        sidebar.Controls.AddRange(new Control[] { lblBrand, lblVer, _navOverview, _navCurves, _navMonitor, _navTools, _lblSideSys, _btnTurbo, _btnHud, _btnAutostart, _btnStock, sideBorder });

        // ===== Right Content Pages (x = 186..920, width = 734) =====
        var contentRect = new Rectangle(186, 0, 734, 560);
        _pgOverview.Bounds = contentRect; _pgOverview.BackColor = Theme.BgWindow;
        _pgCurves.Bounds = contentRect;   _pgCurves.BackColor = Theme.BgWindow;   _pgCurves.Visible = false;
        _pgMonitor.Bounds = contentRect;  _pgMonitor.BackColor = Theme.BgWindow;  _pgMonitor.Visible = false;
        _pgTools.Bounds = contentRect;    _pgTools.BackColor = Theme.BgWindow;    _pgTools.Visible = false;

        BuildOverviewPage();
        BuildCurvesPage();
        BuildMonitorPage();
        BuildToolsPage();

        Controls.AddRange(new Control[] { sidebar, _pgOverview, _pgCurves, _pgMonitor, _pgTools });
    }

    private void BuildOverviewPage()
    {
        var lblH = new Label { Bounds = new Rectangle(28, 22, 98, 28), Font = Theme.FontHeader, ForeColor = Theme.TextMain, Text = "仪表总览" };
        _lblStatus.SetBounds(136, 27, 456, 20); _lblStatus.Font = Theme.FontBody; _lblStatus.ForeColor = Theme.AccentGrn; _lblStatus.Text = "● 初始化中…";

        var btnWeb = new FlatPillButton { Bounds = new Rectangle(602, 22, 104, 28), Label = "Web 控制台", CustomAccent = Theme.AccentCyan };
        btnWeb.Click += (_, _) => { try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{_cfg.LocalApiPort}/") { UseShellExecute = true }); } catch { } };

        // Dual Arc Gauge Cards
        _gaugeCpu.SetBounds(28, 66, 330, 122); _gaugeCpu.Title = "CPU"; _gaugeCpu.Accent = Theme.AccentBlue;
        _gaugeGpu.SetBounds(376, 66, 330, 122); _gaugeGpu.Title = "GPU"; _gaugeGpu.Accent = Theme.AccentGrn;

        // 3 Synced Profile Cards (horizontal 3-column grid!)
        var lblSec1 = new Label { Bounds = new Rectangle(28, 208, 300, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "性能与风扇一键联动  ·  Ctrl+Alt+1 / 2 / 3" };

        _profNight.SetBounds(28, 232, 218, 68);
        _profNight.Title = "夜间极静"; _profNight.Subtitle = "流畅不卡 · 36–40% 轻音"; _profNight.TagText = "推荐"; _profNight.Accent = Theme.AccentBlue;
        _profNight.Click += (_, _) => ApplySyncProfile(SyncProfile.NightSilent, manual: true);

        _profBalanced.SetBounds(258, 232, 218, 68);
        _profBalanced.Title = "日间均衡"; _profBalanced.Subtitle = "节能睿频 · 均衡散热"; _profBalanced.TagText = "日常"; _profBalanced.Accent = Theme.AccentGrn;
        _profBalanced.Click += (_, _) => ApplySyncProfile(SyncProfile.DayBalanced, manual: true);

        _profPerf.SetBounds(488, 232, 218, 68);
        _profPerf.Title = "满血性能"; _profPerf.Subtitle = "激进睿频 · 强冷释放"; _profPerf.TagText = "游戏/炼丹"; _profPerf.Accent = Theme.AccentAmb;
        _profPerf.Click += (_, _) => ApplySyncProfile(SyncProfile.Performance, manual: true);

        // Custom Segmented Controls for CPU Frequency & Boost (ZERO ugly native dropdowns!)
        var lblSec2 = new Label { Bounds = new Rectangle(28, 324, 300, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "CPU 频率上限（即时生效）" };
        _segFreq.SetBounds(28, 348, 678, 36);
        _segFreq.Items = new[] { "不限频", "4.0 GHz", "3.5 GHz", "3.0 GHz", "2.5 GHz", "2.0 GHz" };
        _segFreq.SelectedIndexChanged += idx => ApplyCustomPower(BoostOptions[Math.Clamp(_segBoost.SelectedIndex, 0, 2)], FreqOptions[idx]);

        var lblSec3 = new Label { Bounds = new Rectangle(28, 404, 300, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "CPU 睿频调度策略" };
        _segBoost.SetBounds(28, 428, 420, 36);
        _segBoost.Items = new[] { "关闭睿频", "节能睿频", "激进睿频" };
        _segBoost.SelectedIndexChanged += idx => ApplyCustomPower(BoostOptions[idx], FreqOptions[Math.Clamp(_segFreq.SelectedIndex, 0, FreqOptions.Length - 1)]);

        var btnQuickTrim = new FlatPillButton { Bounds = new Rectangle(466, 428, 114, 36), Label = "释放闲置内存" };
        btnQuickTrim.Click += (_, _) => RunMemoryTrim();

        var btnQuickClean = new FlatPillButton { Bounds = new Rectangle(592, 428, 114, 36), Label = "清理临时缓存" };
        btnQuickClean.Click += (_, _) => { var (mb, cnt) = SystemTools.CleanTempCaches(); _tray?.ShowBalloonTip(2000, "缓存清理完成", $"已清理 {cnt} 个文件，释放 {mb} MB", ToolTipIcon.Info); };

        var lblTip = new Label { Bounds = new Rectangle(28, 496, 678, 20), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "已移除 97°C 软件全速强切 · 5 帧中位数防抖 · 本机自动化接口 http://127.0.0.1:18737/" };

        _pgOverview.Controls.AddRange(new Control[] { lblH, _lblStatus, btnWeb, _gaugeCpu, _gaugeGpu, lblSec1, _profNight, _profBalanced, _profPerf, lblSec2, _segFreq, lblSec3, _segBoost, btnQuickTrim, btnQuickClean, lblTip });
    }

    private void BuildCurvesPage()
    {
        var lblH = new Label { Bounds = new Rectangle(28, 22, 160, 28), Font = Theme.FontHeader, ForeColor = Theme.TextMain, Text = "风扇曲线" };

        _segFanSelect.SetBounds(160, 20, 196, 32);
        _segFanSelect.Items = new[] { "CPU 风扇", "GPU 风扇" };
        _segFanSelect.SelectedIndexChanged += idx => { _editingGpu = idx == 1; SyncEditorToCurrentFan(); RefreshUi(); };

        _btnApplyCurve.SetBounds(596, 20, 110, 32); _btnApplyCurve.Label = "写入 EC"; _btnApplyCurve.Primary = true;
        _btnApplyCurve.Click += (_, _) => ApplyEditorCurve();

        _editor.SetBounds(28, 66, 678, 404);
        _editor.Changed += () => SaveEditorToCurrentFan();
        _editor.EditSettled += () => { SaveEditorToCurrentFan(); CurveManager.SaveToFile(); };

        _segEcMode.SetBounds(28, 486, 290, 34);
        _segEcMode.Items = new[] { "自定义曲线", "固件静音", "原厂自动" };
        _segEcMode.SelectedIndexChanged += idx => SelectMode(idx == 0 ? 6 : (idx == 1 ? 3 : 0));

        _lblCurveNodes.SetBounds(334, 494, 372, 20);
        _lblCurveNodes.Font = Theme.FontSmall;
        _lblCurveNodes.ForeColor = Theme.TextMuted;
        _lblCurveNodes.TextAlign = ContentAlignment.MiddleRight;

        _pgCurves.Controls.AddRange(new Control[] { lblH, _segFanSelect, _btnApplyCurve, _editor, _segEcMode, _lblCurveNodes });
    }

    private void BuildMonitorPage()
    {
        var lblH = new Label { Bounds = new Rectangle(28, 22, 200, 28), Font = Theme.FontHeader, ForeColor = Theme.TextMain, Text = "实时监控（60s）" };
        var btnLog = new FlatPillButton { Bounds = new Rectangle(614, 22, 92, 28), Label = "打开日志" };
        btnLog.Click += (_, _) => { try { Process.Start("explorer.exe", Logger.LogDir); } catch { } };

        _graph.SetBounds(28, 66, 678, 412);
        _lblMonStats.SetBounds(28, 494, 678, 22);
        _lblMonStats.Font = Theme.FontBody;
        _lblMonStats.ForeColor = Theme.TextSub;

        _pgMonitor.Controls.AddRange(new Control[] { lblH, btnLog, _graph, _lblMonStats });
    }

    private void BuildToolsPage()
    {
        var lblH = new Label { Bounds = new Rectangle(28, 22, 200, 28), Font = Theme.FontHeader, ForeColor = Theme.TextMain, Text = "智能与工具" };
        _lblToolMsg.SetBounds(160, 28, 540, 20); _lblToolMsg.Font = Theme.FontSmall; _lblToolMsg.ForeColor = Theme.AccentGrn; _lblToolMsg.Text = "";

        // Left card: Smart automation toggles + Whitelist
        var lblS1 = new Label { Bounds = new Rectangle(28, 64, 200, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "自动化守卫" };
        _btnSchedule.SetBounds(28, 88, 158, 32); _btnSchedule.CustomAccent = Theme.AccentGrn;
        _btnSchedule.Click += (_, _) => { _cfg.AutoScheduleEnabled = !_cfg.AutoScheduleEnabled; _manualOverrideThisSlot = false; SaveConfig(); if (_cfg.AutoScheduleEnabled) ApplyAutoSchedule(true); SyncAllControls(); };

        _btnAppAuto.SetBounds(194, 88, 150, 32); _btnAppAuto.CustomAccent = Theme.AccentBlue;
        _btnAppAuto.Click += (_, _) => { _cfg.AppAutoSwitchEnabled = !_cfg.AppAutoSwitchEnabled; SaveConfig(); SyncAllControls(); };

        _btnNightLock.SetBounds(28, 128, 158, 32); _btnNightLock.CustomAccent = Theme.AccentBlue;
        _btnNightLock.Click += (_, _) => { _cfg.NightSilentLock = !_cfg.NightSilentLock; SaveConfig(); SyncAllControls(); };

        _btnGuard.SetBounds(194, 128, 150, 32); _btnGuard.CustomAccent = Theme.AccentCyan;
        _btnGuard.Click += (_, _) => { _cfg.GuardFanConflict = !_cfg.GuardFanConflict; SaveConfig(); if (_cfg.GuardFanConflict) SystemTools.KillConflictingFanTools(); SyncAllControls(); };

        _btnBatSave.SetBounds(28, 168, 158, 32); _btnBatSave.CustomAccent = Theme.AccentAmb;
        _btnBatSave.Click += (_, _) => { _cfg.BatteryAutoSave = !_cfg.BatteryAutoSave; SaveConfig(); SyncAllControls(); };

        var btnWeb2 = new FlatPillButton { Bounds = new Rectangle(194, 168, 150, 32), Label = "打开 Web 仪表盘", CustomAccent = Theme.AccentCyan };
        btnWeb2.Click += (_, _) => { try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{_cfg.LocalApiPort}/") { UseShellExecute = true }); } catch { } };

        var lblApps = new Label { Bounds = new Rectangle(28, 220, 316, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "性能应用白名单（逗号分隔，日间自动切满血）" };
        _txtPerfApps.SetBounds(28, 244, 242, 28);
        _txtPerfApps.BackColor = Theme.BgCard; _txtPerfApps.ForeColor = Theme.TextMain; _txtPerfApps.BorderStyle = BorderStyle.FixedSingle;
        _txtPerfApps.Text = string.Join(", ", _cfg.PerformanceApps ?? new List<string>());

        var btnSaveApps = new FlatPillButton { Bounds = new Rectangle(278, 243, 66, 28), Label = "保存", Primary = true };
        btnSaveApps.Click += (_, _) =>
        {
            _cfg.PerformanceApps = _txtPerfApps.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            SaveConfig();
            _lblToolMsg.Text = "白名单已保存";
        };

        var lblMaint = new Label { Bounds = new Rectangle(28, 296, 316, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "一键系统维护" };
        var btnClean = new FlatPillButton { Bounds = new Rectangle(28, 320, 154, 34), Label = "清理临时缓存", Primary = true };
        btnClean.Click += (_, _) => { var (mb, cnt) = SystemTools.CleanTempCaches(); _lblToolMsg.Text = $"缓存清理完成：删 {cnt} 个文件，释放 {mb} MB"; };

        var btnTrim = new FlatPillButton { Bounds = new Rectangle(190, 320, 154, 34), Label = "释放闲置内存" };
        btnTrim.Click += (_, _) => { int mb = SystemTools.TrimMemoryMb(); _lblToolMsg.Text = $"内存瘦身完成：释放约 {mb} MB"; RefreshTopProcs(); };

        // Right card: Custom Owner-Drawn Process Radar (NO ugly native white scrollbar!)
        var lblRadar = new Label { Bounds = new Rectangle(372, 64, 200, 18), Font = Theme.FontSmall, ForeColor = Theme.TextMuted, Text = "内存占用 Top 6 进程雷达" };
        var btnRefreshProc = new FlatPillButton { Bounds = new Rectangle(638, 58, 68, 26), Label = "刷新" };
        btnRefreshProc.Click += (_, _) => RefreshTopProcs();

        _procRadar.SetBounds(372, 90, 334, 232);
        _procRadar.KillRequested += item =>
        {
            if (SystemTools.KillProcessById(item.Pid))
            {
                _lblToolMsg.Text = $"已结束 {item.Name}（原占 {item.MemMb} MB）";
                RefreshTopProcs();
            }
        };

        _pgTools.Controls.AddRange(new Control[]
        {
            lblH, _lblToolMsg, lblS1, _btnSchedule, _btnAppAuto, _btnNightLock, _btnGuard, _btnBatSave, btnWeb2,
            lblApps, _txtPerfApps, btnSaveApps, lblMaint, btnClean, btnTrim, lblRadar, btnRefreshProc, _procRadar
        });
    }

    private void SwitchPage(int p)
    {
        _page = p;
        _pgOverview.Visible = p == 0;
        _pgCurves.Visible = p == 1;
        _pgMonitor.Visible = p == 2;
        _pgTools.Visible = p == 3;
        _navOverview.Active = p == 0;
        _navCurves.Active = p == 1;
        _navMonitor.Active = p == 2;
        _navTools.Active = p == 3;
        if (p == 1) SyncEditorToCurrentFan();
        if (p == 3) RefreshTopProcs();
    }

    private void RefreshTopProcs() => _procRadar.SetItems(SystemTools.GetTopMemoryProcesses(6));

    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开 X15 Control v7.1", null, (_, _) => ShowAndActivate());
        menu.Items.Add("显示/隐藏桌面悬浮窗", null, (_, _) => { if (_hud.Visible) _hud.Hide(); else _hud.Show(); SyncAllControls(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("夜间极静（流畅 + 36–40% 轻音）", null, (_, _) => ApplySyncProfile(SyncProfile.NightSilent, manual: true));
        menu.Items.Add("日间均衡（节能睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.DayBalanced, manual: true));
        menu.Items.Add("满血性能（激进睿频）", null, (_, _) => ApplySyncProfile(SyncProfile.Performance, manual: true));
        menu.Items.Add("一键强冷 60 秒", null, (_, _) => ToggleTurboFlush());
        menu.Items.Add("释放空闲内存", null, (_, _) => RunMemoryTrim());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("还原原厂（风扇 + 电源）", null, (_, _) => RestoreAllStock());
        menu.Items.Add("退出", null, (_, _) => ReallyExit());

        _tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "X15 Control v7.1", Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => ShowAndActivate();
    }

    private FanCurve CurrentFanCurve => _editingGpu ? CurveManager.Gpu : CurveManager.Cpu;
    private void SyncEditorToCurrentFan() { _editor.CurveColor = _editingGpu ? Theme.AccentGrn : Theme.AccentBlue; _editor.Load(CurrentFanCurve); }
    private void SaveEditorToCurrentFan() => _editor.SaveTo(CurrentFanCurve);

    private bool IsNightNow()
    {
        int h = DateTime.Now.Hour;
        return _cfg.NightStartHour > _cfg.NightEndHour ? (h >= _cfg.NightStartHour || h < _cfg.NightEndHour) : (h >= _cfg.NightStartHour && h < _cfg.NightEndHour);
    }

    private void CheckPowerLineSwitch()
    {
        var (ac, pct) = SystemTools.GetPowerInfo();
        if (ac == _lastAcPlugged) return;
        _lastAcPlugged = ac;
        if (!_cfg.BatteryAutoSave) return;
        if (!ac)
        {
            Logger.Info($"检测到拔掉电源（电量 {pct}%），切至离电省电 (2400 MHz)");
            PowerProfileManager.ApplyCustom(4, 2400);
            CurveManager.ReplaceCurves(CurveManager.NightCpu(), CurveManager.NightGpu());
            ApplyEditorCurve();
        }
        else { ApplyAutoSchedule(force: true); }
    }

    private void CheckAppAutoSwitch()
    {
        if (!_cfg.AppAutoSwitchEnabled || _cfg.PerformanceApps == null || _cfg.PerformanceApps.Count == 0) return;
        if (_cfg.NightSilentLock && IsNightNow()) return;

        bool hit = false; string matched = "";
        foreach (var app in _cfg.PerformanceApps)
        {
            if (string.IsNullOrWhiteSpace(app)) continue;
            var ps = Process.GetProcessesByName(app.Replace(".exe", "", StringComparison.OrdinalIgnoreCase));
            if (ps.Length > 0) { hit = true; matched = app; foreach (var x in ps) x.Dispose(); break; }
        }
        if (hit && !_appBoostActive) { _appBoostActive = true; Logger.Info($"应用感知：{matched} 启动 -> 满血性能"); ApplySyncProfile(SyncProfile.Performance, false); }
        else if (!hit && _appBoostActive) { _appBoostActive = false; ApplySyncProfile(IsNightNow() ? SyncProfile.NightSilent : SyncProfile.DayBalanced, false); }
    }

    private void SyncAllControls()
    {
        var active = PowerProfileManager.CurrentProfile;
        _profNight.Active = active == SyncProfile.NightSilent;
        _profBalanced.Active = active == SyncProfile.DayBalanced;
        _profPerf.Active = active == SyncProfile.Performance;

        int fIdx = Array.IndexOf(FreqOptions, PowerProfileManager.CurrentMaxFreqMhz);
        _segFreq.SelectedIndex = fIdx >= 0 ? fIdx : 0;
        int bIdx = Array.IndexOf(BoostOptions, PowerProfileManager.CurrentBoostMode);
        _segBoost.SelectedIndex = bIdx >= 0 ? bIdx : 1;

        int m = _controller.TargetMode;
        _segEcMode.SelectedIndex = m == 6 ? 0 : (m == 3 ? 1 : 2);

        _btnHud.Selected = _hud.Visible; _btnHud.Invalidate();
        _btnTurbo.Selected = _turboFlushRemainSec > 0;
        _btnTurbo.Label = _turboFlushRemainSec > 0 ? $"强冷 {_turboFlushRemainSec}s" : "强冷排热 60s";
        _btnTurbo.Invalidate();

        bool autoSt = AutostartTaskExists();
        _btnAutostart.Selected = autoSt; _btnAutostart.Label = autoSt ? "自启:开" : "自启:关"; _btnAutostart.Invalidate();

        _btnSchedule.Selected = _cfg.AutoScheduleEnabled; _btnSchedule.Label = _cfg.AutoScheduleEnabled ? $"昼夜({_cfg.NightStartHour}-{_cfg.NightEndHour}):开" : "昼夜调度:关"; _btnSchedule.Invalidate();
        _btnAppAuto.Selected = _cfg.AppAutoSwitchEnabled; _btnAppAuto.Label = _cfg.AppAutoSwitchEnabled ? "应用感知:开" : "应用感知:关"; _btnAppAuto.Invalidate();
        _btnNightLock.Selected = _cfg.NightSilentLock; _btnNightLock.Label = _cfg.NightSilentLock ? "夜间静音锁:开" : "夜间静音锁:关"; _btnNightLock.Invalidate();
        _btnGuard.Selected = _cfg.GuardFanConflict; _btnGuard.Label = _cfg.GuardFanConflict ? "冲突守卫:开" : "冲突守卫:关"; _btnGuard.Invalidate();
        _btnBatSave.Selected = _cfg.BatteryAutoSave; _btnBatSave.Label = _cfg.BatteryAutoSave ? "拔电省电:开" : "拔电省电:关"; _btnBatSave.Invalidate();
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
        if (manual) _tray?.ShowBalloonTip(1600, "X15 Control", $"已切换：{PowerProfileManager.CurrentSummary}", ToolTipIcon.Info);
    }

    private void ApplyCustomPower(int boost, int freq)
    {
        _manualOverrideThisSlot = true;
        if (PowerProfileManager.ApplyCustom(boost, freq))
        {
            _cfg.ActiveProfile = "Custom"; _cfg.CpuBoostMode = boost; _cfg.CpuMaxFreqMhz = freq;
            SaveConfig(); SyncAllControls(); RefreshUi();
        }
    }

    private void ApplyAutoSchedule(bool force = false)
    {
        bool isNight = IsNightNow();
        string slot = isNight ? "night" : "day";
        if (!force && slot == _lastScheduleSlot) return;
        if (slot != _lastScheduleSlot) { _lastScheduleSlot = slot; _manualOverrideThisSlot = false; }
        if (!force && _manualOverrideThisSlot) return;
        ApplySyncProfile(isNight ? SyncProfile.NightSilent : SyncProfile.DayBalanced, manual: false);
    }

    private void ToggleTurboFlush()
    {
        if (_turboFlushRemainSec > 0) { _turboFlushRemainSec = 0; ApplyEditorCurve(); }
        else { _turboFlushRemainSec = 60; OemChannel.SetFanMode(1); }
        SyncAllControls();
    }

    private void RunMemoryTrim()
    {
        int freed = SystemTools.TrimMemoryMb();
        _tray?.ShowBalloonTip(1800, "内存瘦身完成", $"已释放约 {freed} MB", ToolTipIcon.Info);
        RefreshUi();
    }

    private void RestoreAllStock() { _turboFlushRemainSec = 0; PowerProfileManager.RestoreOriginalPlan(); SelectMode(0); SyncAllControls(); }

    private void ApplyEditorCurve()
    {
        if (!OemChannel.Available && !OemChannel.Init()) return;
        SaveEditorToCurrentFan();
        if (_controller.ApplyCurve(CurveManager.Cpu, CurveManager.Gpu)) { CurveManager.SaveToFile(); SyncAllControls(); RefreshUi(); }
    }

    private void SelectMode(int mode)
    {
        if (mode == 6) { ApplyEditorCurve(); return; }
        if (mode == 0) _controller.RestoreStock(); else _controller.SetMode(mode);
        SyncAllControls(); RefreshUi();
    }

    private void OnControllerAlert(string msg) { if (InvokeRequired) { BeginInvoke(() => OnControllerAlert(msg)); return; } _tray?.ShowBalloonTip(2500, "X15 Control", msg, ToolTipIcon.Info); }

    private void OnUiTick()
    {
        _tickCounter++;
        if (_turboFlushRemainSec > 0)
        {
            _turboFlushRemainSec--;
            _btnTurbo.Label = _turboFlushRemainSec > 0 ? $"强冷 {_turboFlushRemainSec}s" : "强冷排热 60s";
            _btnTurbo.Selected = _turboFlushRemainSec > 0;
            _btnTurbo.Invalidate();
            if (_turboFlushRemainSec == 0) ApplyEditorCurve();
        }
        if (_tickCounter % 5 == 0) { CheckAppAutoSwitch(); CheckPowerLineSwitch(); }
        if (_tickCounter % 30 == 0)
        {
            if (_cfg.GuardFanConflict) SystemTools.KillConflictingFanTools();
            if (_cfg.AutoScheduleEnabled) ApplyAutoSchedule(false);
        }
        RefreshUi();
    }

    private void RefreshUi()
    {
        var (ramPct, ramUsed, ramTot) = SystemTools.GetRamInfo();
        var (acNow, batPct) = SystemTools.GetPowerInfo();
        _lblSideSys.Text = $"{(acNow ? "AC 供电" : "电池")} {batPct}%\r\n内存 {ramPct}% ({ramUsed:0.0}/{ramTot:0.0}G)";

        var st = _controller.State;
        bool ok = st == ControllerState.Managed && !_controller.TelemetryStale && !_controller.CurveOverridden;
        Color dotColor = _turboFlushRemainSec > 0 ? Theme.AccentCyan : (ok ? Theme.AccentGrn : Theme.AccentAmb);
        _lblStatus.ForeColor = dotColor;
        _lblStatus.Text = _turboFlushRemainSec > 0 ? $"● 强冷排热中 ({_turboFlushRemainSec}s)" : $"● {PowerProfileManager.CurrentSummary}";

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

            _gaugeCpu.TempText = shownCpu >= 0 ? $"{shownCpu}°" : "--°";
            _gaugeCpu.SubBadge = ec >= 0 ? $"EC {ec}°" : "";
            _gaugeCpu.DutyPct = cpuDuty; _gaugeCpu.Rpm = cpuRpm;
            _gaugeCpu.Accent = ec >= 92 ? Theme.AccentAmb : Theme.AccentBlue;
            _gaugeCpu.Invalidate();

            _gaugeGpu.TempText = gpuT >= 0 ? $"{gpuT}°" : "--°";
            _gaugeGpu.SubBadge = gpuT <= 58 ? "低负载" : "";
            _gaugeGpu.DutyPct = gpuDuty; _gaugeGpu.Rpm = gpuRpm;
            _gaugeGpu.Accent = gpuT >= 90 ? Theme.AccentAmb : Theme.AccentGrn;
            _gaugeGpu.Invalidate();

            _editor.LiveTemp = _editingGpu ? gpuT : ec;
            _editor.LiveDuty = _editingGpu ? gpuDuty : cpuDuty;
            if (_pgCurves.Visible) _editor.Invalidate();

            _lblCurveNodes.Text = string.Join("  ", CurrentFanCurve.Points.Select(p => $"{p.T}°→{p.D}%"));
            _graph.Push(shownCpu, gpuT, cpuDuty);
            _lblMonStats.Text = $"CPU {shownCpu}°C (EC {ec}°) · {cpuDuty}% / {cpuRpm} RPM    |    GPU {gpuT}°C · {gpuDuty}% / {gpuRpm} RPM    |    RAM {ramPct}%";

            string tag = _turboFlushRemainSec > 0 ? $"强冷{_turboFlushRemainSec}s" : PowerProfileManager.CurrentProfile switch
            {
                SyncProfile.NightSilent => "夜间", SyncProfile.DayBalanced => "均衡", SyncProfile.Performance => "满血", _ => "自定义"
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
        _reallyExit = true; _uiTimer.Stop();
        for (int id = 1; id <= 4; id++) SystemTools.UnregisterHotKey(Handle, id);
        _api?.Dispose(); _hud?.Close();
        PowerProfileManager.RestoreOriginalPlan(); _controller.Dispose();
        _tray.Visible = false; _tray.Dispose(); Application.Exit();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == SystemTools.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == 1) ApplySyncProfile(SyncProfile.NightSilent, true);
            else if (id == 2) ApplySyncProfile(SyncProfile.DayBalanced, true);
            else if (id == 3) ApplySyncProfile(SyncProfile.Performance, true);
            else if (id == 4) ToggleTurboFlush();
            return;
        }
        if (m.Msg == 0x0218 && (m.WParam.ToInt64() is 0x07 or 0x12)) { OemChannel.Reset(); Logger.Info("睡眠唤醒，OEM 通道已重置"); }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_reallyExit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        base.OnFormClosing(e);
    }
}
