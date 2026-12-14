using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using SpectreHelper.Native;

namespace SpectreHelper.UI
{
    public class TrayForm : Form
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        private const int DefaultLogicalW = 630;
        private const int DefaultLogicalH = 770;

        private AppSettings _settings;
        private ThermalMonitor _monitor;
        private FanCurveEngine _fanEngine;
        private HotkeyPenController _hotkeyCtrl;
        private NotifyIcon _trayIcon;
        private System.Windows.Forms.Timer _pollTimer;
        private bool _isPolling;
        private bool _reallyExiting;
        private bool _uiSyncing;
        private double _lastTempC = double.NaN;
        private int _lastFan1Rpm = -1;
        private int _lastFan2Rpm = -1;
        private int _lastBattPct = -1;
        private bool _lastOnAc = false;
        private int _lastPowerState = -1; // -1=unknown, 0=battery, 1=AC
        private bool _initializedLayout;
        private float _dpiScale = 1.0f;

        // Tracked styled controls for deterministic 1-pass DPI rescaling (zero WinForms double-scaling)
        private readonly List<Panel> _flowCards = new List<Panel>();
        private readonly List<Panel> _fillCards = new List<Panel>();
        private readonly List<Button> _fillButtons = new List<Button>();
        private readonly List<Button> _flatButtons = new List<Button>();
        private readonly List<TrackBar> _trackBars = new List<TrackBar>();

        // Tray menu dynamic references
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miTrayHeader;
        private Dictionary<BiosThermalMode, ToolStripMenuItem> _miThermalModes = new Dictionary<BiosThermalMode, ToolStripMenuItem>();
        private ToolStripMenuItem _miAutoPower;
        private ToolStripMenuItem _miCpuMax;
        private ToolStripMenuItem _miFanBiosAuto;
        private ToolStripMenuItem _miFanSmartCurve;
        private ToolStripMenuItem _miFanQuiet;
        private ToolStripMenuItem _miFanBal;
        private ToolStripMenuItem _miFanHigh;
        private ToolStripMenuItem _miFanMax;
        private ToolStripMenuItem _miDisplayMenu;
        private ToolStripMenuItem _miTouchpad;
        private ToolStripMenuItem _miMuteSpk;
        private ToolStripMenuItem _miMuteMic;

        // Core layout shell
        private Panel _headerPanel;
        private Panel _tabBarPanel;
        private Panel _contentHost;
        private Panel _footerPanel;
        private Label _lblModel;
        private Button _btnAdminBadge;
        private Label _lblTemp;
        private Label _lblLoad;
        private Label _lblFan1;
        private Label _lblFan2;
        private Label _lblBattTop;
        private Label _lblStatus;
        private Button[] _tabButtons;
        private Panel[] _pages;
        private TableLayoutPanel[] _pageRoots;
        private int _activeTab = 0;

        // Tab 0: Thermal & Fans
        private Dictionary<BiosThermalMode, Button> _thermalButtons = new Dictionary<BiosThermalMode, Button>();
        private Dictionary<FanControlMode, Button> _fanModeButtons = new Dictionary<FanControlMode, Button>();
        private TrackBar _trkFan1;
        private TrackBar _trkFan2;
        private Label _lblFan1Val;
        private Label _lblFan2Val;
        private FanCurveControl _curveCtrl;
        private Panel _curveCard;
        private NumericUpDown _numHyst;
        private NumericUpDown _numFan2Offset;
        private CheckBox _chkCpuMax;
        private CheckBox _chkAutoPowerMode;

        // Tab 1: Display
        private ComboBox _cmbMonitors;
        private string _selectedDisplayName;
        private FlowLayoutPanel _pnlRefreshRates;
        private List<Button> _refreshButtons = new List<Button>();
        private ComboBox _cmbColorProfiles;
        private Button _btnHdr;
        private TrackBar _trkBrightness;
        private Label _lblBrightnessVal;

        // Tab 2: Battery & BIOS
        private Label _lblBattBig;
        private Label _lblBattSub;
        private Label _lblBattHealth;
        private Label _lblAdaptiveStatus;
        private ComboBox _cmbAdaptiveBatt;
        private ComboBox _cmbFanAlwaysOn;
        private ComboBox _cmbFnKeys;
        private ComboBox _cmbHyperThread;

        // Tab 3: Audio & Touchpad
        private Button _btnTouchpadToggle;
        private Label _lblTouchpadVendor;
        private Label _lblSpkName;
        private TrackBar _trkSpkVol;
        private Button _btnSpkMute;
        private Label _lblMicName;
        private TrackBar _trkMicVol;
        private Button _btnMicMute;
        private Button _btnAudioFx;

        // Tab 4: Keys & Pen
        private CheckBox _chkEnableHotkeys;
        private CheckBox _chkEnablePen;
        private Label _lblCapturedKey;
        private Button _btnCaptureKey;
        private Panel _bindingsCard;
        private ListBox _lstBindings;
        private ComboBox _cmbActionType;
        private TextBox _txtActionParam;

        // Tab 5: Tools & HP Bloat
        private CheckBox _chkStartupTask;
        private CheckBox _chkApplyStartup;
        private Panel _servicesCard;
        private ListView _lvServices;

        public TrayForm(bool startInTray)
        {
            _settings = AppSettings.Load();
            _monitor = new ThermalMonitor();
            _fanEngine = new FanCurveEngine();
            _hotkeyCtrl = new HotkeyPenController(_settings);
            _hotkeyCtrl.BindingTriggered += OnBindingTriggered;

            SuspendLayout();
            // We scale all layout metrics deterministically via ApplyDpiLayout(scale) so WinForms never double-scales on PerMonitorV2
            AutoScaleMode = AutoScaleMode.None;
            Text = "SpectreHelper";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.MakeFont(9f, FontStyle.Regular);
            ClientSize = new Size(DefaultLogicalW, DefaultLogicalH);
            ShowInTaskbar = !startInTray;

            Icon = Theme.LoadAppIcon();

            BuildHeader();
            BuildTabs();
            BuildTabThermal();
            BuildTabDisplay();
            BuildTabBatteryBios();
            BuildTabAudioTouchpad();
            BuildTabKeysPen();
            BuildTabTools();
            BuildFooter();
            BuildTrayIcon();

            // WinForms docks in reverse Z-order: Header (back) -> TabBar -> Footer -> Fill host (front)
            _tabBarPanel.BringToFront();
            _contentHost.BringToFront();

            ResumeLayout(false);

            _initializedLayout = true;
            _dpiScale = QueryCurrentDpiScale();
            ApplyDpiLayout(_dpiScale);
            SwitchTab(0);
            FitToScreen(true, true);
            LoadAllInitialStates();

            _hotkeyCtrl.Start();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            ResizeEnd += OnFormResizeEnd;

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = Math.Max(1000, _settings.FanPollSeconds * 1000);
            _pollTimer.Tick += delegate { PollAsync(); };
            _pollTimer.Start();

            if (_settings.ApplyOnStartup && HpBios.IsElevated())
            {
                ThreadPool.QueueUserWorkItem(delegate { ApplyStartupSettings(); });
            }

            if (startInTray)
            {
                Opacity = 0;
                Shown += delegate
                {
                    Hide();
                    Opacity = 1;
                };
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyDarkTitleBar(Handle);
            if (_initializedLayout)
            {
                float s = QueryCurrentDpiScale();
                if (Math.Abs(s - _dpiScale) > 0.02f)
                {
                    _dpiScale = s;
                    ApplyDpiLayout(_dpiScale);
                }
            }
        }

        // ================= DETERMINISTIC DPI & SCREEN ENGINE =================
        private float QueryCurrentDpiScale()
        {
            try
            {
                if (IsHandleCreated)
                {
                    uint d = GetDpiForWindow(Handle);
                    if (d >= 96 && d <= 480) return d / 96.0f;
                }
            }
            catch { }
            try
            {
                using (var g = CreateGraphics())
                {
                    if (g.DpiX >= 96f) return g.DpiX / 96.0f;
                }
            }
            catch { }
            return 1.0f;
        }

        private int S(int px96)
        {
            return (int)Math.Round(px96 * _dpiScale);
        }

        private Screen ResolveTargetScreen(bool preferCursor)
        {
            try
            {
                if (preferCursor)
                {
                    var sc = Screen.FromPoint(Cursor.Position);
                    if (sc != null) return sc;
                }
                if (IsHandleCreated)
                {
                    var sc = Screen.FromControl(this);
                    if (sc != null) return sc;
                }
            }
            catch { }
            return Screen.PrimaryScreen;
        }

        public void ApplyDpiLayout(float scale)
        {
            if (!_initializedLayout || IsDisposed) return;
            _dpiScale = Math.Max(1.0f, scale);

            SuspendLayout();
            try
            {
                // 1. Shell panels — locked exact heights so header never bloats!
                _headerPanel.Height = S(64);
                _headerPanel.Padding = new Padding(S(12), S(6), S(12), S(6));

                _tabBarPanel.Height = S(38);
                _tabBarPanel.Padding = new Padding(S(10), S(5), S(10), S(4));

                _footerPanel.Height = S(26);
                _footerPanel.Padding = new Padding(S(12), S(3), S(12), S(3));

                // 2. Pages padding
                if (_pages != null)
                {
                    var pagePad = new Padding(S(12), S(4), S(12), S(6));
                    for (int i = 0; i < _pages.Length; i++)
                    {
                        if (_pages[i] != null)
                        {
                            _pages[i].Padding = pagePad;
                            if (_pageRoots != null && _pageRoots[i] != null)
                                _pageRoots[i].Location = new Point(pagePad.Left, pagePad.Top);
                        }
                    }
                }

                // 3. Cards uniform padding & margin
                var cardPad = new Padding(S(11), S(8), S(11), S(8));
                var flowMargin = new Padding(0, 0, 0, S(6));
                var fillMargin = new Padding(0, 0, 0, S(4));
                for (int i = 0; i < _flowCards.Count; i++)
                {
                    _flowCards[i].Padding = cardPad;
                    _flowCards[i].Margin = flowMargin;
                }
                for (int i = 0; i < _fillCards.Count; i++)
                {
                    _fillCards[i].Padding = cardPad;
                    _fillCards[i].Margin = fillMargin;
                }

                // 4. Buttons uniform crisp proportions
                int btnMinH = S(28);
                var btnMargin = new Padding(S(2), S(2), S(2), S(2));
                for (int i = 0; i < _fillButtons.Count; i++)
                {
                    _fillButtons[i].MinimumSize = new Size(0, btnMinH);
                    _fillButtons[i].Margin = btnMargin;
                    _fillButtons[i].Padding = new Padding(S(4), 0, S(4), 0);
                }
                var flatPad = new Padding(S(9), S(2), S(9), S(2));
                int flatMinH = S(26);
                for (int i = 0; i < _flatButtons.Count; i++)
                {
                    _flatButtons[i].Padding = flatPad;
                    _flatButtons[i].MinimumSize = new Size(0, flatMinH);
                }

                // 5. TrackBars uniform compact height
                int trkH = S(24);
                for (int i = 0; i < _trackBars.Count; i++)
                    _trackBars[i].Height = trkH;

                // 6. Growing cards & input controls
                if (_curveCtrl != null) _curveCtrl.MinimumSize = new Size(S(240), S(142));
                if (_curveCard != null) _curveCard.MinimumSize = new Size(0, S(214));
                if (_bindingsCard != null) _bindingsCard.MinimumSize = new Size(0, S(290));
                if (_lstBindings != null) _lstBindings.MinimumSize = new Size(0, S(120));
                if (_servicesCard != null) _servicesCard.MinimumSize = new Size(0, S(250));
                if (_lvServices != null) _lvServices.MinimumSize = new Size(0, S(140));

                int cmbW = S(146);
                if (_cmbAdaptiveBatt != null) _cmbAdaptiveBatt.Width = cmbW;
                if (_cmbFanAlwaysOn != null) _cmbFanAlwaysOn.Width = cmbW;
                if (_cmbFnKeys != null) _cmbFnKeys.Width = cmbW;
                if (_cmbHyperThread != null) _cmbHyperThread.Width = cmbW;

                int numW = S(54);
                if (_numHyst != null) _numHyst.Width = numW;
                if (_numFan2Offset != null) _numFan2Offset.Width = numW;

                // 7. Minimum form size safely clamped to current monitor
                var wa = ResolveTargetScreen(false).WorkingArea;
                int margin = S(12);
                int maxW = Math.Max(360, wa.Width - margin * 2);
                int maxH = Math.Max(340, wa.Height - margin * 2);
                MinimumSize = new Size(Math.Min(S(540), maxW), Math.Min(S(460), maxH));
            }
            finally
            {
                ResumeLayout(true);
            }

            SyncAllPageRoots();
            ResizeServiceColumns();
        }

        private void SyncPageRoot(int idx)
        {
            if (_pages == null || _pageRoots == null || idx < 0 || idx >= _pages.Length) return;
            var page = _pages[idx];
            var root = _pageRoots[idx];
            if (page == null || root == null) return;

            int w = Math.Max(220, page.ClientSize.Width - page.Padding.Horizontal);
            int h = Math.Max(100, page.ClientSize.Height - page.Padding.Vertical);

            var newMin = new Size(w, h);
            var newMax = new Size(w, 0);
            if (root.MinimumSize != newMin || root.MaximumSize != newMax || root.Width != w)
            {
                root.SuspendLayout();
                root.MinimumSize = newMin;
                root.MaximumSize = newMax;
                root.Width = w;
                root.ResumeLayout(true);
            }
        }

        private void SyncAllPageRoots()
        {
            if (_pages == null) return;
            for (int i = 0; i < _pages.Length; i++)
                SyncPageRoot(i);
        }

        private void FitToScreen(bool anchorBottomRight, bool preferCursor)
        {
            if (!_initializedLayout || WindowState == FormWindowState.Maximized || WindowState == FormWindowState.Minimized)
                return;

            var scr = ResolveTargetScreen(preferCursor);
            var wa = scr.WorkingArea;
            int margin = S(12);
            int maxW = Math.Max(360, wa.Width - margin * 2);
            int maxH = Math.Max(340, wa.Height - margin * 2);

            int minW = Math.Min(S(540), maxW);
            int minH = Math.Min(S(460), maxH);
            MinimumSize = new Size(minW, minH);

            int logicalW = _settings.WindowWidth >= 500 ? _settings.WindowWidth : DefaultLogicalW;
            int logicalH = _settings.WindowHeight >= 440 ? _settings.WindowHeight : DefaultLogicalH;

            int capW = Math.Min(maxW, (int)Math.Round(wa.Width * 0.94));
            int capH = Math.Min(maxH, (int)Math.Round(wa.Height * 0.94));

            int finalW = AppSettings.Clamp(S(logicalW), minW, Math.Max(minW, capW));
            int finalH = AppSettings.Clamp(S(logicalH), minH, Math.Max(minH, capH));

            if (Width != finalW || Height != finalH)
                Size = new Size(finalW, finalH);

            int x = anchorBottomRight ? (wa.Right - Width - margin) : Left;
            int y = anchorBottomRight ? (wa.Bottom - Height - margin) : Top;

            if (x + Width > wa.Right - margin) x = wa.Right - Width - margin;
            if (y + Height > wa.Bottom - margin) y = wa.Bottom - Height - margin;
            if (x < wa.Left + margin) x = wa.Left + margin;
            if (y < wa.Top + margin) y = wa.Top + margin;

            Location = new Point(x, y);
            SyncAllPageRoots();
        }

        private void EnsureInsideCurrentScreen()
        {
            if (!_initializedLayout || WindowState != FormWindowState.Normal) return;
            var wa = ResolveTargetScreen(false).WorkingArea;
            int margin = S(8);
            int maxW = Math.Max(360, wa.Width - margin * 2);
            int maxH = Math.Max(340, wa.Height - margin * 2);

            int w = Math.Min(Width, maxW);
            int h = Math.Min(Height, maxH);
            if (w != Width || h != Height) Size = new Size(w, h);

            int x = Left;
            int y = Top;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        private void OnFormResizeEnd(object sender, EventArgs e)
        {
            if (!_initializedLayout || WindowState != FormWindowState.Normal) return;
            EnsureInsideCurrentScreen();
            _settings.WindowWidth = (int)Math.Round(Width / _dpiScale);
            _settings.WindowHeight = (int)Math.Round(Height / _dpiScale);
            _settings.Save();
            SyncAllPageRoots();
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((MethodInvoker)delegate
            {
                ApplyDpiLayout(QueryCurrentDpiScale());
                EnsureInsideCurrentScreen();
                if (_activeTab == 1) RefreshDisplayPage();
            });
        }

        private const int WM_DPICHANGED = 0x02E0;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED && _initializedLayout && IsHandleCreated)
            {
                int newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                RECT suggested = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                base.WndProc(ref m);

                float newScale = newDpi >= 96 ? (newDpi / 96.0f) : 1.0f;
                ApplyDpiLayout(newScale);

                // Honor Windows' suggested monitor rect so dragging across DPI boundaries is completely seamless
                int sw = Math.Max(MinimumSize.Width, suggested.Right - suggested.Left);
                int sh = Math.Max(MinimumSize.Height, suggested.Bottom - suggested.Top);
                SetBounds(suggested.Left, suggested.Top, sw, sh);

                SyncAllPageRoots();
                if (_activeTab == 1) RefreshDisplayControlsForSelectedMonitor();
                Invalidate(true);
                return;
            }
            base.WndProc(ref m);
        }

        // ================= REGISTERED CONTROL FACTORIES =================
        private Panel RegFlowCard()
        {
            var c = Theme.MakeFlowCard();
            _flowCards.Add(c);
            return c;
        }

        private Panel RegFillCard(int minH)
        {
            var c = Theme.MakeFillCard(minH);
            _fillCards.Add(c);
            return c;
        }

        private Button RegFillBtn(string text, Color back, float fontSize, FontStyle style)
        {
            var b = Theme.MakeFillButton(text, back, fontSize, style);
            _fillButtons.Add(b);
            return b;
        }

        private Button RegFlatBtn(string text, Color back, float fontSize, FontStyle style)
        {
            var b = Theme.MakeFlatButton(text, back, fontSize, style);
            _flatButtons.Add(b);
            return b;
        }

        private TrackBar RegTrackBar(int min, int max, int val)
        {
            var t = new TrackBar
            {
                Minimum = min,
                Maximum = max,
                Value = AppSettings.Clamp(val, min, max),
                AutoSize = false,
                Height = 24,
                TickStyle = TickStyle.None,
                BackColor = Theme.Card
            };
            _trackBars.Add(t);
            return t;
        }

        private static TableLayoutPanel MakeRowTable(int cols, float[] percents)
        {
            var t = new TableLayoutPanel();
            t.ColumnCount = cols;
            t.RowCount = 1;
            t.Dock = DockStyle.Fill;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.BackColor = Color.Transparent;
            t.Margin = new Padding(0, 1, 0, 1);
            t.Padding = new Padding(0);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for (int i = 0; i < cols; i++)
            {
                if (percents != null && i < percents.Length && percents[i] > 0f)
                    t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, percents[i]));
                else
                    t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            }
            return t;
        }

        private static TableLayoutPanel MakeCardBody(Panel card, string title, Control rightControl)
        {
            var body = new TableLayoutPanel();
            body.ColumnCount = 1;
            body.RowCount = 0;
            body.Dock = DockStyle.Fill;
            body.AutoSize = true;
            body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            body.BackColor = Color.Transparent;
            body.Margin = new Padding(0);
            body.Padding = new Padding(0);
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            card.Controls.Add(body);

            if (rightControl == null)
            {
                var lbl = Theme.MakeAutoLabel(title, 8.8f, FontStyle.Bold, Theme.Text);
                lbl.Margin = new Padding(0, 0, 0, 4);
                AddAutoRow(body, lbl);
            }
            else
            {
                var hdr = MakeRowTable(2, new float[] { 100f, 0f });
                hdr.Margin = new Padding(0, 0, 0, 4);
                var lbl = Theme.MakeAutoLabel(title, 8.8f, FontStyle.Bold, Theme.Text);
                lbl.Dock = DockStyle.Fill;
                lbl.TextAlign = ContentAlignment.MiddleLeft;
                rightControl.Margin = new Padding(6, 0, 0, 0);
                hdr.Controls.Add(lbl, 0, 0);
                hdr.Controls.Add(rightControl, 1, 0);
                AddAutoRow(body, hdr);
            }
            return body;
        }

        private static void AddAutoRow(TableLayoutPanel tbl, Control c)
        {
            int r = tbl.RowCount++;
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.Controls.Add(c, 0, r);
        }

        private static void AddPercentRow(TableLayoutPanel tbl, Control c, float pct)
        {
            int r = tbl.RowCount++;
            tbl.RowStyles.Add(new RowStyle(SizeType.Percent, pct));
            tbl.Controls.Add(c, 0, r);
        }

        private static void AddFillerSpacer(TableLayoutPanel tbl)
        {
            var sp = new Panel { Dock = DockStyle.Fill, Height = 1, BackColor = Color.Transparent, Margin = new Padding(0) };
            AddPercentRow(tbl, sp, 100f);
        }

        private static CheckBox MakeWrapCheckBox(string text, Color color, FontStyle style)
        {
            var cb = new CheckBox();
            cb.Text = text;
            cb.UseMnemonic = false;
            cb.ForeColor = color;
            cb.Font = Theme.MakeFont(8.2f, style);
            cb.AutoSize = true;
            cb.Dock = DockStyle.Fill;
            cb.Margin = new Padding(2, 2, 2, 1);
            return cb;
        }

        private static TableLayoutPanel MakeSliderRow(string label, TrackBar trk, Label valLabel)
        {
            var row = MakeRowTable(3, new float[] { 0f, 100f, 0f });
            var lbl = Theme.MakeAutoLabel(label, 8.4f, FontStyle.Regular, Theme.Muted);
            lbl.Anchor = AnchorStyles.Left;
            lbl.Margin = new Padding(0, 0, 8, 0);

            trk.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            trk.Margin = new Padding(2, 1, 6, 1);

            valLabel.Anchor = AnchorStyles.Right;
            valLabel.Margin = new Padding(4, 0, 0, 0);
            valLabel.TextAlign = ContentAlignment.MiddleRight;

            row.Controls.Add(lbl, 0, 0);
            row.Controls.Add(trk, 1, 0);
            row.Controls.Add(valLabel, 2, 0);
            return row;
        }

        // ================= SHELL: COMPACT HEADER, TABS, FOOTER =================
        private void BuildHeader()
        {
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = 64;
            _headerPanel.BackColor = Theme.Card;
            _headerPanel.Padding = new Padding(12, 6, 12, 6);
            _headerPanel.Resize += delegate { _headerPanel.Invalidate(); };
            _headerPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, _headerPanel.Height - 1, _headerPanel.Width, _headerPanel.Height - 1);
            };
            Controls.Add(_headerPanel);

            // Fixed 2-row compact header (56% top titlebar, 44% live telemetry bar) — ZERO wasted vertical void!
            var stack = new TableLayoutPanel();
            stack.ColumnCount = 1;
            stack.RowCount = 2;
            stack.Dock = DockStyle.Fill;
            stack.BackColor = Color.Transparent;
            stack.Margin = new Padding(0);
            stack.Padding = new Padding(0);
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
            _headerPanel.Controls.Add(stack);

            var r0 = MakeRowTable(3, new float[] { 0f, 100f, 0f });
            r0.Margin = new Padding(0);
            var lblTitle = Theme.MakeAutoLabel("SpectreHelper", 12f, FontStyle.Bold, Theme.Text);
            lblTitle.Anchor = AnchorStyles.Left;
            lblTitle.Margin = new Padding(0, 0, 10, 0);

            _lblModel = new Label
            {
                Text = HpBios.GetModelName(),
                UseMnemonic = false,
                Font = Theme.MakeFont(8.4f, FontStyle.Regular),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 1, 8, 0)
            };

            bool admin = HpBios.IsElevated();
            _btnAdminBadge = RegFlatBtn(admin ? "Admin Active" : "Elevate (Admin)",
                admin ? Color.FromArgb(24, 92, 54) : Color.FromArgb(145, 96, 16), 8.2f, FontStyle.Bold);
            _btnAdminBadge.Anchor = AnchorStyles.Right;
            _btnAdminBadge.Margin = new Padding(4, 0, 0, 0);
            _btnAdminBadge.Click += delegate
            {
                if (!HpBios.IsElevated()) RestartElevated();
                else SetStatus("Running with full Administrator BIOS WMI access.", Theme.Good);
            };

            r0.Controls.Add(lblTitle, 0, 0);
            r0.Controls.Add(_lblModel, 1, 0);
            r0.Controls.Add(_btnAdminBadge, 2, 0);
            stack.Controls.Add(r0, 0, 0);

            var r1 = MakeRowTable(5, new float[] { 18f, 16f, 24f, 24f, 18f });
            r1.Margin = new Padding(0);
            _lblTemp = MakeStripLabel("CPU --°C", 8.8f, FontStyle.Bold, Theme.Accent);
            _lblLoad = MakeStripLabel("Load --%", 8.4f, FontStyle.Regular, Theme.Text);
            _lblFan1 = MakeStripLabel("Fan 1: --", 8.4f, FontStyle.Regular, Theme.Text);
            _lblFan2 = MakeStripLabel("Fan 2: --", 8.4f, FontStyle.Regular, Theme.Text);
            _lblBattTop = MakeStripLabel("Batt --%", 8.4f, FontStyle.Regular, Theme.Good);
            r1.Controls.Add(_lblTemp, 0, 0);
            r1.Controls.Add(_lblLoad, 1, 0);
            r1.Controls.Add(_lblFan1, 2, 0);
            r1.Controls.Add(_lblFan2, 3, 0);
            r1.Controls.Add(_lblBattTop, 4, 0);
            stack.Controls.Add(r1, 0, 1);
        }

        private static Label MakeStripLabel(string text, float size, FontStyle style, Color color)
        {
            return new Label
            {
                Text = text,
                UseMnemonic = false,
                Font = Theme.MakeFont(size, style),
                ForeColor = color,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 4, 0)
            };
        }

        private void BuildTabs()
        {
            string[] names = new string[] { "Thermal", "Display", "Battery", "Audio/Pad", "Keys/Pen", "HP Bloat" };
            _tabButtons = new Button[names.Length];
            _pages = new Panel[names.Length];
            _pageRoots = new TableLayoutPanel[names.Length];

            _tabBarPanel = new Panel();
            _tabBarPanel.Dock = DockStyle.Top;
            _tabBarPanel.Height = 38;
            _tabBarPanel.Padding = new Padding(10, 5, 10, 4);
            _tabBarPanel.BackColor = Theme.Bg;

            var tabTbl = new TableLayoutPanel();
            tabTbl.Dock = DockStyle.Fill;
            tabTbl.ColumnCount = names.Length;
            tabTbl.RowCount = 1;
            tabTbl.BackColor = Theme.Bg;
            tabTbl.Margin = new Padding(0);
            tabTbl.Padding = new Padding(0);
            tabTbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                tabTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / names.Length));
                var b = RegFillBtn(names[i], Theme.CardAlt, 8.4f, FontStyle.Bold);
                b.Click += delegate { SwitchTab(idx); };
                tabTbl.Controls.Add(b, i, 0);
                _tabButtons[i] = b;
            }
            _tabBarPanel.Controls.Add(tabTbl);
            Controls.Add(_tabBarPanel);

            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(_contentHost);

            for (int i = 0; i < names.Length; i++)
            {
                int pageIdx = i;
                var page = new Panel();
                page.Dock = DockStyle.Fill;
                page.BackColor = Theme.Bg;
                page.Padding = new Padding(12, 4, 12, 6);
                page.AutoScroll = true;
                page.Visible = false;

                var root = new TableLayoutPanel();
                root.ColumnCount = 1;
                root.RowCount = 0;
                root.Location = new Point(page.Padding.Left, page.Padding.Top);
                root.AutoSize = true;
                root.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                root.BackColor = Theme.Bg;
                root.Margin = new Padding(0);
                root.Padding = new Padding(0);
                root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

                page.Controls.Add(root);
                page.SizeChanged += delegate { SyncPageRoot(pageIdx); };
                _contentHost.Controls.Add(page);
                _pages[i] = page;
                _pageRoots[i] = root;
            }
        }

        private void SwitchTab(int idx)
        {
            _activeTab = idx;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = (i == idx);
                Theme.StylePill(_tabButtons[i], i == idx);
            }
            SyncPageRoot(idx);
            if (idx == 1) RefreshDisplayPage();
            else if (idx == 2) RefreshBatteryBiosPage();
            else if (idx == 3) RefreshAudioTouchpadPage();
            else if (idx == 5) RefreshToolsPage();
        }

        // ================= TAB 0: THERMAL & FANS =================
        private void BuildTabThermal()
        {
            var root = _pageRoots[0];

            // Card 1: HP BIOS Thermal Modes (spacious 3x2 grid — NEVER clips "Performance"!)
            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "HP BIOS Thermal Mode", null);

            BiosThermalMode[] modes = new BiosThermalMode[]
            {
                BiosThermalMode.SmartSense, BiosThermalMode.Balanced, BiosThermalMode.Performance,
                BiosThermalMode.Cool, BiosThermalMode.Quiet, BiosThermalMode.PowerSaver
            };
            string[] modeLabels = new string[] { "Smart Sense", "Balanced", "Performance", "Cool", "Quiet", "Power Saver" };

            var modeGrid = new TableLayoutPanel();
            modeGrid.ColumnCount = 3;
            modeGrid.RowCount = 2;
            modeGrid.Dock = DockStyle.Fill;
            modeGrid.AutoSize = true;
            modeGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            modeGrid.BackColor = Color.Transparent;
            modeGrid.Margin = new Padding(0, 0, 0, 2);
            modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
            modeGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            modeGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            for (int i = 0; i < modes.Length; i++)
            {
                BiosThermalMode m = modes[i];
                var btn = RegFillBtn(modeLabels[i], Theme.CardAlt, 8.4f, FontStyle.Regular);
                btn.Click += delegate { SelectThermalMode(m); };
                modeGrid.Controls.Add(btn, i % 3, i / 3);
                _thermalButtons[m] = btn;
            }
            AddAutoRow(b1, modeGrid);

            _chkAutoPowerMode = MakeWrapCheckBox("Auto-switch on power change: AC → Performance  |  Battery → Smart Sense", Theme.Accent, FontStyle.Bold);
            _chkAutoPowerMode.Checked = _settings.AutoSwitchThermalOnPower;
            _chkAutoPowerMode.CheckedChanged += delegate
            {
                if (_uiSyncing) return;
                _settings.AutoSwitchThermalOnPower = _chkAutoPowerMode.Checked;
                _settings.Save();
                if (_settings.AutoSwitchThermalOnPower)
                    CheckAutoPowerThermal(true);
                else
                    SetStatus("Auto AC/Battery thermal switching disabled.", Theme.Muted);
            };
            AddAutoRow(b1, _chkAutoPowerMode);

            _chkCpuMax = MakeWrapCheckBox("Unlock Max CPU Performance (Aggressive Turbo + 100% Min AC state)", Theme.Muted, FontStyle.Regular);
            _chkCpuMax.Checked = _settings.CpuMaxPerformance;
            _chkCpuMax.CheckedChanged += delegate
            {
                if (_uiSyncing) return;
                _settings.CpuMaxPerformance = _chkCpuMax.Checked;
                _settings.Save();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    HpBios.ApplyCpuPerformance(_settings.CpuMaxPerformance);
                    SetStatus(_settings.CpuMaxPerformance ? "CPU Max Performance unlocked." : "CPU power policy restored to balanced.", Theme.Good);
                });
            };
            AddAutoRow(b1, _chkCpuMax);
            AddAutoRow(root, c1);

            // Card 2: Fan Control Mode
            var c2 = RegFlowCard();
            var btnDiag = RegFlatBtn("BIOS Diagnostics", Theme.CardAlt, 8.0f, FontStyle.Regular);
            btnDiag.Click += delegate { ShowBiosDiagnostics(); };
            var b2 = MakeCardBody(c2, "Fan Control Mode", btnDiag);

            FanControlMode[] fModes = new FanControlMode[]
            {
                FanControlMode.BiosAuto, FanControlMode.SmartCurve, FanControlMode.ManualLinked, FanControlMode.ManualSeparate
            };
            string[] fLabels = new string[] { "BIOS Auto", "Smart Curve", "Manual Linked", "Manual Split" };
            var fRow = MakeRowTable(4, new float[] { 25f, 25f, 25f, 25f });
            for (int i = 0; i < fModes.Length; i++)
            {
                FanControlMode fm = fModes[i];
                var btn = RegFillBtn(fLabels[i], Theme.CardAlt, 8.2f, FontStyle.Bold);
                btn.Click += delegate { SelectFanMode(fm); };
                fRow.Controls.Add(btn, i, 0);
                _fanModeButtons[fm] = btn;
            }
            AddAutoRow(b2, fRow);

            _trkFan1 = RegTrackBar(0, 51, _settings.ManualFan1);
            _lblFan1Val = Theme.MakeAutoLabel(LevelLabel(_settings.ManualFan1), 8.4f, FontStyle.Bold, Theme.Text);
            _trkFan1.ValueChanged += delegate
            {
                _lblFan1Val.Text = LevelLabel(_trkFan1.Value);
                if (_uiSyncing) return;
                _settings.ManualFan1 = _trkFan1.Value;
                if (_settings.FanMode == FanControlMode.ManualLinked)
                {
                    _uiSyncing = true;
                    _trkFan2.Value = _trkFan1.Value;
                    _lblFan2Val.Text = LevelLabel(_trkFan2.Value);
                    _settings.ManualFan2 = _trkFan1.Value;
                    _uiSyncing = false;
                }
            };
            _trkFan1.MouseUp += delegate { ApplyManualSliders(); };
            AddAutoRow(b2, MakeSliderRow("Fan 1:", _trkFan1, _lblFan1Val));

            _trkFan2 = RegTrackBar(0, 51, _settings.ManualFan2);
            _lblFan2Val = Theme.MakeAutoLabel(LevelLabel(_settings.ManualFan2), 8.4f, FontStyle.Bold, Theme.Text);
            _trkFan2.ValueChanged += delegate
            {
                _lblFan2Val.Text = LevelLabel(_trkFan2.Value);
                if (_uiSyncing) return;
                _settings.ManualFan2 = _trkFan2.Value;
            };
            _trkFan2.MouseUp += delegate { ApplyManualSliders(); };
            AddAutoRow(b2, MakeSliderRow("Fan 2:", _trkFan2, _lblFan2Val));

            var preRow = MakeRowTable(4, new float[] { 25f, 25f, 25f, 25f });
            preRow.Margin = new Padding(0, 2, 0, 0);
            var btnQuiet = RegFillBtn("Quiet (L20)", Theme.CardAlt, 8.0f, FontStyle.Regular);
            var btnMed = RegFillBtn("Balanced (L32)", Theme.CardAlt, 8.0f, FontStyle.Regular);
            var btnHigh = RegFillBtn("High (L42)", Theme.CardAlt, 8.0f, FontStyle.Regular);
            var btnMax = RegFillBtn("MAX (100%)", Color.FromArgb(140, 42, 34), 8.0f, FontStyle.Bold);
            btnQuiet.Click += delegate { SetManualPreset(20); };
            btnMed.Click += delegate { SetManualPreset(32); };
            btnHigh.Click += delegate { SetManualPreset(42); };
            btnMax.Click += delegate { SetManualPreset(51); };
            preRow.Controls.Add(btnQuiet, 0, 0);
            preRow.Controls.Add(btnMed, 1, 0);
            preRow.Controls.Add(btnHigh, 2, 0);
            preRow.Controls.Add(btnMax, 3, 0);
            AddAutoRow(b2, preRow);
            AddAutoRow(root, c2);

            // Card 3: Smart Auto Fan Curve Editor (fills remaining vertical space cleanly)
            _curveCard = RegFillCard(214);
            var b3 = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 0,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            b3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _curveCard.Controls.Add(b3);

            var lblCurve = Theme.MakeAutoLabel("Smart Auto Fan Curve (drag points to customize • smooth hysteresis)", 8.8f, FontStyle.Bold, Theme.Text);
            lblCurve.Margin = new Padding(0, 0, 0, 4);
            AddAutoRow(b3, lblCurve);

            _curveCtrl = new FanCurveControl { Dock = DockStyle.Fill, MinimumSize = new Size(240, 142), Margin = new Padding(0, 0, 0, 4) };
            _curveCtrl.SetCurve(_settings.Curve);
            _curveCtrl.CurveChanged += delegate
            {
                _settings.Save();
                if (_settings.FanMode == FanControlMode.SmartCurve)
                    ThreadPool.QueueUserWorkItem(delegate { _fanEngine.TickSmartCurve(_settings, _lastTempC, true); });
                SetStatus("Smart Auto fan curve updated and saved.", Theme.Good);
            };
            AddPercentRow(b3, _curveCtrl, 100f);

            var flowCurve = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            var lblHyst = Theme.MakeAutoLabel("Hysteresis (°C):", 8.2f, FontStyle.Regular, Theme.Muted);
            lblHyst.Margin = new Padding(0, 4, 4, 2);
            _numHyst = new NumericUpDown { Minimum = 1, Maximum = 10, Value = _settings.FanHysteresisC, Width = 54, BackColor = Theme.CardAlt, ForeColor = Theme.Text, Margin = new Padding(0, 1, 12, 1) };
            _numHyst.ValueChanged += delegate { _settings.FanHysteresisC = (int)_numHyst.Value; _settings.Save(); };

            var lblOff = Theme.MakeAutoLabel("Fan 2 Offset:", 8.2f, FontStyle.Regular, Theme.Muted);
            lblOff.Margin = new Padding(0, 4, 4, 2);
            _numFan2Offset = new NumericUpDown { Minimum = -15, Maximum = 15, Value = _settings.Fan2Offset, Width = 54, BackColor = Theme.CardAlt, ForeColor = Theme.Text, Margin = new Padding(0, 1, 12, 1) };
            _numFan2Offset.ValueChanged += delegate { _settings.Fan2Offset = (int)_numFan2Offset.Value; _settings.Save(); };

            var btnResetCurve = RegFlatBtn("Reset Default Curve", Theme.CardAlt, 8.2f, FontStyle.Regular);
            btnResetCurve.Margin = new Padding(0, 0, 0, 0);
            btnResetCurve.Click += delegate
            {
                _settings.Curve = AppSettings.DefaultCurve();
                _curveCtrl.SetCurve(_settings.Curve);
                _settings.Save();
                SetStatus("Smart Auto curve reset to defaults.", Theme.Good);
            };
            flowCurve.Controls.AddRange(new Control[] { lblHyst, _numHyst, lblOff, _numFan2Offset, btnResetCurve });
            AddAutoRow(b3, flowCurve);

            AddPercentRow(root, _curveCard, 100f);
            SyncThermalButtons();
        }

        private static string LevelLabel(int lv)
        {
            if (lv >= 51) return "MAX (100%)";
            if (lv == 0) return "Floor (0%)";
            return string.Format("L{0} ({1}%)", lv, (int)Math.Round(lv * 100.0 / 51.0));
        }

        private void SyncThermalButtons()
        {
            foreach (var kv in _thermalButtons)
                Theme.StylePill(kv.Value, kv.Key == _settings.ThermalMode);
            foreach (var kv in _fanModeButtons)
                Theme.StylePill(kv.Value, kv.Key == _settings.FanMode);

            bool manual = (_settings.FanMode == FanControlMode.ManualLinked || _settings.FanMode == FanControlMode.ManualSeparate);
            _trkFan1.Enabled = manual;
            _trkFan2.Enabled = (_settings.FanMode == FanControlMode.ManualSeparate);
        }

        private void SelectThermalMode(BiosThermalMode m)
        {
            _settings.ThermalMode = m;
            _settings.Save();
            SyncThermalButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = HpBios.SetThermalMode(m);
                if (r.Success)
                    SetStatus("BIOS Thermal Mode set to " + m + ".", Theme.Good);
                else
                    SetStatus("Thermal mode " + m + " failed: " + (!string.IsNullOrEmpty(r.Error) ? r.Error : "RC=" + r.ReturnCode), Theme.Warn);
            });
        }

        private void SelectFanMode(FanControlMode fm)
        {
            _settings.FanMode = fm;
            _settings.Save();
            SyncThermalButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg = _fanEngine.ApplyModeNow(_settings, _lastTempC);
                SetStatus(msg, msg.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Warn : Theme.Good);
            });
        }

        private void ApplyManualSliders()
        {
            if (_settings.FanMode != FanControlMode.ManualLinked && _settings.FanMode != FanControlMode.ManualSeparate)
                _settings.FanMode = FanControlMode.ManualLinked;
            _settings.Save();
            SyncThermalButtons();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg = _fanEngine.ApplyModeNow(_settings, _lastTempC);
                SetStatus(msg, msg.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Warn : Theme.Good);
            });
        }

        private void SetManualPreset(int lv)
        {
            _uiSyncing = true;
            _trkFan1.Value = lv;
            _trkFan2.Value = lv;
            _lblFan1Val.Text = LevelLabel(lv);
            _lblFan2Val.Text = LevelLabel(lv);
            _settings.ManualFan1 = lv;
            _settings.ManualFan2 = lv;
            _settings.FanMode = FanControlMode.ManualLinked;
            _uiSyncing = false;
            ApplyManualSliders();
        }

        private void ShowBiosDiagnostics()
        {
            string report = HpBios.RunDiagnostics();
            bool anyOk;
            string autoRep = HpBios.IsElevated()
                ? ("\r\n--- Live RestoreBiosAuto Test ---\r\n" + HpBios.RestoreBiosAuto(_settings.ThermalMode, out anyOk))
                : "\r\n(Click 'Elevate (Admin)' at top-right to run live BIOS WMI queries.)";

            using (var dlg = new Form())
            {
                dlg.Text = "HP BIOS WMI Diagnostics";
                dlg.Size = new Size(S(560), S(400));
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Theme.Bg;
                dlg.ForeColor = Theme.Text;
                dlg.HandleCreated += delegate { Theme.ApplyDarkTitleBar(dlg.Handle); };

                var tb = new TextBox
                {
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Dock = DockStyle.Fill,
                    BackColor = Theme.Card,
                    ForeColor = Theme.Text,
                    Font = new Font("Consolas", 9f),
                    Text = report + autoRep
                };
                dlg.Controls.Add(tb);
                dlg.ShowDialog(this);
            }
        }

        // ================= TAB 1: DISPLAY =================
        private void BuildTabDisplay()
        {
            var root = _pageRoots[1];

            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "Active Monitor & Refresh Rate (defaults to internal laptop OLED)", null);

            var monRow = MakeRowTable(2, new float[] { 100f, 0f });
            _cmbMonitors = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Font = Theme.MakeFont(8.8f, FontStyle.Regular),
                Margin = new Padding(0, 2, 6, 2)
            };
            _cmbMonitors.SelectedIndexChanged += delegate
            {
                if (_uiSyncing) return;
                var m = _cmbMonitors.SelectedItem as DisplayMonitorInfo;
                if (m != null)
                {
                    _selectedDisplayName = m.DeviceName;
                    RefreshDisplayControlsForSelectedMonitor();
                }
            };
            var btnRescanMon = RegFlatBtn("Rescan", Theme.CardAlt, 8.5f, FontStyle.Regular);
            btnRescanMon.Margin = new Padding(2, 1, 0, 1);
            btnRescanMon.Click += delegate { RefreshDisplayPage(); };
            monRow.Controls.Add(_cmbMonitors, 0, 0);
            monRow.Controls.Add(btnRescanMon, 1, 0);
            AddAutoRow(b1, monRow);

            _pnlRefreshRates = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 6, 0, 0),
                Padding = new Padding(0)
            };
            AddAutoRow(b1, _pnlRefreshRates);
            AddAutoRow(root, c1);

            var c2 = RegFlowCard();
            var b2 = MakeCardBody(c2, "Color Profile (replaces HP Display Control / Portrait Displays)", null);

            var colRow = MakeRowTable(2, new float[] { 100f, 0f });
            _cmbColorProfiles = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Font = Theme.MakeFont(9f, FontStyle.Regular),
                Margin = new Padding(0, 2, 6, 2)
            };
            var btnApplyColor = RegFlatBtn("Apply Profile", Theme.Accent, 8.6f, FontStyle.Bold);
            btnApplyColor.Margin = new Padding(2, 1, 0, 1);
            btnApplyColor.Click += delegate
            {
                var item = _cmbColorProfiles.SelectedItem as ColorProfileItem;
                if (item == null) return;
                string msg;
                bool ok = DisplayController.ApplyColorProfile(_selectedDisplayName, item.FileName, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
            };
            colRow.Controls.Add(_cmbColorProfiles, 0, 0);
            colRow.Controls.Add(btnApplyColor, 1, 0);
            AddAutoRow(b2, colRow);

            string[] quickNames = new string[] { "Native", "Web(sRGB)", "Photos and Videos (P3-D65)", "Low Blue Light" };
            string[] quickLabels = new string[] { "Native OLED", "sRGB (Web)", "Display P3", "Low Blue Light" };
            var qRow = MakeRowTable(4, new float[] { 25f, 25f, 25f, 25f });
            qRow.Margin = new Padding(0, 6, 0, 0);
            for (int i = 0; i < quickNames.Length; i++)
            {
                string qTarget = quickNames[i];
                var qb = RegFillBtn(quickLabels[i], Theme.CardAlt, 8.2f, FontStyle.Regular);
                qb.Click += delegate
                {
                    for (int k = 0; k < _cmbColorProfiles.Items.Count; k++)
                    {
                        var it = _cmbColorProfiles.Items[k] as ColorProfileItem;
                        if (it != null && it.DisplayName.Equals(qTarget, StringComparison.OrdinalIgnoreCase))
                        {
                            _cmbColorProfiles.SelectedIndex = k;
                            string msg;
                            bool ok = DisplayController.ApplyColorProfile(_selectedDisplayName, it.FileName, out msg);
                            SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                            return;
                        }
                    }
                    SetStatus("Profile '" + qTarget + "' not installed.", Theme.Warn);
                };
                qRow.Controls.Add(qb, i, 0);
            }
            AddAutoRow(b2, qRow);
            AddAutoRow(root, c2);

            var c3 = RegFlowCard();
            var b3 = MakeCardBody(c3, "HDR & Internal Panel Brightness", null);

            _btnHdr = RegFlatBtn("HDR: Checking...", Theme.CardAlt, 8.6f, FontStyle.Bold);
            _btnHdr.Margin = new Padding(0, 2, 0, 8);
            _btnHdr.Click += delegate
            {
                bool sup, en;
                if (DisplayController.GetHdrState(_selectedDisplayName, out sup, out en) && sup)
                {
                    string msg;
                    bool ok = DisplayController.SetHdrState(_selectedDisplayName, !en, out msg);
                    SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                    RefreshDisplayControlsForSelectedMonitor();
                }
                else
                {
                    SetStatus("HDR not reported as supported on selected monitor.", Theme.Warn);
                }
            };
            AddAutoRow(b3, _btnHdr);

            _trkBrightness = RegTrackBar(0, 100, 50);
            _lblBrightnessVal = Theme.MakeAutoLabel("50%", 8.6f, FontStyle.Bold, Theme.Text);
            _trkBrightness.ValueChanged += delegate
            {
                _lblBrightnessVal.Text = _trkBrightness.Value + "%";
                if (!_uiSyncing) DisplayController.SetBrightness(_trkBrightness.Value);
            };
            AddAutoRow(b3, MakeSliderRow("Internal Brightness:", _trkBrightness, _lblBrightnessVal));
            AddAutoRow(root, c3);
            AddFillerSpacer(root);
        }

        private void RefreshDisplayPage()
        {
            _uiSyncing = true;
            try
            {
                var mons = DisplayController.GetActiveMonitors();
                _cmbMonitors.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < mons.Count; i++)
                {
                    _cmbMonitors.Items.Add(mons[i]);
                    if (!string.IsNullOrEmpty(_selectedDisplayName) && mons[i].DeviceName.Equals(_selectedDisplayName, StringComparison.OrdinalIgnoreCase))
                        selIdx = i;
                }
                if (_cmbMonitors.Items.Count > 0)
                {
                    _cmbMonitors.SelectedIndex = selIdx;
                    var picked = _cmbMonitors.SelectedItem as DisplayMonitorInfo;
                    _selectedDisplayName = picked != null ? picked.DeviceName : DisplayController.GetPreferredDisplayName();
                }
                else
                {
                    _selectedDisplayName = DisplayController.GetPreferredDisplayName();
                }
            }
            finally { _uiSyncing = false; }

            RefreshDisplayControlsForSelectedMonitor();
        }

        private void RefreshDisplayControlsForSelectedMonitor()
        {
            _uiSyncing = true;
            try
            {
                string disp = string.IsNullOrEmpty(_selectedDisplayName) ? DisplayController.GetPreferredDisplayName() : _selectedDisplayName;

                _pnlRefreshRates.SuspendLayout();
                _pnlRefreshRates.Controls.Clear();
                _refreshButtons.Clear();
                int curHz = DisplayController.GetCurrentRefreshRate(disp);
                var rates = DisplayController.GetSupportedRefreshRates(disp);
                if (rates.Count == 0) rates.Add(curHz);

                foreach (int hz in rates)
                {
                    int targetHz = hz;
                    var b = Theme.MakeFlatButton(targetHz + " Hz", Theme.CardAlt, 8.4f, FontStyle.Bold);
                    b.MinimumSize = new Size(S(64), S(28));
                    b.Padding = new Padding(S(8), S(2), S(8), S(2));
                    b.Margin = new Padding(0, S(2), S(6), S(4));
                    Theme.StylePill(b, targetHz == curHz);
                    b.Click += delegate
                    {
                        string msg;
                        bool ok = DisplayController.SetRefreshRate(disp, targetHz, out msg);
                        SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                        RefreshDisplayPage();
                    };
                    _pnlRefreshRates.Controls.Add(b);
                    _refreshButtons.Add(b);
                }
                _pnlRefreshRates.ResumeLayout(true);

                if (_cmbColorProfiles.Items.Count == 0)
                {
                    foreach (var prof in DisplayController.GetColorProfiles())
                        _cmbColorProfiles.Items.Add(prof);
                }
                string active = DisplayController.GetCurrentColorProfile(disp);
                for (int i = 0; i < _cmbColorProfiles.Items.Count; i++)
                {
                    var it = _cmbColorProfiles.Items[i] as ColorProfileItem;
                    if (it != null && it.FileName.Equals(active, StringComparison.OrdinalIgnoreCase))
                    {
                        _cmbColorProfiles.SelectedIndex = i;
                        break;
                    }
                }

                bool sup, en;
                if (DisplayController.GetHdrState(disp, out sup, out en))
                {
                    _btnHdr.Text = sup ? (en ? "HDR: ON (Click to disable)" : "HDR: OFF (Click to enable)") : "HDR: Not Supported";
                    Theme.StylePill(_btnHdr, sup && en);
                }

                int br = DisplayController.GetBrightness();
                if (br >= 0 && br <= 100)
                {
                    _trkBrightness.Value = br;
                    _lblBrightnessVal.Text = br + "%";
                }
            }
            finally { _uiSyncing = false; }
        }

        // ================= TAB 2: BATTERY & BIOS =================
        private void BuildTabBatteryBios()
        {
            var root = _pageRoots[2];

            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "Battery Telemetry & Health", null);

            var topRow = MakeRowTable(2, new float[] { 0f, 100f });
            _lblBattBig = Theme.MakeAutoLabel("--%", 20f, FontStyle.Bold, Theme.Good);
            _lblBattBig.Margin = new Padding(0, 0, 14, 0);
            _lblBattSub = Theme.MakeAutoLabel("Power status...", 9f, FontStyle.Regular, Theme.Text);
            _lblBattSub.Dock = DockStyle.Fill;
            _lblBattSub.TextAlign = ContentAlignment.MiddleLeft;
            topRow.Controls.Add(_lblBattBig, 0, 0);
            topRow.Controls.Add(_lblBattSub, 1, 0);
            AddAutoRow(b1, topRow);

            _lblBattHealth = Theme.MakeAutoLabel("Design / Full Capacity: run as Admin for detailed WMI metrics", 8.4f, FontStyle.Regular, Theme.Muted);
            _lblBattHealth.Dock = DockStyle.Fill;
            _lblBattHealth.Margin = new Padding(0, 6, 0, 2);
            AddAutoRow(b1, _lblBattHealth);

            _lblAdaptiveStatus = Theme.MakeAutoLabel("Adaptive Battery Extender Status: --", 8.4f, FontStyle.Regular, Theme.Accent);
            _lblAdaptiveStatus.Dock = DockStyle.Fill;
            AddAutoRow(b1, _lblAdaptiveStatus);
            AddAutoRow(root, c1);

            var c2 = RegFlowCard();
            var b2 = MakeCardBody(c2, "HP BIOS Hardware Toggles (root\\HP\\InstrumentedBIOS)", null);
            var sub = Theme.MakeAutoLabel("Changes are written directly to BIOS — no F10 reboot menu needed.", 8.1f, FontStyle.Regular, Theme.Muted);
            sub.Dock = DockStyle.Fill;
            sub.Margin = new Padding(0, 0, 0, 8);
            AddAutoRow(b2, sub);

            _cmbAdaptiveBatt = AddBiosRow(b2, "Adaptive Battery Extender", "Adaptive Battery Extender", new string[] { "Enable", "Disable" });
            _cmbFanAlwaysOn = AddBiosRow(b2, "Fan Always On (BIOS)", "Fan Always On", new string[] { "Enable", "Disable" });
            _cmbFnKeys = AddBiosRow(b2, "Action Keys (Hotkeys w/o Fn)", "Launch Hotkeys without Fn Keypress", new string[] { "Auto", "Enable", "Disable" });
            _cmbHyperThread = AddBiosRow(b2, "Intel Hyper-Threading", "Hyper-Threading", new string[] { "Enable", "Disable" });
            AddAutoRow(root, c2);
            AddFillerSpacer(root);
        }

        private ComboBox AddBiosRow(TableLayoutPanel parent, string label, string biosKey, string[] options)
        {
            var row = MakeRowTable(3, new float[] { 100f, 0f, 0f });
            row.Margin = new Padding(0, 4, 0, 4);

            var lbl = Theme.MakeAutoLabel(label, 8.6f, FontStyle.Regular, Theme.Text);
            lbl.Dock = DockStyle.Fill;
            lbl.TextAlign = ContentAlignment.MiddleLeft;

            var cmb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 146,
                Anchor = AnchorStyles.Right,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Margin = new Padding(6, 2, 6, 2)
            };
            cmb.Items.AddRange(options);

            var btn = RegFlatBtn("Save to BIOS", Theme.Accent, 8.4f, FontStyle.Bold);
            btn.Anchor = AnchorStyles.Right;
            btn.Margin = new Padding(2, 1, 0, 1);
            btn.Click += delegate
            {
                if (cmb.SelectedItem == null) return;
                string val = cmb.SelectedItem.ToString();
                string msg;
                bool ok = BatteryBiosController.SetHpBiosSetting(biosKey, val, "", out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                if (ok) RefreshBatteryBiosPage();
            };

            row.Controls.Add(lbl, 0, 0);
            row.Controls.Add(cmb, 1, 0);
            row.Controls.Add(btn, 2, 0);
            AddAutoRow(parent, row);
            return cmb;
        }

        private void RefreshBatteryBiosPage()
        {
            var b = BatteryBiosController.GetBatteryInfo();
            _lblBattBig.Text = b.ChargePercent + "%";
            _lblBattBig.ForeColor = b.ChargePercent <= 20 ? Theme.Danger : (b.IsCharging ? Theme.Accent : Theme.Good);
            string rate = Math.Abs(b.RateWatts) > 0.05
                ? string.Format("  •  {0:+0.0;-0.0} W  •  {1:0.00} V", b.RateWatts, b.VoltageV)
                : "";
            _lblBattSub.Text = (b.OnAcPower ? (b.IsCharging ? "Plugged in, charging" : "Plugged in (AC)") : "On Battery") + rate;

            if (b.HealthPercent > 0)
            {
                string cyc = b.CycleCount >= 0 ? ("  •  Cycles: " + b.CycleCount) : "";
                _lblBattHealth.Text = string.Format("Health: {0:0.0}%  ({1:N0} / {2:N0} mWh){3}", b.HealthPercent, b.FullChargedMwh, b.DesignCapacityMwh, cyc);
            }
            else
            {
                _lblBattHealth.Text = "Battery wear/cycles require Administrator rights (click Elevate above).";
            }

            var bios = BatteryBiosController.ReadHpBiosSettings(new string[]
            {
                "Adaptive Battery Extender",
                "Adaptive Battery Extender Status",
                "Fan Always On",
                "Launch Hotkeys without Fn Keypress",
                "Hyper-Threading"
            });

            SelectComboVal(_cmbAdaptiveBatt, bios, "Adaptive Battery Extender");
            SelectComboVal(_cmbFanAlwaysOn, bios, "Fan Always On");
            SelectComboVal(_cmbFnKeys, bios, "Launch Hotkeys without Fn Keypress");
            SelectComboVal(_cmbHyperThread, bios, "Hyper-Threading");

            BiosSettingItem stItem;
            if (bios.TryGetValue("Adaptive Battery Extender Status", out stItem))
                _lblAdaptiveStatus.Text = "Adaptive Battery Extender Status: " + stItem.CurrentValue;
        }

        private static void SelectComboVal(ComboBox cmb, Dictionary<string, BiosSettingItem> map, string key)
        {
            BiosSettingItem item;
            if (!map.TryGetValue(key, out item)) return;
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                if (cmb.Items[i].ToString().Equals(item.CurrentValue, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
        }

        // ================= TAB 3: AUDIO & TOUCHPAD =================
        private void BuildTabAudioTouchpad()
        {
            var root = _pageRoots[3];

            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "Haptic Touchpad Edge Gestures (Volume & Brightness Swipe)", null);

            _lblTouchpadVendor = Theme.MakeAutoLabel("Detecting ELAN / Synaptics driver...", 8.3f, FontStyle.Regular, Theme.Muted);
            _lblTouchpadVendor.Dock = DockStyle.Fill;
            _lblTouchpadVendor.Margin = new Padding(0, 0, 0, 6);
            AddAutoRow(b1, _lblTouchpadVendor);

            _btnTouchpadToggle = RegFlatBtn("Edge Gestures: --", Theme.CardAlt, 8.6f, FontStyle.Bold);
            _btnTouchpadToggle.Click += delegate
            {
                bool cur; string vendor, err;
                if (TouchpadController.TryGetEdgeGestures(out cur, out vendor, out err))
                {
                    string msg;
                    bool ok = TouchpadController.SetEdgeGestures(!cur, out msg);
                    SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                    RefreshAudioTouchpadPage();
                }
                else SetStatus(err, Theme.Warn);
            };
            AddAutoRow(b1, _btnTouchpadToggle);
            AddAutoRow(root, c1);

            var c2 = RegFlowCard();
            var b2 = MakeCardBody(c2, "Audio & Microphone Control (replaces myHP Audio Control)", null);

            _lblSpkName = Theme.MakeAutoLabel("Output: --", 8.4f, FontStyle.Regular, Theme.Muted);
            _lblSpkName.Dock = DockStyle.Fill;
            AddAutoRow(b2, _lblSpkName);

            var spkRow = MakeRowTable(2, new float[] { 100f, 0f });
            _trkSpkVol = RegTrackBar(0, 100, 50);
            _trkSpkVol.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _trkSpkVol.Margin = new Padding(0, 2, 8, 2);
            _trkSpkVol.ValueChanged += delegate { if (!_uiSyncing) AudioController.SetOutputVolume(_trkSpkVol.Value); };
            _btnSpkMute = RegFlatBtn("Mute", Theme.CardAlt, 8.4f, FontStyle.Bold);
            _btnSpkMute.Click += delegate
            {
                var st = AudioController.GetState();
                AudioController.SetOutputMute(!st.OutputMuted);
                RefreshAudioTouchpadPage();
            };
            spkRow.Controls.Add(_trkSpkVol, 0, 0);
            spkRow.Controls.Add(_btnSpkMute, 1, 0);
            AddAutoRow(b2, spkRow);

            _lblMicName = Theme.MakeAutoLabel("Input: --", 8.4f, FontStyle.Regular, Theme.Muted);
            _lblMicName.Dock = DockStyle.Fill;
            _lblMicName.Margin = new Padding(0, 8, 0, 2);
            AddAutoRow(b2, _lblMicName);

            var micRow = MakeRowTable(2, new float[] { 100f, 0f });
            _trkMicVol = RegTrackBar(0, 100, 50);
            _trkMicVol.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _trkMicVol.Margin = new Padding(0, 2, 8, 2);
            _trkMicVol.ValueChanged += delegate { if (!_uiSyncing) AudioController.SetInputVolume(_trkMicVol.Value); };
            _btnMicMute = RegFlatBtn("Mute Mic", Theme.CardAlt, 8.4f, FontStyle.Bold);
            _btnMicMute.Click += delegate
            {
                bool muted;
                AudioController.ToggleMicMute(out muted);
                SetStatus(muted ? "Microphone Muted" : "Microphone Unmuted", Theme.Good);
                RefreshAudioTouchpadPage();
            };
            micRow.Controls.Add(_trkMicVol, 0, 0);
            micRow.Controls.Add(_btnMicMute, 1, 0);
            AddAutoRow(b2, micRow);

            var audBtns = MakeRowTable(2, new float[] { 50f, 50f });
            audBtns.Margin = new Padding(0, 10, 0, 4);
            _btnAudioFx = RegFillBtn("Audio Enhancements (DTS/APO): ON", Theme.CardAlt, 8.3f, FontStyle.Regular);
            _btnAudioFx.Click += delegate
            {
                var st = AudioController.GetState();
                string msg;
                bool ok = AudioController.SetSysFxEnabled(!st.AudioEnhancementsEnabled, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshAudioTouchpadPage();
            };
            var btnDts = RegFillBtn("Open DTS Sound Unbound", Theme.AccentDark, 8.3f, FontStyle.Bold);
            btnDts.Click += delegate { AudioController.OpenDtsApp(); };
            audBtns.Controls.Add(_btnAudioFx, 0, 0);
            audBtns.Controls.Add(btnDts, 1, 0);
            AddAutoRow(b2, audBtns);

            var btnWinSound = RegFillBtn("Windows Sound & AI Noise Reduction (Studio Effects)", Theme.CardAlt, 8.3f, FontStyle.Regular);
            btnWinSound.Click += delegate { AudioController.OpenSoundSettings(); };
            AddAutoRow(b2, btnWinSound);
            AddAutoRow(root, c2);
            AddFillerSpacer(root);
        }

        private void RefreshAudioTouchpadPage()
        {
            _uiSyncing = true;
            try
            {
                bool tpOn; string vendor, err;
                if (TouchpadController.TryGetEdgeGestures(out tpOn, out vendor, out err))
                {
                    _lblTouchpadVendor.Text = "Detected: " + vendor + " (Direct Win32 IOCTL — zero myHP required)";
                    _btnTouchpadToggle.Text = tpOn ? "Edge Gestures: ON (Click to disable)" : "Edge Gestures: OFF (Click to enable)";
                    Theme.StylePill(_btnTouchpadToggle, tpOn);
                }
                else
                {
                    _lblTouchpadVendor.Text = err;
                    _btnTouchpadToggle.Text = "Edge Gestures: Unavailable";
                }

                var st = AudioController.GetState();
                _lblSpkName.Text = "Output: " + st.OutputDeviceName + " (" + st.OutputVolumePct + "%)";
                _trkSpkVol.Value = AppSettings.Clamp(st.OutputVolumePct, 0, 100);
                _btnSpkMute.Text = st.OutputMuted ? "Unmute" : "Mute";
                Theme.StylePill(_btnSpkMute, st.OutputMuted);

                _lblMicName.Text = "Input: " + st.InputDeviceName + " (" + st.InputVolumePct + "%)";
                _trkMicVol.Value = AppSettings.Clamp(st.InputVolumePct, 0, 100);
                _btnMicMute.Text = st.InputMuted ? "Mic MUTED" : "Mute Mic";
                Theme.StylePill(_btnMicMute, st.InputMuted);

                _btnAudioFx.Text = st.AudioEnhancementsEnabled ? "Audio Enhancements (DTS/APO): ON" : "Audio Enhancements (DTS/APO): OFF";
                Theme.StylePill(_btnAudioFx, st.AudioEnhancementsEnabled);
            }
            finally { _uiSyncing = false; }
        }

        // ================= TAB 4: KEYS & PEN =================
        private void BuildTabKeysPen()
        {
            var root = _pageRoots[4];

            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "HP Programmable Key & ELAN MPP 2.0 Pen Button Remapper", null);

            var chkFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 4)
            };
            _chkEnableHotkeys = new CheckBox { Text = "Enable HP Key Hook", UseMnemonic = false, Checked = _settings.EnableHotkeys, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 2, 14, 2) };
            _chkEnableHotkeys.CheckedChanged += delegate { _settings.EnableHotkeys = _chkEnableHotkeys.Checked; _settings.Save(); };
            _chkEnablePen = new CheckBox { Text = "Enable Pen Top Button Hook (Win+F20/F19/F18)", UseMnemonic = false, Checked = _settings.EnablePenHooks, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            _chkEnablePen.CheckedChanged += delegate { _settings.EnablePenHooks = _chkEnablePen.Checked; _settings.Save(); };
            chkFlow.Controls.Add(_chkEnableHotkeys);
            chkFlow.Controls.Add(_chkEnablePen);
            AddAutoRow(b1, chkFlow);

            var capRow = MakeRowTable(2, new float[] { 100f, 0f });
            _lblCapturedKey = Theme.MakeAutoLabel(FormatHpKeyLabel(), 8.3f, FontStyle.Regular, Theme.Accent);
            _lblCapturedKey.Dock = DockStyle.Fill;
            _lblCapturedKey.TextAlign = ContentAlignment.MiddleLeft;
            _btnCaptureKey = RegFlatBtn("Capture HP Key", Theme.Accent, 8.4f, FontStyle.Bold);
            _btnCaptureKey.Click += delegate
            {
                _btnCaptureKey.Text = "Press HP Key now...";
                _hotkeyCtrl.BeginCaptureKey(delegate(int vk, int sc)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _settings.ProgrammableKeyVk = vk;
                        _settings.ProgrammableKeyScan = sc;
                        for (int i = 0; i < _settings.Bindings.Count; i++)
                        {
                            if (_settings.Bindings[i].Id.StartsWith("pk_"))
                            {
                                _settings.Bindings[i].VirtualKey = vk;
                                _settings.Bindings[i].ScanCode = sc;
                            }
                        }
                        _settings.Save();
                        _lblCapturedKey.Text = FormatHpKeyLabel();
                        _btnCaptureKey.Text = "Capture HP Key";
                        RefreshBindingsList();
                        SetStatus("Captured HP Key: " + FormatHpKeyLabel(), Theme.Good);
                    });
                });
            };
            capRow.Controls.Add(_lblCapturedKey, 0, 0);
            capRow.Controls.Add(_btnCaptureKey, 1, 0);
            AddAutoRow(b1, capRow);
            AddAutoRow(root, c1);

            _bindingsCard = RegFillCard(290);
            var b2 = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 0,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            b2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _bindingsCard.Controls.Add(b2);

            var lblB = Theme.MakeAutoLabel("Trigger Bindings (select one to edit)", 8.8f, FontStyle.Bold, Theme.Text);
            lblB.Margin = new Padding(0, 0, 0, 4);
            AddAutoRow(b2, lblB);

            _lstBindings = new ListBox
            {
                Dock = DockStyle.Fill,
                MinimumSize = new Size(0, 120),
                IntegralHeight = false,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.MakeFont(8.6f, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 6)
            };
            _lstBindings.SelectedIndexChanged += delegate { LoadSelectedBinding(); };
            AddPercentRow(b2, _lstBindings, 100f);

            var typeRow = MakeRowTable(2, new float[] { 0f, 100f });
            var lblType = Theme.MakeAutoLabel("Action Type:", 8.4f, FontStyle.Regular, Theme.Muted);
            lblType.Anchor = AnchorStyles.Left;
            lblType.Margin = new Padding(0, 4, 8, 2);
            _cmbActionType = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Margin = new Padding(0, 2, 0, 2)
            };
            foreach (BindingActionType t in Enum.GetValues(typeof(BindingActionType)))
                _cmbActionType.Items.Add(t);
            typeRow.Controls.Add(lblType, 0, 0);
            typeRow.Controls.Add(_cmbActionType, 1, 0);
            AddAutoRow(b2, typeRow);

            var paramRow = MakeRowTable(2, new float[] { 0f, 100f });
            var lblParam = Theme.MakeAutoLabel("App / Keys / Text:", 8.4f, FontStyle.Regular, Theme.Muted);
            lblParam.Anchor = AnchorStyles.Left;
            lblParam.Margin = new Padding(0, 4, 8, 2);
            _txtActionParam = new TextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 2, 0, 2)
            };
            paramRow.Controls.Add(lblParam, 0, 0);
            paramRow.Controls.Add(_txtActionParam, 1, 0);
            AddAutoRow(b2, paramRow);

            var lblHint = Theme.MakeAutoLabel("KeySequence examples: ^c (Ctrl+C), %{TAB} (Alt+Tab), +{F10}, ^+s (Ctrl+Shift+S)", 7.8f, FontStyle.Regular, Theme.Muted);
            lblHint.Dock = DockStyle.Fill;
            lblHint.Margin = new Padding(0, 3, 0, 5);
            AddAutoRow(b2, lblHint);

            var actBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            var btnSaveBind = RegFlatBtn("Save Binding", Theme.Accent, 8.6f, FontStyle.Bold);
            btnSaveBind.Margin = new Padding(0, 0, 8, 0);
            btnSaveBind.Click += delegate
            {
                int idx = _lstBindings.SelectedIndex;
                if (idx < 0 || idx >= _settings.Bindings.Count) return;
                if (_cmbActionType.SelectedItem == null) return;
                _settings.Bindings[idx].ActionType = (BindingActionType)_cmbActionType.SelectedItem;
                _settings.Bindings[idx].ActionParam = _txtActionParam.Text;
                _settings.Save();
                RefreshBindingsList();
                _lstBindings.SelectedIndex = idx;
                SetStatus("Saved binding for " + _settings.Bindings[idx].DisplayName, Theme.Good);
            };
            var btnBrowse = RegFlatBtn("Browse App...", Theme.CardAlt, 8.6f, FontStyle.Regular);
            btnBrowse.Click += delegate
            {
                using (var ofd = new OpenFileDialog { Filter = "Programs|*.exe;*.lnk;*.bat|All Files|*.*" })
                {
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _cmbActionType.SelectedItem = BindingActionType.LaunchApp;
                        _txtActionParam.Text = ofd.FileName;
                    }
                }
            };
            actBtns.Controls.Add(btnSaveBind);
            actBtns.Controls.Add(btnBrowse);
            AddAutoRow(b2, actBtns);

            AddPercentRow(root, _bindingsCard, 100f);
            RefreshBindingsList();
            if (_lstBindings.Items.Count > 0) _lstBindings.SelectedIndex = 0;
        }

        private string FormatHpKeyLabel()
        {
            return string.Format("Current HP Key: {0} (VK=0x{1:X2}, SC=0x{2:X2})",
                ((Keys)_settings.ProgrammableKeyVk), _settings.ProgrammableKeyVk, _settings.ProgrammableKeyScan);
        }

        private void RefreshBindingsList()
        {
            int sel = _lstBindings.SelectedIndex;
            _lstBindings.Items.Clear();
            foreach (var b in _settings.Bindings)
            {
                string param = string.IsNullOrEmpty(b.ActionParam) ? "" : (" (" + b.ActionParam + ")");
                _lstBindings.Items.Add(string.Format("{0,-24} [{1}]  →  {2}{3}", b.DisplayName, b.HotkeyLabel(), b.ActionType, param));
            }
            if (sel >= 0 && sel < _lstBindings.Items.Count) _lstBindings.SelectedIndex = sel;
        }

        private void LoadSelectedBinding()
        {
            int idx = _lstBindings.SelectedIndex;
            if (idx < 0 || idx >= _settings.Bindings.Count) return;
            var b = _settings.Bindings[idx];
            _cmbActionType.SelectedItem = b.ActionType;
            _txtActionParam.Text = b.ActionParam ?? "";
        }

        private void OnBindingTriggered(ActionBinding b)
        {
            if (b.ActionType == BindingActionType.LaunchApp || b.ActionType == BindingActionType.KeySequence || b.ActionType == BindingActionType.TypeText)
            {
                HotkeyPenController.ExecuteExternalAction(b);
                return;
            }

            BeginInvoke((MethodInvoker)delegate
            {
                if (b.ActionType == BindingActionType.OpenSpectreHelper)
                {
                    TogglePopupWindow();
                }
                else if (b.ActionType == BindingActionType.CycleThermalMode)
                {
                    BiosThermalMode[] cycle = new BiosThermalMode[] { BiosThermalMode.SmartSense, BiosThermalMode.Balanced, BiosThermalMode.Performance, BiosThermalMode.Quiet };
                    int next = 0;
                    for (int i = 0; i < cycle.Length; i++)
                        if (cycle[i] == _settings.ThermalMode) { next = (i + 1) % cycle.Length; break; }
                    SelectThermalMode(cycle[next]);
                }
                else if (b.ActionType == BindingActionType.ToggleAutoMaxFan)
                {
                    if (_settings.FanMode == FanControlMode.ManualLinked && _settings.ManualFan1 >= 51)
                        SelectFanMode(FanControlMode.BiosAuto);
                    else
                        SetManualPreset(51);
                }
                else if (b.ActionType == BindingActionType.ToggleRefreshRate)
                {
                    string disp = DisplayController.GetPreferredDisplayName();
                    var rates = DisplayController.GetSupportedRefreshRates(disp);
                    int cur = DisplayController.GetCurrentRefreshRate(disp);
                    if (rates.Count >= 2)
                    {
                        int highHz = rates[rates.Count - 1];
                        int lowHz = rates.Contains(60) ? 60 : rates[0];
                        int nextHz = (cur == highHz) ? lowHz : highHz;
                        string msg;
                        DisplayController.SetRefreshRate(disp, nextHz, out msg);
                        SetStatus(msg, Theme.Good);
                    }
                }
                else if (b.ActionType == BindingActionType.ToggleMicMute)
                {
                    bool muted;
                    AudioController.ToggleMicMute(out muted);
                    SetStatus(muted ? "Microphone Muted" : "Microphone Unmuted", Theme.Good);
                }
            });
        }

        // ================= TAB 5: TOOLS & HP BLOAT =================
        private void BuildTabTools()
        {
            var root = _pageRoots[5];

            var c1 = RegFlowCard();
            var b1 = MakeCardBody(c1, "Startup & Persistence", null);

            _chkStartupTask = MakeWrapCheckBox("Run SpectreHelper at Windows logon as Admin (Silent — zero UAC prompts!)", Theme.Text, FontStyle.Regular);
            _chkStartupTask.CheckedChanged += delegate
            {
                if (_uiSyncing) return;
                string msg;
                bool ok = BloatManager.SetStartupTask(_chkStartupTask.Checked, Application.ExecutablePath, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                if (!ok)
                {
                    _uiSyncing = true;
                    _chkStartupTask.Checked = !_chkStartupTask.Checked;
                    _uiSyncing = false;
                }
            };
            AddAutoRow(b1, _chkStartupTask);

            _chkApplyStartup = MakeWrapCheckBox("Re-apply thermal mode, fan mode & CPU policy automatically on boot and wake", Theme.Muted, FontStyle.Regular);
            _chkApplyStartup.Checked = _settings.ApplyOnStartup;
            _chkApplyStartup.CheckedChanged += delegate { _settings.ApplyOnStartup = _chkApplyStartup.Checked; _settings.Save(); };
            AddAutoRow(b1, _chkApplyStartup);
            AddAutoRow(root, c1);

            _servicesCard = RegFillCard(250);
            var b2 = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 0,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            b2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _servicesCard.Controls.Add(b2);

            var lblS = Theme.MakeAutoLabel("HP Background Services Manager (Reversible Bloat Killer)", 8.8f, FontStyle.Bold, Theme.Text);
            AddAutoRow(b2, lblS);
            var lblS2 = Theme.MakeAutoLabel("Disable heavy myHP / Portrait Displays / Telemetry services once SpectreHelper replaces them.", 8.0f, FontStyle.Regular, Theme.Muted);
            lblS2.Dock = DockStyle.Fill;
            lblS2.Margin = new Padding(0, 0, 0, 6);
            AddAutoRow(b2, lblS2);

            _lvServices = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                Dock = DockStyle.Fill,
                MinimumSize = new Size(0, 140),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 6)
            };
            _lvServices.Columns.Add("Service", 160);
            _lvServices.Columns.Add("Status", 78);
            _lvServices.Columns.Add("Startup", 84);
            _lvServices.Columns.Add("Description", 214);
            _lvServices.SizeChanged += delegate { ResizeServiceColumns(); };
            AddPercentRow(b2, _lvServices, 100f);

            var svcBtns = MakeRowTable(3, new float[] { 46f, 32f, 22f });
            var btnKillBloat = RegFillBtn("Stop & Disable HP Bloat", Color.FromArgb(148, 44, 36), 8.4f, FontStyle.Bold);
            btnKillBloat.Click += delegate
            {
                string msg;
                bool ok = BloatManager.SetAllHpServicesDisabled(true, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshToolsPage();
            };
            var btnRestore = RegFillBtn("Restore HP Services", Theme.CardAlt, 8.4f, FontStyle.Regular);
            btnRestore.Click += delegate
            {
                string msg;
                bool ok = BloatManager.SetAllHpServicesDisabled(false, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshToolsPage();
            };
            var btnRefreshSvc = RegFillBtn("Refresh", Theme.CardAlt, 8.4f, FontStyle.Regular);
            btnRefreshSvc.Click += delegate { RefreshToolsPage(); };

            svcBtns.Controls.Add(btnKillBloat, 0, 0);
            svcBtns.Controls.Add(btnRestore, 1, 0);
            svcBtns.Controls.Add(btnRefreshSvc, 2, 0);
            AddAutoRow(b2, svcBtns);

            AddPercentRow(root, _servicesCard, 100f);
        }

        private void ResizeServiceColumns()
        {
            if (_lvServices == null || _lvServices.Columns.Count < 4) return;
            int w = Math.Max(260, _lvServices.ClientSize.Width - 6);
            _lvServices.Columns[0].Width = (int)(w * 0.29);
            _lvServices.Columns[1].Width = (int)(w * 0.14);
            _lvServices.Columns[2].Width = (int)(w * 0.15);
            _lvServices.Columns[3].Width = w - _lvServices.Columns[0].Width - _lvServices.Columns[1].Width - _lvServices.Columns[2].Width;
        }

        private void RefreshToolsPage()
        {
            _uiSyncing = true;
            try
            {
                _chkStartupTask.Checked = BloatManager.IsStartupTaskInstalled();
            }
            finally { _uiSyncing = false; }

            _lvServices.Items.Clear();
            foreach (var s in BloatManager.GetHpServices())
            {
                var li = new ListViewItem(s.ServiceName);
                li.SubItems.Add(s.Status);
                li.SubItems.Add(s.StartMode);
                li.SubItems.Add(s.Description);
                li.ForeColor = s.Status.Equals("Running", StringComparison.OrdinalIgnoreCase) ? Theme.Warn : Theme.Good;
                _lvServices.Items.Add(li);
            }
            ResizeServiceColumns();
        }

        private void BuildFooter()
        {
            _footerPanel = new Panel();
            _footerPanel.Dock = DockStyle.Bottom;
            _footerPanel.Height = 26;
            _footerPanel.Padding = new Padding(12, 3, 12, 3);
            _footerPanel.BackColor = Theme.Card;
            _footerPanel.Resize += delegate { _footerPanel.Invalidate(); };
            _footerPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, _footerPanel.Width, 0);
            };
            _lblStatus = new Label
            {
                Text = "Ready.",
                UseMnemonic = false,
                Font = Theme.MakeFont(8.3f, FontStyle.Regular),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _footerPanel.Controls.Add(_lblStatus);
            Controls.Add(_footerPanel);
        }

        // ================= DARK DYNAMIC TRAY MENU =================
        private static ToolStripMenuItem MakeTrayItem(string text, EventHandler onClick)
        {
            var mi = new ToolStripMenuItem(text);
            mi.ForeColor = Theme.Text;
            mi.BackColor = Theme.MenuBg;
            if (onClick != null) mi.Click += onClick;
            return mi;
        }

        private void BuildTrayIcon()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new DarkMenuRenderer();
            _trayMenu.BackColor = Theme.MenuBg;
            _trayMenu.ForeColor = Theme.Text;
            _trayMenu.Font = Theme.MakeFont(9f, FontStyle.Regular);
            _trayMenu.ShowImageMargin = true;
            _trayMenu.ShowCheckMargin = false;
            _trayMenu.Opening += delegate { RefreshTrayMenuState(); };

            _miTrayHeader = MakeTrayItem("SpectreHelper", null);
            _miTrayHeader.Enabled = false;
            _miTrayHeader.Font = Theme.MakeFont(8.5f, FontStyle.Bold);
            _trayMenu.Items.Add(_miTrayHeader);
            _trayMenu.Items.Add(new ToolStripSeparator());

            var miOpen = MakeTrayItem("Open SpectreHelper", delegate { ShowPopupWindow(); });
            miOpen.Font = Theme.MakeFont(9f, FontStyle.Bold);
            _trayMenu.Items.Add(miOpen);
            _trayMenu.Items.Add(new ToolStripSeparator());

            var miThermal = MakeTrayItem("Thermal Mode", null);
            BiosThermalMode[] tModes = new BiosThermalMode[]
            {
                BiosThermalMode.SmartSense, BiosThermalMode.Balanced, BiosThermalMode.Performance,
                BiosThermalMode.Cool, BiosThermalMode.Quiet, BiosThermalMode.PowerSaver
            };
            string[] tLabels = new string[] { "Smart Sense", "Balanced", "Performance", "Cool", "Quiet", "Power Saver" };
            for (int i = 0; i < tModes.Length; i++)
            {
                BiosThermalMode tm = tModes[i];
                var item = MakeTrayItem(tLabels[i], delegate { SelectThermalMode(tm); });
                miThermal.DropDownItems.Add(item);
                _miThermalModes[tm] = item;
            }
            miThermal.DropDownItems.Add(new ToolStripSeparator());
            _miAutoPower = MakeTrayItem("Auto-Switch (AC → Perf / Batt → Smart)", delegate
            {
                _settings.AutoSwitchThermalOnPower = !_settings.AutoSwitchThermalOnPower;
                _settings.Save();
                _uiSyncing = true;
                if (_chkAutoPowerMode != null) _chkAutoPowerMode.Checked = _settings.AutoSwitchThermalOnPower;
                _uiSyncing = false;
                if (_settings.AutoSwitchThermalOnPower) CheckAutoPowerThermal(true);
                else SetStatus("Auto AC/Battery thermal switching disabled.", Theme.Muted);
            });
            miThermal.DropDownItems.Add(_miAutoPower);

            _miCpuMax = MakeTrayItem("Unlock Max CPU Performance", delegate
            {
                _settings.CpuMaxPerformance = !_settings.CpuMaxPerformance;
                _settings.Save();
                _uiSyncing = true;
                if (_chkCpuMax != null) _chkCpuMax.Checked = _settings.CpuMaxPerformance;
                _uiSyncing = false;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    HpBios.ApplyCpuPerformance(_settings.CpuMaxPerformance);
                    SetStatus(_settings.CpuMaxPerformance ? "CPU Max Performance unlocked." : "CPU power policy restored to balanced.", Theme.Good);
                });
            });
            miThermal.DropDownItems.Add(_miCpuMax);
            _trayMenu.Items.Add(miThermal);

            var miFan = MakeTrayItem("Fan Control", null);
            _miFanBiosAuto = MakeTrayItem("BIOS Auto (No Reboot)", delegate { SelectFanMode(FanControlMode.BiosAuto); });
            _miFanSmartCurve = MakeTrayItem("Smart Auto Curve", delegate { SelectFanMode(FanControlMode.SmartCurve); });
            _miFanQuiet = MakeTrayItem("Manual: Quiet (L20)", delegate { SetManualPreset(20); });
            _miFanBal = MakeTrayItem("Manual: Balanced (L32)", delegate { SetManualPreset(32); });
            _miFanHigh = MakeTrayItem("Manual: High (L42)", delegate { SetManualPreset(42); });
            _miFanMax = MakeTrayItem("Manual: MAX (100%)", delegate { SetManualPreset(51); });
            miFan.DropDownItems.Add(_miFanBiosAuto);
            miFan.DropDownItems.Add(_miFanSmartCurve);
            miFan.DropDownItems.Add(new ToolStripSeparator());
            miFan.DropDownItems.Add(_miFanQuiet);
            miFan.DropDownItems.Add(_miFanBal);
            miFan.DropDownItems.Add(_miFanHigh);
            miFan.DropDownItems.Add(_miFanMax);
            _trayMenu.Items.Add(miFan);

            _miDisplayMenu = MakeTrayItem("Display (Internal OLED)", null);
            _trayMenu.Items.Add(_miDisplayMenu);

            var miQuick = MakeTrayItem("Quick Toggles", null);
            _miTouchpad = MakeTrayItem("Touchpad Edge Gestures", delegate
            {
                bool cur; string vendor, err;
                if (TouchpadController.TryGetEdgeGestures(out cur, out vendor, out err))
                {
                    string msg;
                    bool ok = TouchpadController.SetEdgeGestures(!cur, out msg);
                    SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                    if (_activeTab == 3) RefreshAudioTouchpadPage();
                }
            });
            _miMuteSpk = MakeTrayItem("Mute Speakers", delegate
            {
                var st = AudioController.GetState();
                AudioController.SetOutputMute(!st.OutputMuted);
                if (_activeTab == 3) RefreshAudioTouchpadPage();
            });
            _miMuteMic = MakeTrayItem("Mute Microphone", delegate
            {
                bool m;
                AudioController.ToggleMicMute(out m);
                SetStatus(m ? "Microphone Muted" : "Microphone Unmuted", Theme.Good);
                if (_activeTab == 3) RefreshAudioTouchpadPage();
            });
            miQuick.DropDownItems.Add(_miTouchpad);
            miQuick.DropDownItems.Add(new ToolStripSeparator());
            miQuick.DropDownItems.Add(_miMuteSpk);
            miQuick.DropDownItems.Add(_miMuteMic);
            _trayMenu.Items.Add(miQuick);

            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(MakeTrayItem("Reset Window Size", delegate
            {
                _settings.WindowWidth = 0;
                _settings.WindowHeight = 0;
                _settings.Save();
                WindowState = FormWindowState.Normal;
                ApplyDpiLayout(QueryCurrentDpiScale());
                FitToScreen(true, true);
                ShowPopupWindow();
            }));

            if (!HpBios.IsElevated())
            {
                var miElev = MakeTrayItem("Restart as Administrator", delegate { RestartElevated(); });
                miElev.ForeColor = Theme.Warn;
                _trayMenu.Items.Add(miElev);
            }

            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(MakeTrayItem("Quit SpectreHelper", delegate { QuitApp(); }));

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = Theme.CreateTrayIcon(HpBios.IsElevated());
            _trayIcon.Text = "SpectreHelper";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) TogglePopupWindow();
            };
        }

        private void RefreshTrayMenuState()
        {
            try
            {
                string tStr = double.IsNaN(_lastTempC) ? "--°C" : string.Format("{0:0}°C", _lastTempC);
                string fStr = (_lastFan1Rpm >= 0 && _lastFan2Rpm >= 0)
                    ? string.Format("{0}/{1} RPM", _lastFan1Rpm, _lastFan2Rpm)
                    : (HpBios.IsElevated() ? "-- RPM" : "Non-Admin");
                string pStr = _lastBattPct >= 0 ? string.Format("{0}% {1}", _lastBattPct, _lastOnAc ? "AC" : "Batt") : "";
                _miTrayHeader.Text = string.Format("SpectreHelper  •  {0}  •  {1}{2}", tStr, fStr, string.IsNullOrEmpty(pStr) ? "" : ("  •  " + pStr));

                foreach (var kv in _miThermalModes)
                    kv.Value.Checked = (kv.Key == _settings.ThermalMode);
                _miAutoPower.Checked = _settings.AutoSwitchThermalOnPower;
                _miCpuMax.Checked = _settings.CpuMaxPerformance;

                _miFanBiosAuto.Checked = (_settings.FanMode == FanControlMode.BiosAuto);
                _miFanSmartCurve.Checked = (_settings.FanMode == FanControlMode.SmartCurve);
                bool isManual = (_settings.FanMode == FanControlMode.ManualLinked || _settings.FanMode == FanControlMode.ManualSeparate);
                _miFanQuiet.Checked = isManual && _settings.ManualFan1 == 20;
                _miFanBal.Checked = isManual && _settings.ManualFan1 == 32;
                _miFanHigh.Checked = isManual && _settings.ManualFan1 == 42;
                _miFanMax.Checked = isManual && _settings.ManualFan1 >= 51;

                _miDisplayMenu.DropDownItems.Clear();
                string disp = DisplayController.GetPreferredDisplayName();
                int curHz = DisplayController.GetCurrentRefreshRate(disp);
                var rates = DisplayController.GetSupportedRefreshRates(disp);
                var miHzHdr = MakeTrayItem("Refresh Rate", null);
                miHzHdr.Enabled = false;
                _miDisplayMenu.DropDownItems.Add(miHzHdr);
                foreach (int hz in rates)
                {
                    int targetHz = hz;
                    var item = MakeTrayItem(targetHz + " Hz", delegate
                    {
                        string msg;
                        bool ok = DisplayController.SetRefreshRate(disp, targetHz, out msg);
                        SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                        if (_activeTab == 1) RefreshDisplayPage();
                    });
                    item.Checked = (targetHz == curHz);
                    _miDisplayMenu.DropDownItems.Add(item);
                }

                _miDisplayMenu.DropDownItems.Add(new ToolStripSeparator());
                var miColHdr = MakeTrayItem("Color Profile", null);
                miColHdr.Enabled = false;
                _miDisplayMenu.DropDownItems.Add(miColHdr);
                string activeProf = DisplayController.GetCurrentColorProfile(disp);
                var allProfs = DisplayController.GetColorProfiles();
                string[] quickTargets = new string[] { "Native", "Web(sRGB)", "Photos and Videos (P3-D65)", "Low Blue Light" };
                string[] quickLabels = new string[] { "Native OLED", "sRGB (Web)", "Display P3", "Low Blue Light" };
                for (int i = 0; i < quickTargets.Length; i++)
                {
                    string qName = quickTargets[i];
                    string qLbl = quickLabels[i];
                    ColorProfileItem found = null;
                    for (int k = 0; k < allProfs.Count; k++)
                    {
                        if (allProfs[k].DisplayName.Equals(qName, StringComparison.OrdinalIgnoreCase))
                        {
                            found = allProfs[k];
                            break;
                        }
                    }
                    if (found != null)
                    {
                        string fileToApply = found.FileName;
                        var ci = MakeTrayItem(qLbl, delegate
                        {
                            string msg;
                            bool ok = DisplayController.ApplyColorProfile(disp, fileToApply, out msg);
                            SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                            if (_activeTab == 1) RefreshDisplayPage();
                        });
                        ci.Checked = found.FileName.Equals(activeProf, StringComparison.OrdinalIgnoreCase);
                        _miDisplayMenu.DropDownItems.Add(ci);
                    }
                }

                bool hdrSup, hdrEn;
                if (DisplayController.GetHdrState(disp, out hdrSup, out hdrEn) && hdrSup)
                {
                    _miDisplayMenu.DropDownItems.Add(new ToolStripSeparator());
                    bool nextHdr = !hdrEn;
                    var miHdr = MakeTrayItem("HDR Enabled", delegate
                    {
                        string msg;
                        bool ok = DisplayController.SetHdrState(disp, nextHdr, out msg);
                        SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                        if (_activeTab == 1) RefreshDisplayPage();
                    });
                    miHdr.Checked = hdrEn;
                    _miDisplayMenu.DropDownItems.Add(miHdr);
                }

                bool tpOn; string vendor, err;
                if (TouchpadController.TryGetEdgeGestures(out tpOn, out vendor, out err))
                {
                    _miTouchpad.Enabled = true;
                    _miTouchpad.Checked = tpOn;
                }
                else _miTouchpad.Enabled = false;

                var aud = AudioController.GetState();
                _miMuteSpk.Checked = aud.OutputMuted;
                _miMuteMic.Checked = aud.InputMuted;
            }
            catch { }
        }

        // ================= POWER, TELEMETRY & LIFECYCLE =================
        private void LoadAllInitialStates()
        {
            bool onAc = (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online);
            _lastPowerState = onAc ? 1 : 0;

            if (_settings.AutoSwitchThermalOnPower)
            {
                BiosThermalMode target = onAc ? _settings.AcThermalMode : _settings.BatteryThermalMode;
                _settings.ThermalMode = target;
                SyncThermalButtons();
                if (HpBios.IsElevated())
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        var r = HpBios.SetThermalMode(target);
                        if (r.Success)
                            SetStatus((onAc ? "AC power" : "Battery power") + " → Thermal Mode set to " + target + ".", Theme.Good);
                    });
                }
            }
            else if (HpBios.IsElevated())
            {
                BiosThermalMode curMode; string err;
                if (HpBios.TryGetThermalMode(out curMode, out err))
                {
                    _settings.ThermalMode = curMode;
                    SyncThermalButtons();
                }
            }
            PollAsync();
        }

        private void CheckAutoPowerThermal(bool forceApply)
        {
            bool onAc = (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online);
            int curState = onAc ? 1 : 0;
            if (!_settings.AutoSwitchThermalOnPower)
            {
                _lastPowerState = curState;
                return;
            }
            if (!forceApply && _lastPowerState == curState) return;

            _lastPowerState = curState;
            BiosThermalMode target = onAc ? _settings.AcThermalMode : _settings.BatteryThermalMode;
            _settings.ThermalMode = target;
            _settings.Save();

            if (!IsDisposed && IsHandleCreated)
            {
                if (InvokeRequired)
                    BeginInvoke((MethodInvoker)delegate { SyncThermalButtons(); });
                else
                    SyncThermalButtons();
            }

            if (!HpBios.IsElevated())
            {
                SetStatus((onAc ? "AC connected" : "Unplugged") + " → " + target + " (Elevate to Admin to apply to BIOS).", Theme.Warn);
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = HpBios.SetThermalMode(target);
                string prefix = onAc ? "AC connected → " : "Unplugged (Battery) → ";
                if (r.Success)
                    SetStatus(prefix + "Thermal Mode switched to " + target + ".", Theme.Good);
                else
                    SetStatus(prefix + "Thermal switch failed: " + (!string.IsNullOrEmpty(r.Error) ? r.Error : "RC=" + r.ReturnCode), Theme.Warn);
            });
        }

        private void ApplyStartupSettings()
        {
            if (_settings.AutoSwitchThermalOnPower)
            {
                bool onAc = (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online);
                _lastPowerState = onAc ? 1 : 0;
                _settings.ThermalMode = onAc ? _settings.AcThermalMode : _settings.BatteryThermalMode;
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((MethodInvoker)delegate { SyncThermalButtons(); });
            }
            HpBios.SetThermalMode(_settings.ThermalMode);
            HpBios.ApplyCpuPerformance(_settings.CpuMaxPerformance);
            var snap = _monitor.Sample(false);
            _lastTempC = snap.AvgTempC;
            _fanEngine.ApplyModeNow(_settings, _lastTempC);
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.StatusChange)
            {
                CheckAutoPowerThermal(false);
            }
            else if (e.Mode == PowerModes.Resume && _settings.ApplyOnStartup && HpBios.IsElevated())
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(2500);
                    ApplyStartupSettings();
                    SetStatus("Re-applied thermal & fan settings after wake.", Theme.Good);
                });
            }
        }

        private void PollAsync()
        {
            if (_isPolling || IsDisposed) return;
            _isPolling = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool elevated = HpBios.IsElevated();
                    var snap = _monitor.Sample(elevated);
                    var batt = BatteryBiosController.GetBatteryInfo();
                    _lastTempC = !double.IsNaN(snap.AvgTempC) ? snap.AvgTempC : snap.TempC;
                    _lastFan1Rpm = snap.Fan1Rpm;
                    _lastFan2Rpm = snap.Fan2Rpm;
                    _lastBattPct = batt.ChargePercent;
                    _lastOnAc = batt.OnAcPower;

                    CheckAutoPowerThermal(false);

                    if (elevated && _settings.FanMode == FanControlMode.SmartCurve)
                    {
                        _fanEngine.TickSmartCurve(_settings, _lastTempC, false);
                    }

                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            string tStr = double.IsNaN(snap.TempC) ? "CPU --°C" : string.Format("CPU {0:0}°C", snap.TempC);
                            _lblTemp.Text = tStr;
                            _lblTemp.ForeColor = (!double.IsNaN(snap.TempC) && snap.TempC >= 85) ? Theme.Danger
                                : (!double.IsNaN(snap.TempC) && snap.TempC >= 72) ? Theme.Warn : Theme.Accent;

                            _lblLoad.Text = string.Format("Load {0:0}%", snap.CpuLoadPct);
                            _lblFan1.Text = snap.Fan1Rpm >= 0 ? string.Format("Fan 1: {0:N0} RPM", snap.Fan1Rpm) : "Fan 1: Admin req.";
                            _lblFan2.Text = snap.Fan2Rpm >= 0 ? string.Format("Fan 2: {0:N0} RPM", snap.Fan2Rpm) : "Fan 2: Admin req.";
                            _lblBattTop.Text = string.Format("Batt {0}%{1}", batt.ChargePercent, batt.OnAcPower ? " ⚡" : "");

                            _curveCtrl.SetCurrentTemp(_lastTempC);

                            string tip = string.Format("SpectreHelper | {0} | F1:{1} F2:{2}",
                                tStr, snap.Fan1Rpm >= 0 ? snap.Fan1Rpm.ToString() : "--", snap.Fan2Rpm >= 0 ? snap.Fan2Rpm.ToString() : "--");
                            if (tip.Length > 63) tip = tip.Substring(0, 63);
                            _trayIcon.Text = tip;
                        });
                    }
                }
                catch { }
                finally { _isPolling = false; }
            });
        }

        public void ShowPopupWindow()
        {
            ShowInTaskbar = true;
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            if (!Visible)
            {
                Show();
                ApplyDpiLayout(QueryCurrentDpiScale());
                FitToScreen(true, true);
            }
            else
            {
                ApplyDpiLayout(QueryCurrentDpiScale());
                EnsureInsideCurrentScreen();
            }
            Activate();
        }

        private void TogglePopupWindow()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                Hide();
                ShowInTaskbar = false;
            }
            else ShowPopupWindow();
        }

        private void RestartElevated()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, "--elevated");
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Program.ReleaseSingleInstanceMutex();
                QuitApp();
            }
            catch (Exception ex)
            {
                SetStatus("Elevation cancelled: " + ex.Message, Theme.Warn);
            }
        }

        private void SetStatus(string text, Color color)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(text, color); });
                return;
            }
            _lblStatus.Text = text;
            _lblStatus.ForeColor = color;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }
            Cleanup();
            base.OnFormClosing(e);
        }

        private void QuitApp()
        {
            _reallyExiting = true;
            Cleanup();
            Application.Exit();
        }

        private void Cleanup()
        {
            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try { if (_pollTimer != null) _pollTimer.Stop(); } catch { }
            try { if (_hotkeyCtrl != null) _hotkeyCtrl.Dispose(); } catch { }
            try { if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); } } catch { }
        }
    }
}
