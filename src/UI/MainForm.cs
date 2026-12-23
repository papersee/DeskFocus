using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;
using DeskFocus.Core;

namespace DeskFocus.UI
{
    public class MainForm : Form
    {
        private readonly StateStore _store;
        private readonly AppConfig _config;
        private readonly WindowHider _hider;
        private readonly HotkeyManager _hotkeyManager;
        private readonly uint _showInstanceMsg;
        private readonly bool _startMinimized;
        private float _dpiScale = 1.0f;

        private SteamInfo _steamInfo;
        private readonly HashSet<int> _manualPids = new HashSet<int>();
        private readonly HashSet<long> _manualHwnds = new HashSet<long>();
        private readonly HashSet<long> _excludedHwnds = new HashSet<long>();
        private readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private Bitmap _defaultAppIcon;

        private List<WindowItem> _currentWindows = new List<WindowItem>();
        private bool _filterTargetsOnly;
        private bool _isExiting;
        private bool _suppressGridEvents;
        private bool _hotkeyOk;
        private int _activeTabIndex;

        // Top compact header
        private NavTabButton[] _tabButtons;
        private Panel[] _tabPanels;
        private FlatButton _btnPrimaryToggle;

        // Tab 0: Windows
        private Label _lblSummary;
        private DoubleBufferedGrid _gridWindows;
        private FlatButton _btnFilterMode;
        private FlatButton _btnAddSelectedRule;
        private FlatButton _btnRestartAdmin;

        // Tab 1: Rules & Groups
        private CheckBox _chkSteam;
        private CheckBox _chkEpic;
        private CheckBox _chkWeGame;
        private CheckBox _chkBattleNet;
        private CheckBox _chkHoyoverse;
        private CheckBox _chkRiot;
        private ListBox _lstProcessRules;
        private TextBox _txtProcessRule;
        private ListBox _lstTitleRules;
        private TextBox _txtTitleRule;
        private Label _lblSteamLibs;

        // Tab 2: Settings
        private HotkeyBox _hotkeyBox;
        private Label _lblHotkeyStatus;
        private CheckBox _chkMuteAudio;
        private CheckBox _chkSwitchWork;
        private CheckBox _chkHideSelf;
        private CheckBox _chkStealthTray;
        private CheckBox _chkDisguiseTray;
        private CheckBox _chkSuspendGame;
        private CheckBox _chkMinimizeOnClose;
        private CheckBox _chkStartWithWindows;

        // Status bar & Tray
        private Label _lblStatusLeft;
        private Label _lblStatusRight;
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayToggleItem;
        private ToolStripMenuItem _trayShowItem;
        private Icon _iconReady;
        private Icon _iconFocused;
        private Icon _iconMinimal;
        private Timer _refreshTimer;

        public MainForm(uint showInstanceMsg, bool startMinimized)
        {
            _showInstanceMsg = showInstanceMsg;
            _startMinimized = startMinimized;

            using (Graphics g = CreateGraphics())
            {
                _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            _store = new StateStore(null);
            _config = _store.LoadConfig();
            _config.StartWithWindows = StateStore.IsStartWithWindowsEnabled();
            _hider = new WindowHider(_store);
            _hotkeyManager = new HotkeyManager();
            _steamInfo = SteamDetector.Detect();

            _defaultAppIcon = CreateDefaultAppGlyph();
            _iconReady = AppIconFactory.CreateStatusIcon(false, false);
            _iconFocused = AppIconFactory.CreateStatusIcon(true, false);
            _iconMinimal = AppIconFactory.CreateStatusIcon(false, true);

            InitializeFormStyle();
            BuildLayout();
            BuildTrayIcon();
            WireEvents();

            int recoveredCount = _hider.LoadOrphanedStateIfAny();

            RegisterConfiguredHotkey();
            SwitchTab(0);
            UpdateVisualState();

            if (recoveredCount > 0)
            {
                SetStatus(string.Format("检测到上次未恢复的 {0} 个窗口，点击“恢复窗口”即可还原", recoveredCount));
            }
            else
            {
                string hk = HotkeyManager.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyKey);
                SetStatus(string.Format("就绪 · 快捷键 {0}", hk));
            }

            SystemEvents.SessionEnding += OnSessionEnding;
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private int MeasureButtonWidth(string text, Font font, int extraPadPx)
        {
            Size sz = TextRenderer.MeasureText(text, font);
            return sz.Width + S(extraPadPx);
        }

        private void InitializeFormStyle()
        {
            Text = "DeskFocus - 工作区窗口管理";
            Icon = _iconReady;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(S(520), S(400));
            MinimumSize = new Size(S(460), S(350));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            KeyPreview = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startMinimized)
            {
                Hide();
                ShowInTaskbar = false;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D1)) { SwitchTab(0); return true; }
            if (keyData == (Keys.Control | Keys.D2)) { SwitchTab(1); return true; }
            if (keyData == (Keys.Control | Keys.D3)) { SwitchTab(2); return true; }
            if (keyData == Keys.F5 && _activeTabIndex == 0) { RefreshWindowList(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (_showInstanceMsg != 0 && m.Msg == (int)_showInstanceMsg)
            {
                ShowMainWindow();
                return;
            }
            base.WndProc(ref m);
        }

        private void BuildLayout()
        {
            Padding = new Padding(S(10), S(8), S(10), S(6));

            // 1. Slim single-row top bar: flat text tabs on left, compact action button on right
            Panel topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = S(38),
                BackColor = Theme.BgWindow
            };

            string[] tabTitles = new string[] { "窗口", "规则", "设置" };
            _tabButtons = new NavTabButton[3];
            int tx = 0;
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                int bw = MeasureButtonWidth(tabTitles[i], Theme.FontTabActive, 24);
                NavTabButton btn = new NavTabButton
                {
                    Text = tabTitles[i],
                    Size = new Size(bw, S(32)),
                    Location = new Point(tx, S(3))
                };
                btn.Click += delegate { SwitchTab(idx); };
                _tabButtons[i] = btn;
                topBar.Controls.Add(btn);
                tx += bw + S(4);
            }

            _btnPrimaryToggle = new FlatButton
            {
                Text = "专注收纳 (Alt + ~)",
                Size = new Size(S(152), S(30)),
                CornerRadius = S(5),
                FillColor = Theme.AccentBlue,
                HoverColor = Theme.AccentBlueHover,
                BorderColor = Color.Transparent,
                ForeColor = Color.White,
                Font = Theme.FontSection
            };
            topBar.Controls.Add(_btnPrimaryToggle);
            topBar.Resize += delegate
            {
                _btnPrimaryToggle.Location = new Point(topBar.Width - _btnPrimaryToggle.Width, S(3));
            };

            // Subtle 1px divider below top bar
            Panel divider = new Panel
            {
                Dock = DockStyle.Top,
                Height = 1,
                BackColor = Theme.BorderLight
            };

            // 2. Slim bottom status bar
            Panel statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = S(24),
                BackColor = Theme.BgWindow
            };
            _lblStatusLeft = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.FontSmall,
                ForeColor = Theme.TextSecondary
            };
            _lblStatusRight = new Label
            {
                Dock = DockStyle.Right,
                Width = S(100),
                TextAlign = ContentAlignment.MiddleRight,
                Font = Theme.FontSmall,
                ForeColor = Theme.TextMuted
            };
            statusBar.Controls.Add(_lblStatusLeft);
            statusBar.Controls.Add(_lblStatusRight);

            // 3. Content Host
            Panel contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, S(8), 0, S(4)),
                BackColor = Theme.BgWindow
            };

            _tabPanels = new Panel[3];
            _tabPanels[0] = BuildWindowsTab();
            _tabPanels[1] = BuildRulesTab();
            _tabPanels[2] = BuildSettingsTab();

            for (int i = 0; i < 3; i++)
            {
                _tabPanels[i].Dock = DockStyle.Fill;
                _tabPanels[i].Visible = (i == 0);
                contentHost.Controls.Add(_tabPanels[i]);
            }

            Controls.Add(contentHost);
            Controls.Add(statusBar);
            Controls.Add(divider);
            Controls.Add(topBar);
        }

        private Panel BuildWindowsTab()
        {
            Panel root = new Panel { BackColor = Theme.BgWindow };

            // Slim toolbar
            Panel toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = S(30),
                BackColor = Theme.BgWindow
            };

            _lblSummary = new Label
            {
                Text = "运行中窗口",
                Location = new Point(S(2), S(6)),
                AutoSize = true,
                Font = Theme.FontSmall,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgWindow
            };

            FlowLayoutPanel rightTools = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Theme.BgWindow,
                WrapContents = false,
                Padding = new Padding(0, S(1), 0, 0)
            };

            FlatButton btnRefresh = CreateToolbarButton("刷新");
            btnRefresh.Click += delegate { RefreshWindowList(); };

            _btnFilterMode = CreateToolbarButton("仅已选");
            _btnFilterMode.Click += delegate
            {
                _filterTargetsOnly = !_filterTargetsOnly;
                _btnFilterMode.Text = _filterTargetsOnly ? "全部" : "仅已选";
                _btnFilterMode.FillColor = _filterTargetsOnly ? Theme.BgSelected : Theme.BgSurface;
                _btnFilterMode.BorderColor = _filterTargetsOnly ? Theme.AccentBlue : Theme.BorderControl;
                _btnFilterMode.ForeColor = _filterTargetsOnly ? Theme.AccentBlue : Theme.TextPrimary;
                RenderWindowGrid();
            };

            _btnAddSelectedRule = CreateToolbarButton("+ 规则");
            _btnAddSelectedRule.Click += OnAddSelectedWindowToRule;

            _btnRestartAdmin = CreateToolbarButton("提权");
            _btnRestartAdmin.ForeColor = Theme.AccentWarn;
            _btnRestartAdmin.Visible = !NativeMethods.IsRunAsAdministrator();
            _btnRestartAdmin.Click += OnRestartAsAdmin;

            rightTools.Controls.Add(btnRefresh);
            rightTools.Controls.Add(_btnFilterMode);
            rightTools.Controls.Add(_btnAddSelectedRule);
            rightTools.Controls.Add(_btnRestartAdmin);

            toolbar.Controls.Add(_lblSummary);
            toolbar.Controls.Add(rightTools);

            // Clean white bordered surface hosting DataGridView
            SurfacePanel gridHost = new SurfacePanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = S(6),
                Padding = new Padding(1)
            };

            _gridWindows = new DoubleBufferedGrid
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.BgSurface,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(241, 245, 249),
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                ColumnHeadersHeight = S(28),
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowTemplate = { Height = S(28) },
                EmptyMessage = "当前无其他可见窗口"
            };

            _gridWindows.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgSubtle,
                ForeColor = Theme.TextSecondary,
                Font = Theme.FontSmall,
                SelectionBackColor = Theme.BgSubtle,
                SelectionForeColor = Theme.TextSecondary,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(S(3), 0, S(3), 0)
            };

            _gridWindows.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgSurface,
                ForeColor = Theme.TextPrimary,
                Font = Theme.FontSmall,
                SelectionBackColor = Theme.BgSelected,
                SelectionForeColor = Theme.TextPrimary,
                Padding = new Padding(S(3), 0, S(3), 0)
            };

            DataGridViewCheckBoxColumn colCheck = new DataGridViewCheckBoxColumn
            {
                Name = "Selected",
                HeaderText = "选",
                Width = S(36),
                ReadOnly = false
            };
            DataGridViewImageColumn colIcon = new DataGridViewImageColumn
            {
                Name = "AppIcon",
                HeaderText = "",
                Width = S(26),
                ImageLayout = DataGridViewImageCellLayout.Zoom,
                ReadOnly = true
            };
            DataGridViewTextBoxColumn colTitle = new DataGridViewTextBoxColumn
            {
                Name = "Title",
                HeaderText = "窗口标题",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                ReadOnly = true
            };
            DataGridViewTextBoxColumn colProc = new DataGridViewTextBoxColumn
            {
                Name = "Process",
                HeaderText = "进程",
                Width = S(116),
                ReadOnly = true
            };
            DataGridViewTextBoxColumn colTag = new DataGridViewTextBoxColumn
            {
                Name = "Tag",
                HeaderText = "方式",
                Width = S(62),
                ReadOnly = true
            };

            _gridWindows.Columns.AddRange(new DataGridViewColumn[] { colCheck, colIcon, colTitle, colProc, colTag });
            _gridWindows.CurrentCellDirtyStateChanged += OnGridDirtyStateChanged;
            _gridWindows.CellValueChanged += OnGridCellValueChanged;
            _gridWindows.CellFormatting += OnGridCellFormatting;

            gridHost.Controls.Add(_gridWindows);
            root.Controls.Add(gridHost);
            root.Controls.Add(toolbar);

            return root;
        }

        private Panel BuildRulesTab()
        {
            Panel root = new Panel { BackColor = Theme.BgWindow };

            // Top compact preset groups box
            SurfacePanel groupBox = new SurfacePanel
            {
                Dock = DockStyle.Top,
                Height = S(64),
                CornerRadius = S(6),
                Padding = new Padding(S(10), S(6), S(10), S(6))
            };

            Label lblGrp = new Label
            {
                Text = "自动识别分组",
                Dock = DockStyle.Top,
                Height = S(20),
                Font = Theme.FontSection,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgSurface
            };

            FlowLayoutPanel grpFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.BgSurface,
                WrapContents = true,
                Padding = new Padding(0, S(4), 0, 0)
            };

            _chkSteam = CreatePresetCheck("Steam", _config.EnableSteamPreset);
            _chkEpic = CreatePresetCheck("Epic", _config.EnableEpicPreset);
            _chkWeGame = CreatePresetCheck("WeGame", _config.EnableWeGamePreset);
            _chkBattleNet = CreatePresetCheck("Battle.net", _config.EnableBattleNetPreset);
            _chkHoyoverse = CreatePresetCheck("HoYoverse", _config.EnableHoyoversePreset);
            _chkRiot = CreatePresetCheck("Riot", _config.EnableRiotPreset);

            grpFlow.Controls.AddRange(new Control[] { _chkSteam, _chkEpic, _chkWeGame, _chkBattleNet, _chkHoyoverse, _chkRiot });
            groupBox.Controls.Add(grpFlow);
            groupBox.Controls.Add(lblGrp);

            Panel spTop = new Panel { Dock = DockStyle.Top, Height = S(8), BackColor = Theme.BgWindow };

            // Bottom slim library info bar
            Panel libBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = S(28),
                BackColor = Theme.BgWindow
            };
            _lblSteamLibs = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.FontSmall,
                ForeColor = Theme.TextMuted,
                AutoEllipsis = true
            };
            FlatButton btnRescan = CreateToolbarButton("重扫目录");
            btnRescan.Dock = DockStyle.Right;
            btnRescan.Click += delegate
            {
                _steamInfo = SteamDetector.Detect();
                UpdateSteamInfoLabel();
                RefreshWindowList();
                SetStatus(string.Format("已扫描到 {0} 个关联目录", _steamInfo.LibraryPaths.Count));
            };
            libBar.Controls.Add(_lblSteamLibs);
            libBar.Controls.Add(btnRescan);

            // Middle 2-column compact rule boxes
            TableLayoutPanel split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.BgWindow,
                Padding = new Padding(0, 0, 0, S(6))
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));

            // Left: Process rules
            SurfacePanel procCard = new SurfacePanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = S(6),
                Margin = new Padding(0, 0, S(4), 0),
                Padding = new Padding(S(8), S(6), S(8), S(6))
            };
            Label lblProc = new Label
            {
                Text = "进程名规则（支持 *）",
                Dock = DockStyle.Top,
                Height = S(20),
                Font = Theme.FontSection,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgSurface
            };
            Panel procRow = new Panel { Dock = DockStyle.Top, Height = S(30), BackColor = Theme.BgSurface };
            _txtProcessRule = CreateLightTextBox();
            _txtProcessRule.Location = new Point(0, S(4));

            FlatButton btnAddProc = CreateMiniActionButton("加", true);
            FlatButton btnBrowse = CreateMiniActionButton("...", false);
            FlatButton btnDelProc = CreateMiniActionButton("删", false);

            procRow.Resize += delegate
            {
                btnDelProc.Location = new Point(procRow.Width - btnDelProc.Width, S(3));
                btnBrowse.Location = new Point(btnDelProc.Left - btnBrowse.Width - S(3), S(3));
                btnAddProc.Location = new Point(btnBrowse.Left - btnAddProc.Width - S(3), S(3));
                _txtProcessRule.Width = Math.Max(S(50), btnAddProc.Left - S(4));
            };
            btnAddProc.Click += delegate { AddProcessRule(_txtProcessRule.Text); _txtProcessRule.Clear(); };
            btnBrowse.Click += OnBrowseExeRule;
            btnDelProc.Click += OnRemoveProcessRule;

            procRow.Controls.AddRange(new Control[] { _txtProcessRule, btnAddProc, btnBrowse, btnDelProc });
            _lstProcessRules = CreateLightListBox();
            _lstProcessRules.Dock = DockStyle.Fill;

            procCard.Controls.Add(_lstProcessRules);
            procCard.Controls.Add(procRow);
            procCard.Controls.Add(lblProc);

            // Right: Title rules
            SurfacePanel titleCard = new SurfacePanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = S(6),
                Margin = new Padding(S(4), 0, 0, 0),
                Padding = new Padding(S(8), S(6), S(8), S(6))
            };
            Label lblTitle = new Label
            {
                Text = "窗口标题关键词",
                Dock = DockStyle.Top,
                Height = S(20),
                Font = Theme.FontSection,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgSurface
            };
            Panel titleRow = new Panel { Dock = DockStyle.Top, Height = S(30), BackColor = Theme.BgSurface };
            _txtTitleRule = CreateLightTextBox();
            _txtTitleRule.Location = new Point(0, S(4));

            FlatButton btnAddTitle = CreateMiniActionButton("加", true);
            FlatButton btnDelTitle = CreateMiniActionButton("删", false);

            titleRow.Resize += delegate
            {
                btnDelTitle.Location = new Point(titleRow.Width - btnDelTitle.Width, S(3));
                btnAddTitle.Location = new Point(btnDelTitle.Left - btnAddTitle.Width - S(3), S(3));
                _txtTitleRule.Width = Math.Max(S(50), btnAddTitle.Left - S(4));
            };
            btnAddTitle.Click += delegate { AddTitleRule(_txtTitleRule.Text); _txtTitleRule.Clear(); };
            btnDelTitle.Click += OnRemoveTitleRule;

            titleRow.Controls.AddRange(new Control[] { _txtTitleRule, btnAddTitle, btnDelTitle });
            _lstTitleRules = CreateLightListBox();
            _lstTitleRules.Dock = DockStyle.Fill;

            titleCard.Controls.Add(_lstTitleRules);
            titleCard.Controls.Add(titleRow);
            titleCard.Controls.Add(lblTitle);

            split.Controls.Add(procCard, 0, 0);
            split.Controls.Add(titleCard, 1, 0);

            root.Controls.Add(split);
            root.Controls.Add(libBar);
            root.Controls.Add(spTop);
            root.Controls.Add(groupBox);

            RefreshRulesListBoxes();
            UpdateSteamInfoLabel();

            return root;
        }

        private Panel BuildSettingsTab()
        {
            Panel root = new Panel { BackColor = Theme.BgWindow };

            // 1. Hotkey compact bar
            SurfacePanel hkCard = new SurfacePanel
            {
                Dock = DockStyle.Top,
                Height = S(52),
                CornerRadius = S(6),
                Padding = new Padding(S(10), S(8), S(10), S(8))
            };

            Label lblHk = new Label
            {
                Text = "快捷键",
                Location = new Point(S(10), S(16)),
                AutoSize = true,
                Font = Theme.FontSection,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgSurface
            };

            _hotkeyBox = new HotkeyBox
            {
                Location = new Point(S(64), S(11)),
                Size = new Size(S(136), S(28))
            };
            _hotkeyBox.SetHotkey(_config.HotkeyModifiers, _config.HotkeyKey);
            _hotkeyBox.HotkeyCaptured += delegate
            {
                ApplyNewHotkey(_hotkeyBox.Modifiers, _hotkeyBox.VirtualKey);
            };

            _lblHotkeyStatus = new Label
            {
                Location = new Point(S(208), S(16)),
                Size = new Size(S(68), S(20)),
                Font = Theme.FontSmall,
                BackColor = Theme.BgSurface
            };

            FlowLayoutPanel presetRow = new FlowLayoutPanel
            {
                Location = new Point(S(280), S(12)),
                Height = S(28),
                Width = S(200),
                BackColor = Theme.BgSurface,
                WrapContents = false
            };
            AddHotkeyPresetButton(presetRow, "Alt+~", NativeMethods.MOD_ALT, (uint)Keys.Oemtilde);
            AddHotkeyPresetButton(presetRow, "Ctrl+Alt+H", NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (uint)Keys.H);
            AddHotkeyPresetButton(presetRow, "F9", 0, (uint)Keys.F9);

            hkCard.Controls.AddRange(new Control[] { lblHk, _hotkeyBox, _lblHotkeyStatus, presetRow });
            hkCard.Resize += delegate
            {
                presetRow.Width = Math.Max(S(120), hkCard.Width - presetRow.Left - S(6));
            };

            Panel sp1 = new Panel { Dock = DockStyle.Top, Height = S(8), BackColor = Theme.BgWindow };

            // 2. Compact options card (2 balanced columns)
            SurfacePanel optCard = new SurfacePanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = S(6),
                Padding = new Padding(S(10), S(8), S(10), S(8))
            };

            TableLayoutPanel optGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                BackColor = Theme.BgSurface
            };
            optGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
            optGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
            for (int r = 0; r < 4; r++) optGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));

            _chkMuteAudio = CreateOptionCheck("收纳时自动静音关联进程", _config.MuteAudioOnHide);
            _chkSwitchWork = CreateOptionCheck("收纳后切回上一工作窗口", _config.SwitchToWorkWindow);
            _chkHideSelf = CreateOptionCheck("触发时同步最小化本窗口", _config.HideSelfWindow);
            _chkSuspendGame = CreateOptionCheck("暂停本地进程（联机慎用）", _config.SuspendGameProcesses);

            _chkStealthTray = CreateOptionCheck("收纳期间隐藏托盘图标", _config.StealthHideTrayIcon);
            _chkDisguiseTray = CreateOptionCheck("托盘仅显示“系统服务”", _config.DisguiseTrayIcon);
            _chkMinimizeOnClose = CreateOptionCheck("关闭按钮最小化到托盘", _config.MinimizeToTrayOnClose);
            _chkStartWithWindows = CreateOptionCheck("开机静默启动", _config.StartWithWindows);

            optGrid.Controls.Add(_chkMuteAudio, 0, 0);
            optGrid.Controls.Add(_chkSwitchWork, 0, 1);
            optGrid.Controls.Add(_chkHideSelf, 0, 2);
            optGrid.Controls.Add(_chkSuspendGame, 0, 3);
            optGrid.Controls.Add(_chkStealthTray, 1, 0);
            optGrid.Controls.Add(_chkDisguiseTray, 1, 1);
            optGrid.Controls.Add(_chkMinimizeOnClose, 1, 2);
            optGrid.Controls.Add(_chkStartWithWindows, 1, 3);

            optCard.Controls.Add(optGrid);

            // 3. Slim recovery footer
            Panel recBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = S(36),
                Padding = new Padding(0, S(6), 0, 0),
                BackColor = Theme.BgWindow
            };
            Label lblRec = new Label
            {
                Text = "退出或异常重启时自动恢复所有已收纳窗口",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.FontSmall,
                ForeColor = Theme.TextMuted
            };
            FlatButton btnRestore = CreateToolbarButton("强制恢复全部");
            btnRestore.Dock = DockStyle.Right;
            btnRestore.Click += delegate
            {
                if (_hider.IsHidden)
                {
                    PerformRestore();
                }
                else
                {
                    int n = _hider.LoadOrphanedStateIfAny();
                    if (n > 0) PerformRestore();
                    else SetStatus("当前无待恢复窗口");
                }
            };
            recBar.Controls.Add(lblRec);
            recBar.Controls.Add(btnRestore);

            root.Controls.Add(optCard);
            root.Controls.Add(recBar);
            root.Controls.Add(sp1);
            root.Controls.Add(hkCard);

            return root;
        }

        private FlatButton CreateToolbarButton(string text)
        {
            return new FlatButton
            {
                Text = text,
                Size = new Size(MeasureButtonWidth(text, Theme.FontSmall, 16), S(24)),
                CornerRadius = S(4),
                Font = Theme.FontSmall,
                Margin = new Padding(S(4), 0, 0, 0)
            };
        }

        private FlatButton CreateMiniActionButton(string text, bool isPrimary)
        {
            return new FlatButton
            {
                Text = text,
                Size = new Size(MeasureButtonWidth(text, Theme.FontSmall, 12), S(23)),
                CornerRadius = S(4),
                Font = Theme.FontSmall,
                FillColor = isPrimary ? Theme.AccentBlue : Theme.BgSurface,
                HoverColor = isPrimary ? Theme.AccentBlueHover : Theme.BgHover,
                BorderColor = isPrimary ? Color.Transparent : Theme.BorderControl,
                ForeColor = isPrimary ? Color.White : Theme.TextPrimary
            };
        }

        private void AddHotkeyPresetButton(Control parent, string text, uint mods, uint vk)
        {
            FlatButton btn = new FlatButton
            {
                Text = text,
                Size = new Size(MeasureButtonWidth(text, Theme.FontSmall, 14), S(24)),
                CornerRadius = S(4),
                Font = Theme.FontSmall,
                Margin = new Padding(0, 0, S(4), 0)
            };
            btn.Click += delegate
            {
                _hotkeyBox.SetHotkey(mods, vk);
                ApplyNewHotkey(mods, vk);
            };
            parent.Controls.Add(btn);
        }

        private CheckBox CreatePresetCheck(string text, bool isChecked)
        {
            CheckBox chk = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgSurface,
                Font = Theme.FontSmall,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, S(12), S(2))
            };
            chk.CheckedChanged += OnPresetToggleChanged;
            return chk;
        }

        private CheckBox CreateOptionCheck(string text, bool isChecked)
        {
            CheckBox chk = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgSurface,
                Font = Theme.FontSmall,
                Cursor = Cursors.Hand
            };
            chk.CheckedChanged += OnSettingsChanged;
            return chk;
        }

        private TextBox CreateLightTextBox()
        {
            return new TextBox
            {
                BackColor = Theme.BgSurface,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.FontSmall
            };
        }

        private ListBox CreateLightListBox()
        {
            return new ListBox
            {
                BackColor = Theme.BgSubtle,
                ForeColor = Theme.TextPrimary,
                BorderStyle = BorderStyle.None,
                Font = Theme.FontSmall,
                ItemHeight = S(22),
                IntegralHeight = false
            };
        }

        private void BuildTrayIcon()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            _trayToggleItem = new ToolStripMenuItem("专注收纳");
            _trayToggleItem.Font = new Font(menu.Font, FontStyle.Bold);
            _trayToggleItem.Click += delegate { ToggleHideRestore(); };

            _trayShowItem = new ToolStripMenuItem("打开工作区管理");
            _trayShowItem.Click += delegate { ShowMainWindow(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出并恢复窗口");
            exitItem.Click += delegate { ExitApplicationSafely(); };

            menu.Items.Add(_trayToggleItem);
            menu.Items.Add(_trayShowItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _config.DisguiseTrayIcon ? _iconMinimal : _iconReady,
                Text = _config.DisguiseTrayIcon ? "系统服务" : "DeskFocus",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += delegate { ShowMainWindow(); };
        }

        private void WireEvents()
        {
            _btnPrimaryToggle.Click += delegate { ToggleHideRestore(); };
            _hotkeyManager.HotkeyPressed += delegate { ToggleHideRestore(); };

            _refreshTimer = new Timer { Interval = 3000 };
            _refreshTimer.Tick += delegate
            {
                if (Visible && WindowState != FormWindowState.Minimized && !_hider.IsHidden && _activeTabIndex == 0)
                {
                    RefreshWindowList();
                }
            };
            _refreshTimer.Start();
        }

        private void SwitchTab(int index)
        {
            _activeTabIndex = index;
            for (int i = 0; i < _tabPanels.Length; i++)
            {
                bool active = (i == index);
                _tabPanels[i].Visible = active;
                _tabButtons[i].IsActive = active;
                _tabButtons[i].Invalidate();
            }
            if (index == 0)
            {
                RefreshWindowList();
            }
        }

        private void RegisterConfiguredHotkey()
        {
            _hotkeyOk = _hotkeyManager.Register(_config.HotkeyModifiers, _config.HotkeyKey);
            string formatted = HotkeyManager.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyKey);
            if (_hotkeyOk)
            {
                _lblHotkeyStatus.Text = "✓ 已生效";
                _lblHotkeyStatus.ForeColor = Theme.AccentOk;
            }
            else
            {
                _lblHotkeyStatus.Text = "✗ 已占用";
                _lblHotkeyStatus.ForeColor = Theme.AccentErr;
                SetStatus(string.Format("快捷键 {0} 已被占用，请在设置中更换", formatted));
            }
        }

        private void ApplyNewHotkey(uint mods, uint vk)
        {
            _config.HotkeyModifiers = mods;
            _config.HotkeyKey = vk;
            _store.SaveConfig(_config);
            RegisterConfiguredHotkey();
            UpdateVisualState();
            if (_hotkeyOk)
            {
                SetStatus("快捷键已设为 " + HotkeyManager.FormatHotkey(mods, vk));
            }
        }

        public void ToggleHideRestore()
        {
            if (_hider.IsHidden)
            {
                PerformRestore();
            }
            else
            {
                PerformHide();
            }
        }

        private void PerformHide()
        {
            bool wasVisible = Visible && WindowState != FormWindowState.Minimized;
            if (_config.HideSelfWindow && Visible)
            {
                Hide();
                ShowInTaskbar = false;
            }

            HideOperationResult res = _hider.HideTargets(
                _config, _steamInfo, _manualPids, _manualHwnds, _excludedHwnds, wasVisible);

            if (res.HiddenWindowCount == 0)
            {
                if (wasVisible && _config.HideSelfWindow)
                {
                    ShowMainWindow();
                }

                if (res.PrivilegeBlockedApps.Count > 0)
                {
                    SetStatus("部分高权限窗口需点击“提权”后操作");
                }
                else
                {
                    SetStatus("当前无待收纳窗口，可勾选目标或在“规则”中配置");
                }
                return;
            }

            if (_config.StealthHideTrayIcon)
            {
                _trayIcon.Visible = false;
            }

            UpdateVisualState();

            string msg = string.Format("{0} 已收纳 {1} 个窗口", DateTime.Now.ToString("HH:mm:ss"), res.HiddenWindowCount);
            if (res.MutedSessionCount > 0) msg += string.Format("，静音 {0} 项", res.MutedSessionCount);
            if (res.SuspendedProcessCount > 0) msg += string.Format("，暂停 {0} 项", res.SuspendedProcessCount);
            SetStatus(msg);
        }

        private void PerformRestore()
        {
            bool shouldRestoreMain = _hider.CurrentState != null && _hider.CurrentState.WasMainFormVisible;
            RestoreOperationResult res = _hider.RestoreAll();

            _trayIcon.Visible = true;

            if (shouldRestoreMain && _config.HideSelfWindow)
            {
                ShowMainWindow();
            }

            RefreshWindowList();
            UpdateVisualState();

            string msg = string.Format("{0} 已恢复 {1} 个窗口", DateTime.Now.ToString("HH:mm:ss"), res.RestoredWindowCount);
            if (res.UnmutedSessionCount > 0) msg += string.Format("，还原音频 {0} 项", res.UnmutedSessionCount);
            SetStatus(msg);
        }

        private void RefreshWindowList()
        {
            if (_hider.IsHidden)
            {
                RenderHiddenStateGrid();
                return;
            }

            Dictionary<int, ProcessNode> snapshot;
            _currentWindows = ProcessDetector.EnumerateApplicationWindows(
                _config, _steamInfo, _manualPids, _manualHwnds, _excludedHwnds, out snapshot);
            RenderWindowGrid();
            UpdateVisualState();
        }

        private static string ToDiscreetDisplayTag(WindowItem w)
        {
            if (w.IsElevatedLikely && w.IsTarget) return "需提权";
            if (!w.IsTarget)
            {
                return w.MatchTag == "已排除" ? "跳过" : string.Empty;
            }
            if (w.IsManuallySelected && !w.IsMatchedByRule) return "手动";
            if (w.MatchTag == "自定义规则" || w.MatchTag == "标题规则") return "规则";
            return "自动";
        }

        private void RenderWindowGrid()
        {
            _suppressGridEvents = true;
            try
            {
                int selectedRow = _gridWindows.CurrentRow != null ? _gridWindows.CurrentRow.Index : -1;
                int firstDisplayed = _gridWindows.FirstDisplayedScrollingRowIndex;

                _gridWindows.Rows.Clear();
                _gridWindows.Columns["Selected"].ReadOnly = false;
                _gridWindows.EmptyMessage = _filterTargetsOnly
                    ? "当前暂无已选窗口"
                    : "当前无其他可见窗口";

                for (int i = 0; i < _currentWindows.Count; i++)
                {
                    WindowItem w = _currentWindows[i];
                    if (_filterTargetsOnly && !w.IsTarget) continue;

                    string tag = ToDiscreetDisplayTag(w);
                    Bitmap ico = GetIconForPath(w.ExePath);
                    int idx = _gridWindows.Rows.Add(w.IsTarget, ico, w.Title, w.ProcessName, tag);
                    _gridWindows.Rows[idx].Tag = w;
                }

                if (firstDisplayed >= 0 && firstDisplayed < _gridWindows.Rows.Count)
                {
                    _gridWindows.FirstDisplayedScrollingRowIndex = firstDisplayed;
                }
                if (selectedRow >= 0 && selectedRow < _gridWindows.Rows.Count)
                {
                    _gridWindows.Rows[selectedRow].Selected = true;
                }
            }
            finally
            {
                _suppressGridEvents = false;
            }
            _gridWindows.Invalidate();
        }

        private void RenderHiddenStateGrid()
        {
            _suppressGridEvents = true;
            try
            {
                _gridWindows.Rows.Clear();
                _gridWindows.Columns["Selected"].ReadOnly = true;

                List<HiddenWindowRecord> hidden = _hider.CurrentState.Windows;
                for (int i = 0; i < hidden.Count; i++)
                {
                    HiddenWindowRecord r = hidden[i];
                    int idx = _gridWindows.Rows.Add(true, _defaultAppIcon, string.IsNullOrEmpty(r.Title) ? "(无标题)" : r.Title, r.ProcessName, "已收纳");
                    _gridWindows.Rows[idx].Tag = r;
                }
            }
            finally
            {
                _suppressGridEvents = false;
            }
        }

        private void UpdateVisualState()
        {
            string hk = HotkeyManager.FormatHotkey(_config.HotkeyModifiers, _config.HotkeyKey);

            if (_hider.IsHidden)
            {
                int hiddenCount = _hider.CurrentState.Windows.Count;
                _lblSummary.Text = string.Format("专注模式 · 已收纳 {0} 项", hiddenCount);
                _lblSummary.ForeColor = Theme.AccentTeal;
                _btnPrimaryToggle.Text = string.Format("恢复窗口 ({0})", hk);
                _btnPrimaryToggle.FillColor = Theme.AccentTeal;
                _btnPrimaryToggle.HoverColor = Theme.AccentTealHover;

                if (_trayToggleItem != null) _trayToggleItem.Text = string.Format("恢复窗口 ({0})", hk);
                UpdateTrayAppearance(true);
            }
            else
            {
                int targetCount = 0;
                for (int i = 0; i < _currentWindows.Count; i++)
                {
                    if (_currentWindows[i].IsTarget) targetCount++;
                }

                _lblSummary.Text = targetCount > 0
                    ? string.Format("已匹配 {0} 项 · 共 {1} 个窗口", targetCount, _currentWindows.Count)
                    : string.Format("共 {0} 个运行窗口", _currentWindows.Count);
                _lblSummary.ForeColor = Theme.TextSecondary;

                _btnPrimaryToggle.Text = string.Format("专注收纳 ({0})", hk);
                _btnPrimaryToggle.FillColor = Theme.AccentBlue;
                _btnPrimaryToggle.HoverColor = Theme.AccentBlueHover;

                if (_trayToggleItem != null) _trayToggleItem.Text = string.Format("专注收纳 ({0})", hk);
                UpdateTrayAppearance(false);
            }

            _btnPrimaryToggle.Width = Math.Max(S(142), MeasureButtonWidth(_btnPrimaryToggle.Text, Theme.FontSection, 24));
            if (_btnPrimaryToggle.Parent != null)
            {
                _btnPrimaryToggle.Location = new Point(_btnPrimaryToggle.Parent.Width - _btnPrimaryToggle.Width, S(3));
            }
            _btnPrimaryToggle.Invalidate();

            _lblStatusRight.Text = NativeMethods.IsRunAsAdministrator() ? "管理员" : "标准权限";
        }

        private void UpdateTrayAppearance(bool isFocused)
        {
            if (_trayIcon == null) return;
            if (_config.DisguiseTrayIcon)
            {
                _trayIcon.Icon = _iconMinimal;
                _trayIcon.Text = "系统服务";
                if (_trayShowItem != null) _trayShowItem.Text = "打开面板";
            }
            else
            {
                _trayIcon.Icon = isFocused ? _iconFocused : _iconReady;
                _trayIcon.Text = isFocused ? "DeskFocus (专注模式)" : "DeskFocus";
                if (_trayShowItem != null) _trayShowItem.Text = "打开工作区管理";
            }
        }

        private void OnGridDirtyStateChanged(object sender, EventArgs e)
        {
            if (_gridWindows.IsCurrentCellDirty)
            {
                _gridWindows.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void OnGridCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_suppressGridEvents || _hider.IsHidden) return;
            if (e.RowIndex < 0 || e.ColumnIndex != 0) return;

            WindowItem item = _gridWindows.Rows[e.RowIndex].Tag as WindowItem;
            if (item == null) return;

            bool isChecked = Convert.ToBoolean(_gridWindows.Rows[e.RowIndex].Cells[0].Value);
            if (isChecked)
            {
                _excludedHwnds.Remove(item.Hwnd);
                if (!item.IsMatchedByRule)
                {
                    _manualHwnds.Add(item.Hwnd);
                }
            }
            else
            {
                _manualHwnds.Remove(item.Hwnd);
                _manualPids.Remove(item.Pid);
                _excludedHwnds.Add(item.Hwnd);
            }

            RefreshWindowList();
        }

        private void OnGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex == 3)
            {
                e.CellStyle.ForeColor = Theme.TextSecondary;
            }
            else if (e.ColumnIndex == 4)
            {
                string val = e.Value as string;
                if (val == "已收纳") e.CellStyle.ForeColor = Theme.AccentTeal;
                else if (val == "自动" || val == "规则") e.CellStyle.ForeColor = Theme.AccentBlue;
                else if (val == "需提权") e.CellStyle.ForeColor = Theme.AccentWarn;
                else e.CellStyle.ForeColor = Theme.TextMuted;
            }
        }

        private void OnPresetToggleChanged(object sender, EventArgs e)
        {
            _config.EnableSteamPreset = _chkSteam.Checked;
            _config.EnableEpicPreset = _chkEpic.Checked;
            _config.EnableWeGamePreset = _chkWeGame.Checked;
            _config.EnableBattleNetPreset = _chkBattleNet.Checked;
            _config.EnableHoyoversePreset = _chkHoyoverse.Checked;
            _config.EnableRiotPreset = _chkRiot.Checked;
            _store.SaveConfig(_config);
            RefreshWindowList();
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            _config.MuteAudioOnHide = _chkMuteAudio.Checked;
            _config.SwitchToWorkWindow = _chkSwitchWork.Checked;
            _config.HideSelfWindow = _chkHideSelf.Checked;
            _config.StealthHideTrayIcon = _chkStealthTray.Checked;
            _config.DisguiseTrayIcon = _chkDisguiseTray.Checked;
            _config.SuspendGameProcesses = _chkSuspendGame.Checked;
            _config.MinimizeToTrayOnClose = _chkMinimizeOnClose.Checked;

            if (_config.StartWithWindows != _chkStartWithWindows.Checked)
            {
                bool ok = StateStore.SetStartWithWindows(_chkStartWithWindows.Checked, Application.ExecutablePath);
                if (ok)
                {
                    _config.StartWithWindows = _chkStartWithWindows.Checked;
                }
                else
                {
                    _chkStartWithWindows.Checked = _config.StartWithWindows;
                    SetStatus("开机启动配置失败");
                }
            }

            _store.SaveConfig(_config);
            UpdateTrayAppearance(_hider.IsHidden);
        }

        private void OnAddSelectedWindowToRule(object sender, EventArgs e)
        {
            if (_hider.IsHidden || _gridWindows.CurrentRow == null)
            {
                SetStatus("请先选中一个窗口");
                return;
            }
            WindowItem item = _gridWindows.CurrentRow.Tag as WindowItem;
            if (item == null) return;

            AddProcessRule(item.ProcessName);
            _excludedHwnds.Remove(item.Hwnd);
            RefreshWindowList();
        }

        private void AddProcessRule(string raw)
        {
            string norm = ProcessDetector.NormalizeProcessRuleName(raw);
            if (string.IsNullOrEmpty(norm)) return;

            for (int i = 0; i < _config.CustomProcessRules.Count; i++)
            {
                if (_config.CustomProcessRules[i].Equals(norm, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus("已存在规则：" + norm);
                    return;
                }
            }

            _config.CustomProcessRules.Add(norm);
            _store.SaveConfig(_config);
            RefreshRulesListBoxes();
            RefreshWindowList();
            SetStatus("已加入规则：" + norm);
        }

        private void OnBrowseExeRule(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择程序 (.exe)";
                dlg.Filter = "可执行程序 (*.exe)|*.exe";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    AddProcessRule(Path.GetFileNameWithoutExtension(dlg.FileName));
                }
            }
        }

        private void OnRemoveProcessRule(object sender, EventArgs e)
        {
            if (_lstProcessRules.SelectedIndex < 0) return;
            string removed = _config.CustomProcessRules[_lstProcessRules.SelectedIndex];
            _config.CustomProcessRules.RemoveAt(_lstProcessRules.SelectedIndex);
            _store.SaveConfig(_config);
            RefreshRulesListBoxes();
            RefreshWindowList();
            SetStatus("已移除：" + removed);
        }

        private void AddTitleRule(string raw)
        {
            string kw = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(kw)) return;

            for (int i = 0; i < _config.CustomTitleKeywords.Count; i++)
            {
                if (_config.CustomTitleKeywords[i].Equals(kw, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus("已存在关键词：" + kw);
                    return;
                }
            }

            _config.CustomTitleKeywords.Add(kw);
            _store.SaveConfig(_config);
            RefreshRulesListBoxes();
            RefreshWindowList();
            SetStatus("已加入关键词：" + kw);
        }

        private void OnRemoveTitleRule(object sender, EventArgs e)
        {
            if (_lstTitleRules.SelectedIndex < 0) return;
            string removed = _config.CustomTitleKeywords[_lstTitleRules.SelectedIndex];
            _config.CustomTitleKeywords.RemoveAt(_lstTitleRules.SelectedIndex);
            _store.SaveConfig(_config);
            RefreshRulesListBoxes();
            RefreshWindowList();
            SetStatus("已移除：" + removed);
        }

        private void RefreshRulesListBoxes()
        {
            _lstProcessRules.Items.Clear();
            for (int i = 0; i < _config.CustomProcessRules.Count; i++)
            {
                _lstProcessRules.Items.Add(_config.CustomProcessRules[i] + ".exe");
            }

            _lstTitleRules.Items.Clear();
            for (int i = 0; i < _config.CustomTitleKeywords.Count; i++)
            {
                _lstTitleRules.Items.Add(_config.CustomTitleKeywords[i]);
            }
        }

        private void UpdateSteamInfoLabel()
        {
            if (_steamInfo.LibraryPaths.Count == 0)
            {
                _lblSteamLibs.Text = "关联目录: 自动按进程树追踪";
            }
            else
            {
                _lblSteamLibs.Text = "关联目录: " + string.Join(" ; ", _steamInfo.LibraryPaths.ToArray());
            }
        }

        private void OnRestartAsAdmin(object sender, EventArgs e)
        {
            if (_hider.IsHidden)
            {
                _hider.RestoreAll();
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                ExitApplicationSafely();
            }
            catch
            {
                SetStatus("已取消管理员启动");
            }
        }

        private Bitmap GetIconForPath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return _defaultAppIcon;
            Bitmap cached;
            if (_iconCache.TryGetValue(exePath, out cached)) return cached;

            try
            {
                if (File.Exists(exePath))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (ico != null)
                        {
                            int sz = S(16);
                            Bitmap bmp = new Bitmap(ico.ToBitmap(), new Size(sz, sz));
                            _iconCache[exePath] = bmp;
                            return bmp;
                        }
                    }
                }
            }
            catch
            {
            }

            _iconCache[exePath] = _defaultAppIcon;
            return _defaultAppIcon;
        }

        private Bitmap CreateDefaultAppGlyph()
        {
            int sz = S(16);
            Bitmap bmp = new Bitmap(sz, sz);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(Theme.BorderControl))
                using (GraphicsPath p = Theme.CreateRoundedRect(new Rectangle(S(2), S(2), sz - S(4), sz - S(4)), S(3)))
                {
                    g.FillPath(b, p);
                }
            }
            return bmp;
        }

        private void ShowMainWindow()
        {
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            NativeMethods.ForceForegroundWindow(Handle);
            RefreshWindowList();
        }

        private void SetStatus(string text)
        {
            if (_lblStatusLeft != null)
            {
                _lblStatusLeft.Text = text;
            }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (_hider.IsHidden)
            {
                _hider.RestoreAll();
            }
        }

        private void ExitApplicationSafely()
        {
            _isExiting = true;
            if (_hider.IsHidden)
            {
                _hider.RestoreAll();
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
            }
            Close();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting && e.CloseReason == CloseReason.UserClosing && _config.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }

            if (_hider.IsHidden)
            {
                _hider.RestoreAll();
            }

            SystemEvents.SessionEnding -= OnSessionEnding;
            _hotkeyManager.Dispose();
            if (_refreshTimer != null) _refreshTimer.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            base.OnFormClosing(e);
        }
    }
}
