using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using SpectreHelper.Native;

namespace SpectreHelper.UI
{
    public class TrayForm : Form
    {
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
        private int _lastPowerState = -1; // -1=unknown, 0=battery, 1=AC

        // Top telemetry & nav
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
        private int _activeTab = 0;

        // Tab 0: Thermal & Fans
        private Dictionary<BiosThermalMode, Button> _thermalButtons = new Dictionary<BiosThermalMode, Button>();
        private Dictionary<FanControlMode, Button> _fanModeButtons = new Dictionary<FanControlMode, Button>();
        private TrackBar _trkFan1;
        private TrackBar _trkFan2;
        private Label _lblFan1Val;
        private Label _lblFan2Val;
        private FanCurveControl _curveCtrl;
        private NumericUpDown _numHyst;
        private NumericUpDown _numFan2Offset;
        private CheckBox _chkCpuMax;
        private CheckBox _chkAutoPowerMode;

        // Tab 1: Display
        private ComboBox _cmbMonitors;
        private string _selectedDisplayName;
        private Panel _pnlRefreshRates;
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
        private ListBox _lstBindings;
        private ComboBox _cmbActionType;
        private TextBox _txtActionParam;

        // Tab 5: Tools & HP Bloat
        private CheckBox _chkStartupTask;
        private CheckBox _chkApplyStartup;
        private ListView _lvServices;

        public TrayForm(bool startInTray)
        {
            _settings = AppSettings.Load();
            _monitor = new ThermalMonitor();
            _fanEngine = new FanCurveEngine();
            _hotkeyCtrl = new HotkeyPenController(_settings);
            _hotkeyCtrl.BindingTriggered += OnBindingTriggered;

            Text = "SpectreHelper";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.MakeFont(9f, FontStyle.Regular);
            ClientSize = new Size(576, 684);
            ShowInTaskbar = !startInTray;

            Icon = Theme.CreateTrayIcon(HpBios.IsElevated());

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

            SwitchTab(0);
            AnchorBottomRight();
            LoadAllInitialStates();

            _hotkeyCtrl.Start();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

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

        private void AnchorBottomRight()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 14, wa.Bottom - Height - 14);
        }

        private void BuildHeader()
        {
            var top = new Panel { Location = new Point(0, 0), Size = new Size(576, 98), BackColor = Theme.Card };
            top.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1);
            };
            Controls.Add(top);

            var lblTitle = Theme.MakeLabel("SpectreHelper", 13f, FontStyle.Bold, Theme.Text, 14, 10);
            top.Controls.Add(lblTitle);

            _lblModel = Theme.MakeLabel(HpBios.GetModelName(), 8.5f, FontStyle.Regular, Theme.Muted, 144, 15);
            top.Controls.Add(_lblModel);

            bool admin = HpBios.IsElevated();
            _btnAdminBadge = Theme.MakeButton(admin ? "Admin Active" : "Elevate (Admin)", 444, 10, 118, 26, admin ? Color.FromArgb(24, 92, 54) : Color.FromArgb(145, 96, 16));
            _btnAdminBadge.Font = Theme.MakeFont(8.2f, FontStyle.Bold);
            _btnAdminBadge.Click += delegate
            {
                if (!HpBios.IsElevated()) RestartElevated();
                else SetStatus("Running with full Administrator BIOS WMI access.", Theme.Good);
            };
            top.Controls.Add(_btnAdminBadge);

            // Live telemetry strip
            _lblTemp = Theme.MakeLabel("CPU --°C", 9.5f, FontStyle.Bold, Theme.Accent, 14, 48);
            _lblLoad = Theme.MakeLabel("Load --%", 9f, FontStyle.Regular, Theme.Text, 112, 49);
            _lblFan1 = Theme.MakeLabel("Fan 1: -- RPM", 9f, FontStyle.Regular, Theme.Text, 200, 49);
            _lblFan2 = Theme.MakeLabel("Fan 2: -- RPM", 9f, FontStyle.Regular, Theme.Text, 326, 49);
            _lblBattTop = Theme.MakeLabel("Batt --%", 9f, FontStyle.Regular, Theme.Good, 456, 49);

            top.Controls.Add(_lblTemp);
            top.Controls.Add(_lblLoad);
            top.Controls.Add(_lblFan1);
            top.Controls.Add(_lblFan2);
            top.Controls.Add(_lblBattTop);

            var lblSub = Theme.MakeLabel("Lightweight myHP & Spectre Control replacement  •  Zero WebView2/Electron bloat", 7.8f, FontStyle.Regular, Theme.Muted, 14, 74);
            top.Controls.Add(lblSub);
        }

        private void BuildTabs()
        {
            string[] names = new string[] { "Thermal", "Display", "Battery", "Audio/Pad", "Keys/Pen", "HP Bloat" };
            _tabButtons = new Button[names.Length];
            _pages = new Panel[names.Length];

            int w = 90;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var b = Theme.MakeButton(names[i], 14 + i * (w + 2), 106, w, 28, Theme.CardAlt);
                b.Font = Theme.MakeFont(8.5f, FontStyle.Bold);
                b.Click += delegate { SwitchTab(idx); };
                Controls.Add(b);
                _tabButtons[i] = b;

                var page = new Panel();
                page.Location = new Point(12, 142);
                page.Size = new Size(552, 504);
                page.BackColor = Theme.Bg;
                page.Visible = false;
                Controls.Add(page);
                _pages[i] = page;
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
            if (idx == 1) RefreshDisplayPage();
            else if (idx == 2) RefreshBatteryBiosPage();
            else if (idx == 3) RefreshAudioTouchpadPage();
            else if (idx == 5) RefreshToolsPage();
        }

        // ================= TAB 0: THERMAL & FANS =================
        private void BuildTabThermal()
        {
            var p = _pages[0];

            // Card 1: HP BIOS Thermal Modes (Command 2 / 0x4C)
            var c1 = Theme.MakeCard(0, 0, 552, 110);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("HP BIOS Thermal Mode (replaces myHP System Control)", 8.8f, FontStyle.Bold, Theme.Text, 12, 8));

            BiosThermalMode[] modes = new BiosThermalMode[]
            {
                BiosThermalMode.SmartSense, BiosThermalMode.Balanced, BiosThermalMode.Performance,
                BiosThermalMode.Cool, BiosThermalMode.Quiet, BiosThermalMode.PowerSaver
            };
            string[] modeLabels = new string[] { "Smart Sense", "Balanced", "Performance", "Cool", "Quiet", "Power Saver" };
            for (int i = 0; i < modes.Length; i++)
            {
                BiosThermalMode m = modes[i];
                var b = Theme.MakeButton(modeLabels[i], 12 + i * 88, 32, 84, 28, Theme.CardAlt);
                b.Font = Theme.MakeFont(8f, FontStyle.Regular);
                b.Click += delegate { SelectThermalMode(m); };
                c1.Controls.Add(b);
                _thermalButtons[m] = b;
            }

            _chkAutoPowerMode = new CheckBox();
            _chkAutoPowerMode.Text = "Auto-switch on power change: AC → Performance  |  Battery → Smart Sense";
            _chkAutoPowerMode.ForeColor = Theme.Accent;
            _chkAutoPowerMode.Font = Theme.MakeFont(8f, FontStyle.Bold);
            _chkAutoPowerMode.AutoSize = true;
            _chkAutoPowerMode.Location = new Point(14, 65);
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
            c1.Controls.Add(_chkAutoPowerMode);

            _chkCpuMax = new CheckBox();
            _chkCpuMax.Text = "Unlock Max CPU Performance (Aggressive Turbo + 100% Min AC state)";
            _chkCpuMax.ForeColor = Theme.Muted;
            _chkCpuMax.Font = Theme.MakeFont(8f, FontStyle.Regular);
            _chkCpuMax.AutoSize = true;
            _chkCpuMax.Location = new Point(14, 86);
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
            c1.Controls.Add(_chkCpuMax);

            // Card 2: Fan Control Mode
            var c2 = Theme.MakeCard(0, 118, 552, 154);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("Fan Control Mode", 8.8f, FontStyle.Bold, Theme.Text, 12, 8));

            var btnDiag = Theme.MakeButton("BIOS Auto-Reset Diagnostics", 362, 6, 178, 24, Theme.CardAlt);
            btnDiag.Font = Theme.MakeFont(7.8f, FontStyle.Regular);
            btnDiag.Click += delegate { ShowBiosDiagnostics(); };
            c2.Controls.Add(btnDiag);

            FanControlMode[] fModes = new FanControlMode[]
            {
                FanControlMode.BiosAuto, FanControlMode.SmartCurve, FanControlMode.ManualLinked, FanControlMode.ManualSeparate
            };
            string[] fLabels = new string[] { "BIOS Auto (No Reboot)", "Smart Auto Curve", "Manual (Linked)", "Manual (Separate)" };
            for (int i = 0; i < fModes.Length; i++)
            {
                FanControlMode fm = fModes[i];
                var b = Theme.MakeButton(fLabels[i], 12 + i * 133, 32, 128, 28, Theme.CardAlt);
                b.Font = Theme.MakeFont(8f, FontStyle.Bold);
                b.Click += delegate { SelectFanMode(fm); };
                c2.Controls.Add(b);
                _fanModeButtons[fm] = b;
            }

            // Manual sliders
            c2.Controls.Add(Theme.MakeLabel("Fan 1:", 8.5f, FontStyle.Regular, Theme.Muted, 12, 72));
            _trkFan1 = new TrackBar { Minimum = 0, Maximum = 51, Value = _settings.ManualFan1, TickStyle = TickStyle.None, Location = new Point(64, 66), Size = new Size(374, 28), BackColor = Theme.Card };
            _lblFan1Val = Theme.MakeLabel(LevelLabel(_settings.ManualFan1), 8.5f, FontStyle.Bold, Theme.Text, 446, 72);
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
            c2.Controls.Add(_trkFan1);
            c2.Controls.Add(_lblFan1Val);

            c2.Controls.Add(Theme.MakeLabel("Fan 2:", 8.5f, FontStyle.Regular, Theme.Muted, 12, 104));
            _trkFan2 = new TrackBar { Minimum = 0, Maximum = 51, Value = _settings.ManualFan2, TickStyle = TickStyle.None, Location = new Point(64, 98), Size = new Size(374, 28), BackColor = Theme.Card };
            _lblFan2Val = Theme.MakeLabel(LevelLabel(_settings.ManualFan2), 8.5f, FontStyle.Bold, Theme.Text, 446, 104);
            _trkFan2.ValueChanged += delegate
            {
                _lblFan2Val.Text = LevelLabel(_trkFan2.Value);
                if (_uiSyncing) return;
                _settings.ManualFan2 = _trkFan2.Value;
            };
            _trkFan2.MouseUp += delegate { ApplyManualSliders(); };
            c2.Controls.Add(_trkFan2);
            c2.Controls.Add(_lblFan2Val);

            // Quick presets for manual fans
            var btnQuiet = Theme.MakeButton("Quiet (L20)", 64, 126, 86, 22, Theme.CardAlt);
            var btnMed = Theme.MakeButton("Balanced (L32)", 156, 126, 98, 22, Theme.CardAlt);
            var btnHigh = Theme.MakeButton("High (L42)", 260, 126, 84, 22, Theme.CardAlt);
            var btnMax = Theme.MakeButton("MAX (100%)", 350, 126, 88, 22, Color.FromArgb(140, 42, 34));
            btnQuiet.Click += delegate { SetManualPreset(20); };
            btnMed.Click += delegate { SetManualPreset(32); };
            btnHigh.Click += delegate { SetManualPreset(42); };
            btnMax.Click += delegate { SetManualPreset(51); };
            c2.Controls.AddRange(new Control[] { btnQuiet, btnMed, btnHigh, btnMax });

            // Card 3: Smart Auto Fan Curve Editor
            var c3 = Theme.MakeCard(0, 280, 552, 222);
            p.Controls.Add(c3);
            c3.Controls.Add(Theme.MakeLabel("Smart Auto Fan Curve (drag points to customize • smooth hysteresis)", 8.8f, FontStyle.Bold, Theme.Text, 12, 8));

            _curveCtrl = new FanCurveControl { Location = new Point(12, 30), Size = new Size(528, 150) };
            _curveCtrl.SetCurve(_settings.Curve);
            _curveCtrl.CurveChanged += delegate
            {
                _settings.Save();
                if (_settings.FanMode == FanControlMode.SmartCurve)
                    ThreadPool.QueueUserWorkItem(delegate { _fanEngine.TickSmartCurve(_settings, _lastTempC, true); });
                SetStatus("Smart Auto fan curve updated and saved.", Theme.Good);
            };
            c3.Controls.Add(_curveCtrl);

            c3.Controls.Add(Theme.MakeLabel("Hysteresis (°C):", 8.2f, FontStyle.Regular, Theme.Muted, 12, 190));
            _numHyst = new NumericUpDown { Minimum = 1, Maximum = 10, Value = _settings.FanHysteresisC, Location = new Point(108, 187), Size = new Size(48, 22), BackColor = Theme.CardAlt, ForeColor = Theme.Text };
            _numHyst.ValueChanged += delegate { _settings.FanHysteresisC = (int)_numHyst.Value; _settings.Save(); };
            c3.Controls.Add(_numHyst);

            c3.Controls.Add(Theme.MakeLabel("Fan 2 Offset:", 8.2f, FontStyle.Regular, Theme.Muted, 174, 190));
            _numFan2Offset = new NumericUpDown { Minimum = -15, Maximum = 15, Value = _settings.Fan2Offset, Location = new Point(254, 187), Size = new Size(52, 22), BackColor = Theme.CardAlt, ForeColor = Theme.Text };
            _numFan2Offset.ValueChanged += delegate { _settings.Fan2Offset = (int)_numFan2Offset.Value; _settings.Save(); };
            c3.Controls.Add(_numFan2Offset);

            var btnResetCurve = Theme.MakeButton("Reset Default Curve", 398, 186, 142, 24, Theme.CardAlt);
            btnResetCurve.Click += delegate
            {
                _settings.Curve = AppSettings.DefaultCurve();
                _curveCtrl.SetCurve(_settings.Curve);
                _settings.Save();
                SetStatus("Smart Auto curve reset to defaults.", Theme.Good);
            };
            c3.Controls.Add(btnResetCurve);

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
                dlg.Size = new Size(560, 400);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Theme.Bg;
                dlg.ForeColor = Theme.Text;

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
            var p = _pages[1];

            // Card 0: Monitor Selector + Refresh Rate
            var c1 = Theme.MakeCard(0, 0, 552, 134);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("Active Monitor & Refresh Rate (defaults to internal laptop OLED)", 8.8f, FontStyle.Bold, Theme.Text, 12, 8));

            _cmbMonitors = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(12, 32),
                Size = new Size(442, 26),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Font = Theme.MakeFont(8.8f, FontStyle.Regular)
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
            c1.Controls.Add(_cmbMonitors);

            var btnRescanMon = Theme.MakeButton("Rescan", 462, 31, 78, 26, Theme.CardAlt);
            btnRescanMon.Click += delegate { RefreshDisplayPage(); };
            c1.Controls.Add(btnRescanMon);

            _pnlRefreshRates = new Panel { Location = new Point(12, 68), Size = new Size(528, 56), BackColor = Color.Transparent };
            c1.Controls.Add(_pnlRefreshRates);

            var c2 = Theme.MakeCard(0, 144, 552, 118);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("Color Profile (replaces HP Display Control / Portrait Displays)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));
            _cmbColorProfiles = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(12, 40),
                Size = new Size(370, 28),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                Font = Theme.MakeFont(9f, FontStyle.Regular)
            };
            c2.Controls.Add(_cmbColorProfiles);

            var btnApplyColor = Theme.MakeButton("Apply Profile", 392, 39, 144, 28, Theme.Accent);
            btnApplyColor.Click += delegate
            {
                var item = _cmbColorProfiles.SelectedItem as ColorProfileItem;
                if (item == null) return;
                string msg;
                bool ok = DisplayController.ApplyColorProfile(_selectedDisplayName, item.FileName, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
            };
            c2.Controls.Add(btnApplyColor);

            // Quick color preset buttons
            string[] quickNames = new string[] { "Native", "Web(sRGB)", "Photos and Videos (P3-D65)", "Low Blue Light" };
            string[] quickLabels = new string[] { "Native OLED", "sRGB (Web)", "Display P3", "Low Blue Light" };
            for (int i = 0; i < quickNames.Length; i++)
            {
                string qTarget = quickNames[i];
                var qb = Theme.MakeButton(quickLabels[i], 12 + i * 133, 78, 126, 26, Theme.CardAlt);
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
                c2.Controls.Add(qb);
            }

            var c3 = Theme.MakeCard(0, 272, 552, 134);
            p.Controls.Add(c3);
            c3.Controls.Add(Theme.MakeLabel("HDR & Internal Panel Brightness", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));

            _btnHdr = Theme.MakeButton("HDR: Checking...", 12, 40, 210, 32, Theme.CardAlt);
            _btnHdr.Font = Theme.MakeFont(8.8f, FontStyle.Bold);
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
            c3.Controls.Add(_btnHdr);

            c3.Controls.Add(Theme.MakeLabel("Internal Brightness:", 8.5f, FontStyle.Regular, Theme.Muted, 12, 90));
            _trkBrightness = new TrackBar { Minimum = 0, Maximum = 100, Value = 50, TickStyle = TickStyle.None, Location = new Point(122, 84), Size = new Size(348, 30), BackColor = Theme.Card };
            _lblBrightnessVal = Theme.MakeLabel("50%", 8.8f, FontStyle.Bold, Theme.Text, 480, 90);
            _trkBrightness.ValueChanged += delegate
            {
                _lblBrightnessVal.Text = _trkBrightness.Value + "%";
                if (!_uiSyncing) DisplayController.SetBrightness(_trkBrightness.Value);
            };
            c3.Controls.Add(_trkBrightness);
            c3.Controls.Add(_lblBrightnessVal);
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

                // Refresh rates (auto-sized pills so 7+ modes like 24..120Hz fit cleanly!)
                _pnlRefreshRates.Controls.Clear();
                _refreshButtons.Clear();
                int curHz = DisplayController.GetCurrentRefreshRate(disp);
                var rates = DisplayController.GetSupportedRefreshRates(disp);
                if (rates.Count == 0) rates.Add(curHz);

                int btnW = rates.Count <= 5 ? 96 : 68;
                int gap = 6;
                int x = 0;
                int y = 0;
                foreach (int hz in rates)
                {
                    if (x + btnW > _pnlRefreshRates.Width)
                    {
                        x = 0;
                        y += 30;
                    }
                    int targetHz = hz;
                    var b = Theme.MakeButton(targetHz + " Hz", x, y, btnW, 26, Theme.CardAlt);
                    b.Font = Theme.MakeFont(8.5f, FontStyle.Bold);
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
                    x += btnW + gap;
                }

                // Color profiles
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

                // HDR
                bool sup, en;
                if (DisplayController.GetHdrState(disp, out sup, out en))
                {
                    _btnHdr.Text = sup ? (en ? "HDR: ON (Click to disable)" : "HDR: OFF (Click to enable)") : "HDR: Not Supported";
                    Theme.StylePill(_btnHdr, sup && en);
                }

                // Brightness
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
            var p = _pages[2];

            var c1 = Theme.MakeCard(0, 0, 552, 128);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("Battery Telemetry & Health", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));
            _lblBattBig = Theme.MakeLabel("--%", 20f, FontStyle.Bold, Theme.Good, 12, 34);
            _lblBattSub = Theme.MakeLabel("Power status...", 9f, FontStyle.Regular, Theme.Text, 106, 40);
            _lblBattHealth = Theme.MakeLabel("Design / Full Capacity: run as Admin for detailed WMI metrics", 8.4f, FontStyle.Regular, Theme.Muted, 14, 82);
            _lblAdaptiveStatus = Theme.MakeLabel("Adaptive Battery Extender Status: --", 8.4f, FontStyle.Regular, Theme.Accent, 14, 102);
            c1.Controls.AddRange(new Control[] { _lblBattBig, _lblBattSub, _lblBattHealth, _lblAdaptiveStatus });

            var c2 = Theme.MakeCard(0, 138, 552, 260);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("HP BIOS Hardware Toggles (root\\HP\\InstrumentedBIOS)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));
            c2.Controls.Add(Theme.MakeLabel("Changes are written directly to BIOS — no F10 reboot menu needed.", 8f, FontStyle.Regular, Theme.Muted, 12, 32));

            _cmbAdaptiveBatt = AddBiosRow(c2, 66, "Adaptive Battery Extender", "Adaptive Battery Extender", new string[] { "Enable", "Disable" });
            _cmbFanAlwaysOn = AddBiosRow(c2, 112, "Fan Always On (BIOS)", "Fan Always On", new string[] { "Enable", "Disable" });
            _cmbFnKeys = AddBiosRow(c2, 158, "Action Keys (Hotkeys w/o Fn)", "Launch Hotkeys without Fn Keypress", new string[] { "Auto", "Enable", "Disable" });
            _cmbHyperThread = AddBiosRow(c2, 204, "Intel Hyper-Threading", "Hyper-Threading", new string[] { "Enable", "Disable" });
        }

        private ComboBox AddBiosRow(Panel parent, int y, string label, string biosKey, string[] options)
        {
            parent.Controls.Add(Theme.MakeLabel(label, 8.8f, FontStyle.Regular, Theme.Text, 14, y + 5));
            var cmb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(260, y),
                Size = new Size(146, 26),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text
            };
            cmb.Items.AddRange(options);
            parent.Controls.Add(cmb);

            var btn = Theme.MakeButton("Save to BIOS", 418, y - 1, 118, 27, Theme.Accent);
            btn.Click += delegate
            {
                if (cmb.SelectedItem == null) return;
                string val = cmb.SelectedItem.ToString();
                string msg;
                bool ok = BatteryBiosController.SetHpBiosSetting(biosKey, val, "", out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                if (ok) RefreshBatteryBiosPage();
            };
            parent.Controls.Add(btn);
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
            var p = _pages[3];

            // Card 1: Haptic Touchpad Edge Gestures
            var c1 = Theme.MakeCard(0, 0, 552, 108);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("Haptic Touchpad Edge Gestures (Volume & Brightness Swipe)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));
            _lblTouchpadVendor = Theme.MakeLabel("Detecting ELAN / Synaptics driver...", 8.3f, FontStyle.Regular, Theme.Muted, 12, 34);
            c1.Controls.Add(_lblTouchpadVendor);

            _btnTouchpadToggle = Theme.MakeButton("Edge Gestures: --", 12, 62, 236, 32, Theme.CardAlt);
            _btnTouchpadToggle.Font = Theme.MakeFont(8.8f, FontStyle.Bold);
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
            c1.Controls.Add(_btnTouchpadToggle);

            // Card 2: Audio & Mic Control
            var c2 = Theme.MakeCard(0, 118, 552, 260);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("Audio & Microphone Control (replaces myHP Audio Control)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));

            _lblSpkName = Theme.MakeLabel("Output: --", 8.5f, FontStyle.Regular, Theme.Muted, 12, 38);
            c2.Controls.Add(_lblSpkName);
            _trkSpkVol = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, Location = new Point(12, 60), Size = new Size(416, 30), BackColor = Theme.Card };
            _trkSpkVol.ValueChanged += delegate { if (!_uiSyncing) AudioController.SetOutputVolume(_trkSpkVol.Value); };
            c2.Controls.Add(_trkSpkVol);
            _btnSpkMute = Theme.MakeButton("Mute", 436, 58, 102, 28, Theme.CardAlt);
            _btnSpkMute.Click += delegate
            {
                var st = AudioController.GetState();
                AudioController.SetOutputMute(!st.OutputMuted);
                RefreshAudioTouchpadPage();
            };
            c2.Controls.Add(_btnSpkMute);

            _lblMicName = Theme.MakeLabel("Input: --", 8.5f, FontStyle.Regular, Theme.Muted, 12, 106);
            c2.Controls.Add(_lblMicName);
            _trkMicVol = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, Location = new Point(12, 128), Size = new Size(416, 30), BackColor = Theme.Card };
            _trkMicVol.ValueChanged += delegate { if (!_uiSyncing) AudioController.SetInputVolume(_trkMicVol.Value); };
            c2.Controls.Add(_trkMicVol);
            _btnMicMute = Theme.MakeButton("Mute Mic", 436, 126, 102, 28, Theme.CardAlt);
            _btnMicMute.Click += delegate
            {
                bool muted;
                AudioController.ToggleMicMute(out muted);
                SetStatus(muted ? "Microphone Muted" : "Microphone Unmuted", Theme.Good);
                RefreshAudioTouchpadPage();
            };
            c2.Controls.Add(_btnMicMute);

            _btnAudioFx = Theme.MakeButton("Audio Enhancements (DTS/APO): ON", 12, 174, 260, 32, Theme.CardAlt);
            _btnAudioFx.Click += delegate
            {
                var st = AudioController.GetState();
                string msg;
                bool ok = AudioController.SetSysFxEnabled(!st.AudioEnhancementsEnabled, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshAudioTouchpadPage();
            };
            c2.Controls.Add(_btnAudioFx);

            var btnDts = Theme.MakeButton("Open DTS Sound Unbound", 282, 174, 256, 32, Theme.AccentDark);
            btnDts.Click += delegate { AudioController.OpenDtsApp(); };
            c2.Controls.Add(btnDts);

            var btnWinSound = Theme.MakeButton("Windows Sound & AI Noise Reduction (Studio Effects)", 12, 214, 526, 30, Theme.CardAlt);
            btnWinSound.Click += delegate { AudioController.OpenSoundSettings(); };
            c2.Controls.Add(btnWinSound);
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
            var p = _pages[4];

            var c1 = Theme.MakeCard(0, 0, 552, 92);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("HP Programmable Key & ELAN MPP 2.0 Pen Button Remapper", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));

            _chkEnableHotkeys = new CheckBox { Text = "Enable HP Key Hook", Checked = _settings.EnableHotkeys, ForeColor = Theme.Text, AutoSize = true, Location = new Point(14, 36) };
            _chkEnableHotkeys.CheckedChanged += delegate { _settings.EnableHotkeys = _chkEnableHotkeys.Checked; _settings.Save(); };
            c1.Controls.Add(_chkEnableHotkeys);

            _chkEnablePen = new CheckBox { Text = "Enable Pen Top Button Hook (Win+F20/F19/F18)", Checked = _settings.EnablePenHooks, ForeColor = Theme.Text, AutoSize = true, Location = new Point(192, 36) };
            _chkEnablePen.CheckedChanged += delegate { _settings.EnablePenHooks = _chkEnablePen.Checked; _settings.Save(); };
            c1.Controls.Add(_chkEnablePen);

            _lblCapturedKey = Theme.MakeLabel(FormatHpKeyLabel(), 8.3f, FontStyle.Regular, Theme.Accent, 14, 64);
            c1.Controls.Add(_lblCapturedKey);

            _btnCaptureKey = Theme.MakeButton("Capture HP Key", 392, 56, 146, 26, Theme.Accent);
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
            c1.Controls.Add(_btnCaptureKey);

            // Card 2: Bindings list + editor
            var c2 = Theme.MakeCard(0, 102, 552, 398);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("Trigger Bindings (select one to edit)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));

            _lstBindings = new ListBox
            {
                Location = new Point(12, 36),
                Size = new Size(528, 198),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.MakeFont(8.8f, FontStyle.Regular)
            };
            _lstBindings.SelectedIndexChanged += delegate { LoadSelectedBinding(); };
            c2.Controls.Add(_lstBindings);

            c2.Controls.Add(Theme.MakeLabel("Action Type:", 8.5f, FontStyle.Regular, Theme.Muted, 12, 248));
            _cmbActionType = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(112, 244),
                Size = new Size(260, 26),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text
            };
            foreach (BindingActionType t in Enum.GetValues(typeof(BindingActionType)))
                _cmbActionType.Items.Add(t);
            c2.Controls.Add(_cmbActionType);

            c2.Controls.Add(Theme.MakeLabel("App / Keys / Text:", 8.5f, FontStyle.Regular, Theme.Muted, 12, 286));
            _txtActionParam = new TextBox
            {
                Location = new Point(112, 282),
                Size = new Size(428, 24),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            c2.Controls.Add(_txtActionParam);

            c2.Controls.Add(Theme.MakeLabel("KeySequence examples: ^c (Ctrl+C), %{TAB} (Alt+Tab), +{F10}, ^+s (Ctrl+Shift+S)", 7.8f, FontStyle.Regular, Theme.Muted, 12, 314));

            var btnSaveBind = Theme.MakeButton("Save Binding", 12, 344, 150, 32, Theme.Accent);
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
            c2.Controls.Add(btnSaveBind);

            var btnBrowse = Theme.MakeButton("Browse App...", 172, 344, 124, 32, Theme.CardAlt);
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
            c2.Controls.Add(btnBrowse);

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
            var p = _pages[5];

            var c1 = Theme.MakeCard(0, 0, 552, 100);
            p.Controls.Add(c1);
            c1.Controls.Add(Theme.MakeLabel("Startup & Persistence", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));

            _chkStartupTask = new CheckBox
            {
                Text = "Run SpectreHelper at Windows logon as Admin (Silent — zero UAC prompts!)",
                ForeColor = Theme.Text,
                AutoSize = true,
                Location = new Point(14, 38)
            };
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
            c1.Controls.Add(_chkStartupTask);

            _chkApplyStartup = new CheckBox
            {
                Text = "Re-apply thermal mode, fan mode & CPU policy automatically on boot and wake",
                ForeColor = Theme.Muted,
                AutoSize = true,
                Checked = _settings.ApplyOnStartup,
                Location = new Point(14, 66)
            };
            _chkApplyStartup.CheckedChanged += delegate { _settings.ApplyOnStartup = _chkApplyStartup.Checked; _settings.Save(); };
            c1.Controls.Add(_chkApplyStartup);

            var c2 = Theme.MakeCard(0, 110, 552, 390);
            p.Controls.Add(c2);
            c2.Controls.Add(Theme.MakeLabel("HP Background Services Manager (Reversible Bloat Killer)", 8.8f, FontStyle.Bold, Theme.Text, 12, 10));
            c2.Controls.Add(Theme.MakeLabel("Disable heavy myHP / Portrait Displays / Telemetry services once SpectreHelper replaces them.", 8f, FontStyle.Regular, Theme.Muted, 12, 32));

            _lvServices = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                Location = new Point(12, 58),
                Size = new Size(528, 274),
                BackColor = Theme.CardAlt,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lvServices.Columns.Add("Service", 160);
            _lvServices.Columns.Add("Status", 78);
            _lvServices.Columns.Add("Startup", 84);
            _lvServices.Columns.Add("Description", 198);
            c2.Controls.Add(_lvServices);

            var btnKillBloat = Theme.MakeButton("Stop & Disable HP Bloat Services", 12, 344, 240, 32, Color.FromArgb(148, 44, 36));
            btnKillBloat.Font = Theme.MakeFont(8.5f, FontStyle.Bold);
            btnKillBloat.Click += delegate
            {
                string msg;
                bool ok = BloatManager.SetAllHpServicesDisabled(true, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshToolsPage();
            };
            c2.Controls.Add(btnKillBloat);

            var btnRestore = Theme.MakeButton("Restore HP Services", 262, 344, 152, 32, Theme.CardAlt);
            btnRestore.Click += delegate
            {
                string msg;
                bool ok = BloatManager.SetAllHpServicesDisabled(false, out msg);
                SetStatus(msg, ok ? Theme.Good : Theme.Warn);
                RefreshToolsPage();
            };
            c2.Controls.Add(btnRestore);

            var btnRefreshSvc = Theme.MakeButton("Refresh", 424, 344, 116, 32, Theme.CardAlt);
            btnRefreshSvc.Click += delegate { RefreshToolsPage(); };
            c2.Controls.Add(btnRefreshSvc);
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
        }

        private void BuildFooter()
        {
            _lblStatus = Theme.MakeLabel("Ready.", 8.3f, FontStyle.Regular, Theme.Muted, 14, 656);
            Controls.Add(_lblStatus);
        }

        private void BuildTrayIcon()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open SpectreHelper", null, delegate { ShowPopupWindow(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Thermal: Smart Sense", null, delegate { SelectThermalMode(BiosThermalMode.SmartSense); });
            menu.Items.Add("Thermal: Performance", null, delegate { SelectThermalMode(BiosThermalMode.Performance); });
            menu.Items.Add("Thermal: Quiet", null, delegate { SelectThermalMode(BiosThermalMode.Quiet); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Fans: BIOS Auto (No Reboot)", null, delegate { SelectFanMode(FanControlMode.BiosAuto); });
            menu.Items.Add("Fans: Smart Auto Curve", null, delegate { SelectFanMode(FanControlMode.SmartCurve); });
            menu.Items.Add("Fans: MAX (100%)", null, delegate { SetManualPreset(51); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Toggle Mic Mute", null, delegate { bool m; AudioController.ToggleMicMute(out m); });
            if (!HpBios.IsElevated())
                menu.Items.Add("Restart as Administrator", null, delegate { RestartElevated(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit SpectreHelper", null, delegate { QuitApp(); });

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = Icon;
            _trayIcon.Text = "SpectreHelper";
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) TogglePopupWindow();
            };
        }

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
            AnchorBottomRight();
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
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
            try { if (_pollTimer != null) _pollTimer.Stop(); } catch { }
            try { if (_hotkeyCtrl != null) _hotkeyCtrl.Dispose(); } catch { }
            try { if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); } } catch { }
        }
    }
}
