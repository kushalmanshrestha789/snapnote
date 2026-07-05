using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.VisualBasic;

// snapnote.cs — full GUI desktop application for Windows.
// Compile with: windows\build-snapnote.ps1

static class NativeMethods
{
    [DllImport("uxtheme.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int SetWindowTheme(IntPtr hWnd, string subApp, string subIdList);
}

// ================================================================
// SHARED THEME — single source of truth for colors used across
// SnapnoteForm, SettingsForm, FolderPickerDialog, and custom controls.
// ================================================================
internal static class Theme
{
    public static readonly Color Bg          = Color.FromArgb(30, 30, 46);
    public static readonly Color Surface     = Color.FromArgb(42, 42, 62);
    public static readonly Color Border      = Color.FromArgb(58, 58, 78);
    public static readonly Color Accent      = Color.FromArgb(99, 102, 241);
    public static readonly Color AccentHover = Color.FromArgb(129, 132, 255);
    public static readonly Color Text        = Color.FromArgb(224, 224, 224);
    public static readonly Color TextDim     = Color.FromArgb(144, 144, 160);
    public static readonly Color Card        = Color.FromArgb(50, 50, 72);
    public static readonly Color TitleBar    = Color.FromArgb(24, 24, 38);
    public static readonly Color LogBg       = Color.FromArgb(18, 18, 30);
    public static readonly Color ComboBg     = Color.FromArgb(35, 35, 55);
    public static readonly Color RecentBg    = Color.FromArgb(38, 38, 58);
    public static readonly Color ButtonHover = Color.FromArgb(60, 60, 85);
    public static readonly Color CloseHover  = Color.FromArgb(196, 43, 56);

    // Log accent colors
    public static readonly Color LogError   = Color.FromArgb(255, 80, 80);
    public static readonly Color LogOk      = Color.FromArgb(80, 255, 80);
    public static readonly Color LogWarn    = Color.FromArgb(255, 255, 100);
    public static readonly Color LogInfo    = Color.FromArgb(100, 200, 255);

    // Folder label accents
    public static readonly Color FolderRoot = Color.FromArgb(120, 120, 120);
    public static readonly Color FolderHit  = Color.FromArgb(0, 140, 0);
}

// ================================================================
// LAYOUT CONSTANTS — replace scattered magic numbers
// ================================================================
internal static class Sizing
{
    // Window chrome
    public const int BorderWidth      = 4;
    public const int TitleBarHeight   = 36;
    public const int PickerTitleH     = 34;
    public const int TitleBtnSize     = 46;

    // Splitter
    public const int SplitPanel1Min   = 150;
    public const int SplitPanel2Min   = 300;
    public const int SplitDefaultDist = 270;

    // Padding / spacing
    public const int PadSection       = 14;
    public const int PadDefault       = 16;
    public const int PadTight         = 8;
    public const int PadMicro         = 4;
    public const int PadInner         = 2;

    // Heights
    public const int HSectionLabel    = 22;
    public const int HCombo           = 32;
    public const int HComboCompact    = 28;
    public const int HBtn             = 28;
    public const int HBtnPrimary      = 48;
    public const int HStats           = 26;
    public const int HTab             = 34;
    public const int HTabBar          = 34;
    public const int HRecent          = 70;
    public const int HActivityHdr     = 20;
    public const int HActivityClear   = 18;

    // Widths
    public const int WBtnOpen         = 100;
    public const int WBtnRefresh      = 80;
    public const int WBtnSettings     = 80;
    public const int WBtnNewFolder    = 32;
    public const int WTab             = 100;
    public const int WBtnClear        = 40;

    // Truncation / limits
    public const int ClipPreviewMax   = 2000;
    public const int PickerPreviewMax = 1000;
    public const int SuggestionMax    = 3000;
    public const int TitleGenMax      = 4000;
    public const int TitleMax         = 40;
    public const int ActivityLogMax   = 200;
    public const int RecentMax        = 20;
}

static class SnapnoteApp
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SnapnoteForm());
    }
}

class SnapnoteForm : Form
{
    // ================================================================
    // WIN32 — HOTKEY + WINDOW MANAGEMENT
    // ================================================================
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_Y = 0x59;
    private const uint VK_D = 0x44;
    private const int HOTKEY_ID = 1;
    private const int HOTKEY_ID_TURNOFF = 2;
    private const int SC_MONITORPOWER = 0xF170;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HT_CAPTION = 2;
    private const int HT_LEFT = 10;
    private const int HT_RIGHT = 11;
    private const int HT_TOP = 12;
    private const int HT_TOPLEFT = 13;
    private const int HT_TOPRIGHT = 14;
    private const int HT_BOTTOM = 15;
    private const int HT_BOTTOMLEFT = 16;
    private const int HT_BOTTOMRIGHT = 17;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int SC_MAXIMIZE = 0xF030;
    private const int WM_GETMINMAXINFO = 0x0024;

    // Convenience aliases to the shared layout / theme constants
    private const int BORDER_WIDTH = Sizing.BorderWidth;
    private const int TITLE_BAR_HEIGHT = Sizing.TitleBarHeight;

    // ================================================================
    // PATHS
    // ================================================================
    private string _userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string ConfigPath { get { return Path.Combine(_userProfile, ".config", "snapnote", "config.json"); } }

    // ================================================================
    // CONFIG STATE
    // ================================================================
    internal List<string> _apiKeys = new List<string>();
    internal string _apiUrl = "https://ollama.com/api/chat";
    internal string _model = "gpt-oss:120b";
    internal string _vaultPath = Path.Combine("P:", "Obsidian_records", "OBSI_records", "snapnotes");
    internal string _provider = "ollama";
    internal string VaultPath { get { return _vaultPath; } }

    // ================================================================
    // GUI CONTROLS
    // ================================================================
    private NotifyIcon _tray;
    private HotkeyListener _hotkeyWindow;
    private bool _capturing;
    private bool _darkMode;
    private List<string> _recentCaptures = new List<string>();
    private Rectangle _titleBarRect;
    private Rectangle _closeBtnRect, _maxBtnRect, _minBtnRect;
    private bool _closeHover, _maxHover, _minHover;

    // The single source of truth for the active destination folder. All
    // sidebar/combo/log updates should go through SetCurrentFolder().
    private string _currentFolder = "Vault Root";
    internal const string RootFolderName = "Vault Root";

    // Left panel
    private AccentButton _captureBtn;
    private Button _openVaultBtn;
    private ComboBox _folderCombo, _formatCombo;
    private Label _suggestedFolder;
    private Label _confidenceBadge;
    private ListBox _recentList;

    // Right panel
    private Button[] _tabButtons;
    private Panel[] _tabPanels;
    private int _activeTab;
    private TextBox _clipPreview;
    private Label _statsLabel;
    private RichTextBox _activityLog;
    private TextBox _aiOutputBox, _keywordsBox;

    // Status strip
    private ToolStripStatusLabel _statusLabel, _vaultStatusLabel;

    private WebBrowser _markdownBrowser;

    public SnapnoteForm()
    {
        // --- Window ---
        Text = "snapnote";
        Size = new Size(950, 620);
        MinimumSize = new Size(750, 480);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Minimized;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Theme.Bg;
        KeyPreview = true;
        KeyDown += OnKeyDown;
        FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { Hide(); e.Cancel = true; } };

        // Double buffer to eliminate flicker
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

        // App icon (16x16 drawn via GDI+)
        using (var bmp = new Bitmap(16, 16))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Accent);
                g.FillRectangle(Brushes.White, 2, 2, 12, 12);
                using (var pen = new Pen(Theme.Accent, 2))
                {
                    g.DrawLine(pen, 4, 8, 7, 11);
                    g.DrawLine(pen, 7, 11, 12, 5);
                }
            }
            Icon = Icon.FromHandle(bmp.GetHicon());
        }

        // --- Tray ---
        _tray = new NotifyIcon();
        _tray.Icon = SystemIcons.Application;
        _tray.Text = "snapnote";
        _tray.Visible = true;
        _tray.DoubleClick += (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show snapnote", null, (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
        menu.Items.Add("Capture Now", null, (s, e) => CaptureAndSave());
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (s, e) => { _tray.Visible = false; Application.Exit(); });
        _tray.ContextMenuStrip = menu;

        // --- Build UI ---
        Padding = new Padding(BORDER_WIDTH, TITLE_BAR_HEIGHT, BORDER_WIDTH, 0);
        BuildUI();
        LoadConfig();
        LoadFolders();
        RegisterHotkey();

        // Ensure vault directory exists; migrate old files
        try
        {
            if (!Directory.Exists(VaultPath)) Directory.CreateDirectory(VaultPath);
            var oldVault = Path.Combine(_userProfile, "Work", "personal_notes", "snapnotes");
            if (Directory.Exists(oldVault) && oldVault != VaultPath)
            {
                foreach (var f in Directory.GetFiles(oldVault, "*.md"))
                {
                    var dest = Path.Combine(VaultPath, Path.GetFileName(f));
                    if (!File.Exists(dest)) File.Move(f, dest);
                }
            }
        }
        catch { }

            AddEvent("snapnote started");
            AddEvent("Vault: " + VaultPath);
            _statusLabel.Text = "Ready";
            _vaultStatusLabel.Text = "Vault: OBSI_records/snapnotes";
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Apply dark scrollbars once handles are created
        if (_activityLog != null && _activityLog.IsHandleCreated)
            TryDarkScrollbar(_activityLog);
    }

    // ================================================================
    // CUSTOM WINDOW CHROME (borderless drag + resize + title bar)
    // ================================================================
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            var pos = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));

            if (pos.Y < BORDER_WIDTH && pos.X < BORDER_WIDTH) { m.Result = (IntPtr)HT_TOPLEFT; return; }
            if (pos.Y < BORDER_WIDTH && pos.X > Width - BORDER_WIDTH) { m.Result = (IntPtr)HT_TOPRIGHT; return; }
            if (pos.Y > Height - BORDER_WIDTH && pos.X < BORDER_WIDTH) { m.Result = (IntPtr)HT_BOTTOMLEFT; return; }
            if (pos.Y > Height - BORDER_WIDTH && pos.X > Width - BORDER_WIDTH) { m.Result = (IntPtr)HT_BOTTOMRIGHT; return; }
            if (pos.Y < BORDER_WIDTH) { m.Result = (IntPtr)HT_TOP; return; }
            if (pos.Y > Height - BORDER_WIDTH) { m.Result = (IntPtr)HT_BOTTOM; return; }
            if (pos.X < BORDER_WIDTH) { m.Result = (IntPtr)HT_LEFT; return; }
            if (pos.X > Width - BORDER_WIDTH) { m.Result = (IntPtr)HT_RIGHT; return; }

            // Title bar dragging
            if (pos.Y < TITLE_BAR_HEIGHT)
            {
            // Check window control buttons — return HTCLIENT so form receives click events
            if (_closeBtnRect.Contains(pos) || _maxBtnRect.Contains(pos) || _minBtnRect.Contains(pos))
            {
                m.Result = (IntPtr)1; // HTCLIENT — let Form.OnMouseClick process it
                return;
            }
                m.Result = (IntPtr)HT_CAPTION;
                return;
            }

            base.WndProc(ref m);
            return;
        }

        if (m.Msg == WM_GETMINMAXINFO)
        {
            var mm = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
            mm.ptMinTrackSize.x = MinimumSize.Width;
            mm.ptMinTrackSize.y = MinimumSize.Height;
            Marshal.StructureToPtr(mm, m.LParam, false);
            return;
        }

        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        DrawTitleBar(e.Graphics);
    }

    void DrawTitleBar(Graphics g)
    {
        _titleBarRect = new Rectangle(0, 0, Width, TITLE_BAR_HEIGHT);

        // Background
        using (var bg = new SolidBrush(Theme.TitleBar))
            g.FillRectangle(bg, _titleBarRect);

        // Bottom border
        using (var pen = new Pen(Theme.Border))
            g.DrawLine(pen, 0, TITLE_BAR_HEIGHT - 1, Width, TITLE_BAR_HEIGHT - 1);

        // App icon + title
        var titleFont = Font;
        using (var brush = new SolidBrush(Theme.Text))
            g.DrawString("\u25a0  snapnote", titleFont, brush, 14, 9);

        // Window controls
        var btnSize = 46;
        var btnY = 0;
        _closeBtnRect = new Rectangle(Width - btnSize, btnY, btnSize, TITLE_BAR_HEIGHT);
        _maxBtnRect = new Rectangle(Width - btnSize * 2, btnY, btnSize, TITLE_BAR_HEIGHT);
        _minBtnRect = new Rectangle(Width - btnSize * 3, btnY, btnSize, TITLE_BAR_HEIGHT);

        // Min
        var minClr = _minHover ? Color.FromArgb(50, 50, 70) : Color.Transparent;
        using (var b = new SolidBrush(minClr)) g.FillRectangle(b, _minBtnRect);
        using (var pen = new Pen(Theme.TextDim)) { g.DrawLine(pen, _minBtnRect.X + 16, _minBtnRect.Y + 24, _minBtnRect.X + 30, _minBtnRect.Y + 24); }

        // Max
        var maxClr = _maxHover ? Color.FromArgb(50, 50, 70) : Color.Transparent;
        using (var b = new SolidBrush(maxClr)) g.FillRectangle(b, _maxBtnRect);
        g.DrawRectangle(new Pen(Theme.TextDim), _maxBtnRect.X + 15, _maxBtnRect.Y + 12, 16, 13);

        // Close
        var closeClr = _closeHover ? Theme.CloseHover : Color.Transparent;
        using (var b = new SolidBrush(closeClr)) g.FillRectangle(b, _closeBtnRect);
        using (var pen = new Pen(_closeHover ? Color.White : Theme.TextDim, 1.5f))
        {
            g.DrawLine(pen, _closeBtnRect.X + 16, _closeBtnRect.Y + 12, _closeBtnRect.X + 30, _closeBtnRect.Y + 24);
            g.DrawLine(pen, _closeBtnRect.X + 30, _closeBtnRect.Y + 12, _closeBtnRect.X + 16, _closeBtnRect.Y + 24);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _closeHover = _closeBtnRect.Contains(e.Location);
        _maxHover = _maxBtnRect.Contains(e.Location);
        _minHover = _minBtnRect.Contains(e.Location);
        Invalidate(new Region(_closeBtnRect)); Invalidate(new Region(_maxBtnRect)); Invalidate(new Region(_minBtnRect));
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_closeBtnRect.Contains(e.Location)) { _tray.Icon = null; _tray.Visible = false; Application.Exit(); }
        else if (_maxBtnRect.Contains(e.Location))
        {
            if (WindowState == FormWindowState.Maximized)
                WindowState = FormWindowState.Normal;
            else
                WindowState = FormWindowState.Maximized;
        }
        else if (_minBtnRect.Contains(e.Location))
            WindowState = FormWindowState.Minimized;
        base.OnMouseClick(e);
    }

    // ================================================================
    // UI BUILDING (dark slate theme, GDI+ custom drawing)
    // ================================================================
    void BuildUI()
    {
        // --- Split container (main canvas) ---
        // SplitterDistance / Panel*MinSize are set after the form has a final
        // Width — earlier assignment throws InvalidOperationException when the
        // form is constructed at default (small) width before being sized.
        var split = new SplitContainer();
        split.Dock = DockStyle.Fill;
        split.SplitterWidth = 1;
        split.BackColor = Theme.Border;
        split.ForeColor = Theme.Text;
        Controls.Add(split);
        Load += (s3, e3) => ApplySplitLayout(split);
        Resize += (s3, e3) => ApplySplitLayout(split);

        // =================== LEFT SIDEBAR ===================
        var left = new TableLayoutPanel();
        left.Dock = DockStyle.Fill;
        left.Padding = new Padding(16, 14, 16, 14);
        left.ColumnCount = 1;
        left.RowCount = 12;
        left.BackColor = Theme.Surface;

        // Row 0: Section label
        left.Controls.Add(ThemeLabel("CAPTURE", true), 0, 0);

        // Row 1: Primary action — Capture Now
        _captureBtn = new AccentButton
        {
            Text = "Capture Now  (Alt+Y)",
            Height = 48,
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            ForeColor = Color.White,
            AccentColor = Theme.Accent,
            AccentHoverColor = Theme.AccentHover,
            Dock = DockStyle.Fill,
        };
        _captureBtn.Click += (s, e) => CaptureAndSave();
        left.Controls.Add(_captureBtn, 0, 1);

        // Row 2: Folder suggestion + confidence badge
        var suggestRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Height = 32 };
        _suggestedFolder = new Label
        {
            Text = "\U0001f4c1  —",
            ForeColor = Theme.TextDim,
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            Dock = DockStyle.Fill,
            Padding = new Padding(2, 6, 2, 2)
        };
        suggestRow.Controls.Add(_suggestedFolder, 0, 0);
        _confidenceBadge = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Right,
            AutoSize = true,
            Padding = new Padding(4, 2, 4, 2)
        };
        suggestRow.Controls.Add(_confidenceBadge, 1, 0);
        left.Controls.Add(suggestRow, 0, 2);

        // Row 3: spacer
        left.Controls.Add(new Label { Height = 4 }, 0, 3);

        // Row 4: Destination
        left.Controls.Add(ThemeLabel("DESTINATION", false), 0, 4);

        // Row 5: Folder combo (DropDownList to avoid white edit box)
        var folderRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Height = 32 };
        _folderCombo = DarkCombo();
        _folderCombo.Height = 32;
        _folderCombo.Items.Add(RootFolderName);
        _folderCombo.SelectedIndex = 0;
        folderRow.Controls.Add(_folderCombo, 0, 0);
        var newFolderBtn = FlatBtn("+", 32);
        newFolderBtn.Height = 32;
        newFolderBtn.Font = new Font("Segoe UI", 14, FontStyle.Regular);
        newFolderBtn.Margin = new Padding(4, 0, 0, 0);
        newFolderBtn.Padding = new Padding(0, 2, 0, 0);
        newFolderBtn.Click += (s, e) => PromptCreateFolder(_folderCombo, VaultPath, AddEvent);
        folderRow.Controls.Add(newFolderBtn, 1, 0);
        left.Controls.Add(folderRow, 0, 5);

        // Row 6: Action buttons row with hover effects
        var actionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 34, WrapContents = false };
        _openVaultBtn = FlatBtn("Open Vault", 100);
        _openVaultBtn.Click += (s, e) => OpenVault();
        var refreshBtn = FlatBtn("Refresh", 80);
        refreshBtn.Click += (s, e) => LoadFolders();
        var settingsBtn = FlatBtn("Settings", 80);
        settingsBtn.Click += (s, e) => ShowSettings();
        actionRow.Controls.Add(_openVaultBtn);
        actionRow.Controls.Add(refreshBtn);
        actionRow.Controls.Add(settingsBtn);
        left.Controls.Add(actionRow, 0, 6);

        // Row 7: Output format
        left.Controls.Add(ThemeLabel("OUTPUT FORMAT", false), 0, 7);

        // Row 8: Format combo
        _formatCombo = DarkCombo();
        _formatCombo.Height = 28;
        _formatCombo.Items.Add("Raw — save clipboard as-is");
        _formatCombo.Items.Add("Atomic — AI study guide");
        _formatCombo.Items.Add("Summary — AI summary");
        _formatCombo.SelectedIndex = 0;
        var formatTip = new ToolTip();
        formatTip.SetToolTip(_formatCombo, "Raw: save exactly as copied\nAtomic: AI-generated study guide\nSummary: AI concise summary");
        left.Controls.Add(_formatCombo, 0, 8);

        // Row 9: Recent
        left.Controls.Add(ThemeLabel("RECENT", false), 0, 9);

        // Row 10: Recent list
        _recentList = new ListBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9),
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            Height = 70,
            BackColor = Theme.RecentBg,
            ForeColor = Theme.TextDim
        };
        left.Controls.Add(_recentList, 0, 10);

        // Row 11: Shortcuts
        split.Panel1.Controls.Add(left);

        // =================== RIGHT PANEL ===================
        var right = new TableLayoutPanel();
        right.Dock = DockStyle.Fill;
        right.Padding = new Padding(0);
        right.ColumnCount = 1;
        right.RowCount = 2;
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
        right.BackColor = Theme.Bg;

        // Top: custom tab bar (buttons + panels, no native TabControl)
        var tabArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Bg };

        // Tab bar: horizontal row of buttons
        var tabBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 34,
            BackColor = Theme.TitleBar,
            Padding = new Padding(8, 0, 0, 0),
            WrapContents = false
        };
        var tabNames = new[] { "Clipboard", "AI Output", "Preview" };
        _tabButtons = new Button[3];
        _tabPanels = new Panel[3];
        for (int i = 0; i < 3; i++)
        {
            var idx = i;
            _tabButtons[i] = new TabButton
            {
                Text = tabNames[i],
                ForeColor = i == 0 ? Color.White : Color.FromArgb(139, 139, 159),
                Font = new Font("Segoe UI", 9.5f, i == 0 ? FontStyle.Bold : FontStyle.Regular),
                Height = Sizing.HTabBar,
                Width = Sizing.WTab,
                Cursor = Cursors.Hand,
                Tag = idx,
            };
            _tabButtons[i].Click += (s, e) => SwitchTab(idx);
            tabBar.Controls.Add(_tabButtons[i]);
        }
        tabArea.Controls.Add(tabBar, 0, 0);

        // Tab content panels (only one visible at a time)
        var tabContent = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(0) };

        // Panel 0: Clipboard
        _tabPanels[0] = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(14) };
        var clipInner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        clipInner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        clipInner.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        _clipPreview = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        TryDarkScrollbar(_clipPreview);
        clipInner.Controls.Add(_clipPreview, 0, 0);
        _statsLabel = new Label
        {
            Text = "",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Theme.TextDim,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(2, 4, 2, 2)
        };
        clipInner.Controls.Add(_statsLabel, 0, 1);
        _tabPanels[0].Controls.Add(clipInner);
        tabContent.Controls.Add(_tabPanels[0]);

        // Panel 1: AI Output
        _tabPanels[1] = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(14), Visible = false };
        var aiLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(0) };
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        aiLayout.Controls.Add(new Label { Text = "Title / Content:", Font = new Font("Segoe UI", 9), ForeColor = Theme.TextDim }, 0, 0);
        aiLayout.SetColumnSpan(aiLayout.Controls[aiLayout.Controls.Count - 1], 2);
        _aiOutputBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        TryDarkScrollbar(_aiOutputBox);
        aiLayout.Controls.Add(_aiOutputBox, 0, 1);
        aiLayout.SetColumnSpan(_aiOutputBox, 2);
        aiLayout.Controls.Add(new Label { Text = "Keywords / Tags:", Font = new Font("Segoe UI", 9), ForeColor = Theme.TextDim }, 0, 2);
        _keywordsBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None,
            Height = 60
        };
        TryDarkScrollbar(_keywordsBox);
        aiLayout.Controls.Add(_keywordsBox, 1, 2);
        _tabPanels[1].Controls.Add(aiLayout);
        tabContent.Controls.Add(_tabPanels[1]);

        // Panel 2: Preview
        _tabPanels[2] = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(14), Visible = false };
        var webBrowser = new WebBrowser { Dock = DockStyle.Fill, ScrollBarsEnabled = true };
        webBrowser.DocumentText = "<html><body style='background:#2a2a3e;color:#e0e0e0;font-family:Segoe UI;padding:20px'><p>Preview appears here after capture.</p></body></html>";
        _tabPanels[2].Controls.Add(webBrowser);
        _markdownBrowser = webBrowser;
        tabContent.Controls.Add(_tabPanels[2]);

        tabArea.Controls.Add(tabContent, 0, 1);
        tabArea.SetRowSpan(tabContent, 1);
        right.Controls.Add(tabArea, 0, 0);

        // Bottom: Activity log
        var activityWrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        activityWrap.BackColor = Color.FromArgb(22, 22, 36);
        activityWrap.Padding = new Padding(12, 6, 12, 6);
        var activityHeaderRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 20, WrapContents = false, BackColor = Color.Transparent };
        var activityHeader = new Label
        {
            Text = "ACTIVITY",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Theme.TextDim,
            Height = 18,
            AutoSize = true
        };
        activityHeaderRow.Controls.Add(activityHeader);
        var clearLogBtn = new SecondaryButton
        {
            Text = "Clear",
            Font = new Font("Segoe UI", 7.5f),
            ForeColor = Color.FromArgb(100, 100, 120),
            BaseColor = Color.Transparent,
            HoverColor = Color.FromArgb(50, 50, 70),
            BorderColor = Color.Transparent,
            Height = Sizing.HActivityClear,
            Width = Sizing.WBtnClear,
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0),
        };
        clearLogBtn.Click += (s, e) => { _activityLog.Clear(); AddEvent("Log cleared"); };
        activityHeaderRow.Controls.Add(clearLogBtn);
        activityWrap.Controls.Add(activityHeaderRow, 0, 0);
        _activityLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9),
            BackColor = Theme.LogBg,
            ForeColor = Color.FromArgb(0, 200, 0),
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            WordWrap = true
        };
        _activityLog.HandleCreated += (s, e) => TryDarkScrollbar(_activityLog);
        activityWrap.Controls.Add(_activityLog, 0, 1);
        right.Controls.Add(activityWrap, 0, 1);

        split.Panel2.Controls.Add(right);

        // --- Status strip (dark) ---
        var strip = new StatusStrip();
        strip.BackColor = Theme.TitleBar;
        strip.ForeColor = Theme.TextDim;
        _statusLabel = new ToolStripStatusLabel { Text = "Ready", ForeColor = Theme.TextDim };
        _vaultStatusLabel = new ToolStripStatusLabel { Text = "", Spring = true, TextAlign = ContentAlignment.MiddleRight, ForeColor = Theme.TextDim };
        strip.Items.Add(_statusLabel);
        strip.Items.Add(_vaultStatusLabel);
        Controls.Add(strip);
        strip.SendToBack();
    }

    Label ThemeLabel(string text, bool isMain)
    {
        return new Label
        {
            Text = text,
            Font = new Font("Segoe UI", isMain ? 9.5f : 8.5f, isMain ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = isMain ? Theme.Accent : Theme.TextDim,
            Height = 22,
            Padding = new Padding(0, isMain ? 4 : 2, 0, 2)
        };
    }

    void SwitchTab(int idx)
    {
        _activeTab = idx;
        for (int i = 0; i < 3; i++)
        {
            _tabPanels[i].Visible = i == idx;
            _tabButtons[i].ForeColor = i == idx ? Color.White : Color.FromArgb(139, 139, 159);
            _tabButtons[i].Font = new Font("Segoe UI", 9.5f, i == idx ? FontStyle.Bold : FontStyle.Regular);
            _tabButtons[i].Invalidate();
        }
    }

    void TryDarkScrollbar(Control ctl)
    {
        try { NativeMethods.SetWindowTheme(ctl.Handle, "DarkMode_Explorer", null); } catch { }
    }

    // Single source of truth for the active destination folder. Updates the
    // suggested-folder label, the destination combo, and clears the
    // confidence badge atomically. Anything that mutates "what folder are we
    // saving to right now" should call this.
    void SetCurrentFolder(string folder, bool showConfidenceColor = false)
    {
        if (string.IsNullOrWhiteSpace(folder)) folder = RootFolderName;
        _currentFolder = folder;
        if (_suggestedFolder != null)
        {
            _suggestedFolder.Text = "📁  " + folder;
            _suggestedFolder.ForeColor = showConfidenceColor && folder != RootFolderName
                ? Theme.FolderHit
                : (folder == RootFolderName ? Theme.FolderRoot : Theme.Text);
        }
        if (_confidenceBadge != null) _confidenceBadge.Text = "";
        if (_folderCombo != null)
        {
            var idx = _folderCombo.FindStringExact(folder);
            if (idx >= 0) _folderCombo.SelectedIndex = idx;
        }
    }

    // Prompt the user to create a new subfolder under vaultPath. Validates
    // against the reserved root name, refuses duplicates, creates the
    // directory, and inserts the new entry at index 1 of the combo (right
    // after the root). Shared by the main-form "+" button and the folder
    // picker dialog — the dialog passes a callback for "log this" since
    // it doesn't own the activity log.
    internal static void PromptCreateFolder(ComboBox combo, string vaultPath, Action<string> log)
    {
        string newName = Microsoft.VisualBasic.Interaction.InputBox(
            "New folder name:", "Create Folder", "", -1, -1);
        if (string.IsNullOrWhiteSpace(newName)) return;
        newName = newName.Trim();
        if (newName.Equals(RootFolderName, StringComparison.OrdinalIgnoreCase))
        {
            log("ERROR: Cannot use reserved name '" + RootFolderName + "'");
            return;
        }
        string fullPath = Path.Combine(vaultPath, newName);
        if (Directory.Exists(fullPath))
        {
            log("ERROR: Folder already exists: " + newName);
            return;
        }
        try
        {
            Directory.CreateDirectory(fullPath);
            int insertAt = combo.Items.Count > 0 && combo.Items[0].ToString() == RootFolderName
                ? 1 : combo.Items.Count;
            combo.Items.Insert(insertAt, newName);
            var idx = combo.FindStringExact(newName);
            if (idx >= 0) combo.SelectedIndex = idx;
            log("Created folder: " + newName);
        }
        catch (Exception ex)
        {
            log("ERROR: Failed to create folder: " + ex.Message);
        }
    }

    // Single entry point for splitter sizing — called from Load (after the
    // form has a final Width) and Resize (when the user drags the edge).
    // Guards against InvalidOperationException, negative widths, and the
    // Resize handler recursively clobbering a good position.
    static void ApplySplitLayout(SplitContainer sc)
    {
        try
        {
            if (sc.Width <= 0) return;

            // Min sizes first, clamped so they can never exceed the form width
            var p1 = Math.Min(Sizing.SplitPanel1Min, sc.Width - 1);
            var p2 = Math.Min(Sizing.SplitPanel2Min, sc.Width - p1 - 1);
            sc.Panel1MinSize = p1;
            sc.Panel2MinSize = p2;

            // Default distance; fall back to current value if Width is too small.
            if (sc.Width > p1 + p2)
                sc.SplitterDistance = Sizing.SplitDefaultDist;
        }
        catch
        {
            // Some .NET versions throw on the first Layout pass; the next
            // Resize will retry, so swallowing here is safe.
        }
    }

    Button FlatBtn(string text, int width)
    {
        // Returns an owner-drawn SecondaryButton — full GDI+ paint, no reliance
        // on FlatStyle.Flat + FlatAppearance (which can leak a focus rectangle
        // on theme/high-contrast pass). Theme parity with AccentButton.
        var btn = new SecondaryButton
        {
            Text = text,
            Width = width,
            Height = Sizing.HBtn,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
        };
        return btn;
    }

    ComboBox DarkCombo()
    {
        var cb = new ComboBox
        {
            DrawMode = DrawMode.OwnerDrawFixed,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            ItemHeight = 22
        };
        cb.HandleCreated += (s, e) => TryDarkScrollbar(cb);
        cb.DrawItem += (s, e) =>
        {
            if (e.Index < 0) return;
            e.DrawBackground();
            using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Accent : Color.Transparent))
                e.Graphics.FillRectangle(b, e.Bounds);
            var txt = cb.Items[e.Index].ToString();
            TextRenderer.DrawText(e.Graphics, txt, Font, e.Bounds, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        // Custom paint for dropdown arrow via WndProc subclass
        return cb;
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O) { OpenVault(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.Q) { _tray.Visible = false; Application.Exit(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.Oemcomma) { ShowSettings(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.D) { ToggleDarkMode(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.K) { ShowCommandPalette(); e.SuppressKeyPress = true; }
    }

    void OpenVault()
    {
        var obsidian = @"C:\Users\Admin\AppData\Local\Programs\Obsidian\Obsidian.exe";

        if (File.Exists(obsidian))
        {
            try
            {
                // VaultPath = snapnotes subfolder; vault root is parent
                var vaultRoot = Directory.GetParent(VaultPath).FullName;
                Process.Start(obsidian, "--disable-gpu --no-sandbox \"" + vaultRoot + "\"");
                AddEvent("Opened Obsidian vault");
                return;
            }
            catch (Exception ex) { AddEvent("Obsidian launch error: " + ex.Message); }
        }

        // Fallback: open folder in Explorer
        try { Process.Start(VaultPath); } catch (Exception ex) { AddEvent("Open vault error: " + ex.Message); }
    }

    void ShowSettings()
    {
        using (var dlg = new SettingsForm(this))
            dlg.ShowDialog(this);
    }

    // ================================================================
    // HOTKEY
    // ================================================================
    void RegisterHotkey()
    {
        _hotkeyWindow = new HotkeyListener();
        _hotkeyWindow.HotkeyPressed += (id) => BeginInvoke((Action)(() =>
        {
            if (id == HOTKEY_ID)
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
                TopMost = true;
                TopMost = false;
                CaptureAndSave();
            }
            else if (id == HOTKEY_ID_TURNOFF)
            {
                SendMessage((IntPtr)0xFFFF, WM_SYSCOMMAND, (IntPtr)SC_MONITORPOWER, (IntPtr)2);
            }
        }));
        var cp = new CreateParams { Caption = "snapnote-hotkey", ExStyle = 0x80 };
        _hotkeyWindow.CreateHandle(cp);

        if (RegisterHotKey(_hotkeyWindow.Handle, HOTKEY_ID, MOD_ALT | MOD_NOREPEAT, VK_Y))
        {
            AddEvent("Hotkey registered (Alt+Y)");
            _tray.ShowBalloonTip(2000, "snapnote", "Alt+Y active. Click tray icon to open.", ToolTipIcon.Info);
        }
        else
        {
            AddEvent("ERROR: Alt+Y hotkey registration failed — another app may have it");
            _tray.ShowBalloonTip(5000, "snapnote", "Failed to register Alt+Y.", ToolTipIcon.Error);
        }

        if (RegisterHotKey(_hotkeyWindow.Handle, HOTKEY_ID_TURNOFF, MOD_ALT | MOD_NOREPEAT, VK_D))
        {
            AddEvent("Hotkey registered (Alt+D) — turn off screen");
        }
        else
        {
            AddEvent("ERROR: Alt+D hotkey registration failed");
        }
    }

    class HotkeyListener : NativeWindow
    {
        public event Action<int> HotkeyPressed;
        private const int WM_HOTKEY = 0x0312;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                if (HotkeyPressed != null)
                    HotkeyPressed((int)m.WParam);
            }
            base.WndProc(ref m);
        }

        ~HotkeyListener()
        {
            DestroyHandle();
        }
    }

    // ================================================================
    // CONFIG
    // ================================================================
    void LoadConfig()
    {
        if (!File.Exists(ConfigPath))
        {
            AddEvent("No config.json — using defaults");
            return;
        }

        try
        {
            var json = File.ReadAllText(ConfigPath, Encoding.UTF8);

            var keysMatch = Regex.Match(json, "\"api_keys\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (keysMatch.Success)
            {
                _apiKeys.Clear();
                var keysPart = keysMatch.Groups[1].Value;
                foreach (Match m in Regex.Matches(keysPart, "\"([^\"]*)\""))
                    _apiKeys.Add(m.Groups[1].Value);
            }

            var modelMatch = Regex.Match(json, "\"model\"\\s*:\\s*\"([^\"]*)\"");
            if (modelMatch.Success) _model = modelMatch.Groups[1].Value;

            var urlMatch = Regex.Match(json, "\"api_url\"\\s*:\\s*\"([^\"]*)\"");
            if (urlMatch.Success) _apiUrl = urlMatch.Groups[1].Value;

            var vaultMatch = Regex.Match(json, "\"vault_path\"\\s*:\\s*\"([^\"]*)\"");
            if (vaultMatch.Success) _vaultPath = vaultMatch.Groups[1].Value;

            var provMatch = Regex.Match(json, "\"provider\"\\s*:\\s*\"([^\"]*)\"");
            if (provMatch.Success) _provider = provMatch.Groups[1].Value;

            var darkMatch = Regex.Match(json, "\"dark_mode\"\\s*:\\s*(true|false)");
            if (darkMatch.Success) _darkMode = darkMatch.Groups[1].Value == "true";
        }
        catch (Exception ex)
        {
            AddEvent("Config load error: " + ex.Message);
        }

        AddEvent(string.Format("Config: {0} key(s), model={1}, provider={2}", _apiKeys.Count, _model, _provider));
    }

    internal void SaveConfigToDisk()
    {
        var keysJson = new StringBuilder("[");
        for (int i = 0; i < _apiKeys.Count; i++)
        {
            if (i > 0) keysJson.Append(",");
            keysJson.AppendFormat("\"{0}\"", _apiKeys[i].Replace("\\", "\\\\").Replace("\"", "\\\""));
        }
        keysJson.Append("]");

        var escUrl = _apiUrl.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var escVault = _vaultPath.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var dark = _darkMode ? "true" : "false";
        var json = string.Format("{{\"api_keys\":{0},\"model\":\"{1}\",\"api_url\":\"{2}\",\"vault_path\":\"{3}\",\"provider\":\"{4}\",\"dark_mode\":{5}}}",
            keysJson, _model.Replace("\\", "\\\\").Replace("\"", "\\\""), escUrl, escVault, _provider, dark);

        var dir = Path.GetDirectoryName(ConfigPath);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(ConfigPath, json + Environment.NewLine, Encoding.UTF8);

        AddEvent(string.Format("Config saved ({0} key(s), model={1}, provider={2})", _apiKeys.Count, _model, _provider));
    }

    // ================================================================
    // FOLDERS
    // ================================================================
    void LoadFolders()
    {
        _folderCombo.Items.Clear();
        _folderCombo.Items.Add(RootFolderName);
        if (Directory.Exists(VaultPath))
        {
            foreach (var d in Directory.GetDirectories(VaultPath))
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith("."))
                    _folderCombo.Items.Add(name);
            }
        }
        _folderCombo.SelectedIndex = 0;
    }

    // ================================================================
    // CAPTURE + SAVE
    // ================================================================
    void CaptureAndSave()
    {
        if (_capturing) return;
        _capturing = true;
        _captureBtn.Enabled = false;

        try
        {
            AddEvent("--- Capture ---");
            _statusLabel.Text = "Capturing clipboard...";

            // Step 1: read clipboard
            string text = null;
            if (Clipboard.ContainsText())
                text = Clipboard.GetText();

            if (string.IsNullOrWhiteSpace(text))
            {
                AddEvent("Clipboard is empty");
                _statusLabel.Text = "Clipboard is empty";
                if (_suggestedFolder != null) _suggestedFolder.Text = "📁  —";
                if (_confidenceBadge != null) _confidenceBadge.Text = "";
                _tray.ShowBalloonTip(2000, "snapnote", "Clipboard is empty.", ToolTipIcon.Warning);
                return;
            }

            _clipPreview.Text = SanitizeDisplay(text.Length > Sizing.ClipPreviewMax ? text.Substring(0, Sizing.ClipPreviewMax) + "\n\n[...truncated]" : text);

            // Stats: words, chars, reading time
            var wordCount = Regex.Matches(text, @"\S+").Count;
            var charCount = text.Length;
            var readingTime = Math.Max(1, (int)Math.Round((double)wordCount / 200));
            _statsLabel.Text = string.Format("\ud83d\udcc4  {0:n0} words  \u00b7  {1:n0} chars  \u00b7  ~{2} min read",
                wordCount, charCount, readingTime);
            AddEvent(string.Format("Clipboard: {0:n0} chars, {1:n0} words", charCount, wordCount));

            // Step 2: classify with confidence. Show the AI suggestion as the
            // "current folder" but only provisionally — the user picks next.
            _statusLabel.Text = "Classifying...";
            string folder; double confidence;
            Classify(text, out folder, out confidence);
            SetCurrentFolder(folder, showConfidenceColor: true);
            if (confidence > 0)
            {
                _confidenceBadge.Text = string.Format("{0:P0}", confidence);
                _confidenceBadge.BackColor = confidence > 0.7 ? Color.FromArgb(34, 140, 80) : Color.FromArgb(200, 150, 30);
                AddEvent(string.Format("Classified as: {0} ({1:P0} confidence)", folder, confidence));
            }
            else
            {
                _confidenceBadge.Text = "";
                AddEvent(string.Format("Classified as: {0}", folder));
            }

            // Step 3: let user pick folder before saving. Whatever they pick
            // becomes the source of truth for all subsequent UI.
            using (var picker = new FolderPickerDialog(text, folder, VaultPath, AddEvent))
            {
                if (picker.ShowDialog(this) != DialogResult.OK)
                {
                    AddEvent("Save cancelled by user");
                    _statusLabel.Text = "Cancelled";
                    return;
                }
                folder = picker.SelectedFolder;
            }
            SetCurrentFolder(folder);
            AddEvent("User selected folder: " + folder);

            // Step 4: AI suggestions (rename + tags)
            string suggestedTitle = null;
            string suggestedTags = null;
            _statusLabel.Text = "Getting AI suggestions...";
            try
            {
                var suggestion = GetAISuggestions(text, folder);
                if (suggestion != null)
                {
                    suggestedTitle = suggestion["title"];
                    suggestedTags = suggestion["keywords"];
                    var aiText = "Title: " + SanitizeDisplay(suggestedTitle) + "\n\n" +
                                 SanitizeDisplay(suggestion.ContainsKey("content") ? suggestion["content"] : "");
                    _aiOutputBox.Text = aiText;
                    _keywordsBox.Text = SanitizeDisplay(suggestedTags);
                    AddEvent("AI suggestions ready");
                }
            }
            catch { AddEvent("AI suggestions not available"); }
            SwitchTab(0);

            // Step 5: auto-save as raw (use AI-generated title)
            _statusLabel.Text = "Saving...";
            var filePath = SaveToFile(text, folder, null, suggestedTitle);
            var fileName = Path.GetFileName(filePath);
            AddRecentCapture(fileName, folder);
            AddEvent(string.Format("Saved: {0}", fileName));
            _statusLabel.Text = string.Format("Saved to {0} as {1}.md", folder, Path.GetFileNameWithoutExtension(fileName));
            _tray.ShowBalloonTip(2000, "snapnote", string.Format("Saved: {0} in {1}", fileName, folder), ToolTipIcon.Info);

            // Step 6: AI format if not raw
            if (_formatCombo.SelectedIndex > 0)
            {
                _statusLabel.Text = "AI formatting...";
                string aiResult = _formatCombo.SelectedIndex == 1
                    ? FormatNoteAtomic(text) : FormatNoteSummary(text);

                if (aiResult != null)
                {
                    try
                    {
                        var ser = new JavaScriptSerializer();
                        var parsed = (Dictionary<string, object>)ser.DeserializeObject(aiResult);
                        var title = (string)parsed["title"];
                        var content = (string)parsed["content"];

                        if (!string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(content))
                        {
                            var created = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                            var formatted = string.Format("---\ncreated: {0}\nsource: clipboard\nstatus: atomic\nfolder: {1}\n---\n# {2}\n\n{3}",
                                created, folder, title, content);
                            File.WriteAllText(filePath, formatted, Encoding.UTF8);
                            AddEvent(string.Format("Formatted as '{0}'", title));
                            _statusLabel.Text = string.Format("Formatted: {0}", title);
                            _tray.ShowBalloonTip(2000, "snapnote", string.Format("Formatted as '{0}'", title), ToolTipIcon.Info);

                            // Update AI Output tab
                            _aiOutputBox.Text = "Title: " + SanitizeDisplay(title) + "\n\n" + SanitizeDisplay(content);
                            SwitchTab(1);

                            // Update Markdown preview
                            UpdateMarkdownPreview(title, content);
                        }
                    }
                    catch (Exception ex)
                    {
                        AddEvent("Format parse error: " + ex.Message);
                    }
                }
                else
                {
                    AddEvent("AI formatting failed — keeping raw");
                }
            }

            // Step 7: offer open in Obsidian
            var obsPath = "snapnotes";
            if (folder != RootFolderName) obsPath += "/" + folder;
            obsPath += "/" + Path.GetFileNameWithoutExtension(fileName) + ".md";
            var obsUri = string.Format("obsidian://open?vault={0}&file={1}",
                Uri.EscapeDataString("OBSI_records"), Uri.EscapeDataString(obsPath));
            var result = MessageBox.Show(
                string.Format("Saved to {0}/{1}.md\n\nOpen in Obsidian?", folder, Path.GetFileNameWithoutExtension(fileName)),
                "snapnote", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
                try { Process.Start(obsUri); } catch (Exception ex) { AddEvent("Obsidian error: " + ex.Message); }

            LoadFolders();
        }
        catch (Exception ex)
        {
            AddEvent(string.Format("Error: {0}", ex.Message));
            _statusLabel.Text = "Error during capture";
        }
        finally
        {
            _capturing = false;
            _captureBtn.Enabled = true;
        }
    }

    void AddRecentCapture(string fileName, string folder)
    {
        var display = folder + "/" + fileName;
        _recentCaptures.Insert(0, display);
        if (_recentCaptures.Count > 20) _recentCaptures.RemoveRange(20, _recentCaptures.Count - 20);
        _recentList.Items.Clear();
        foreach (var r in _recentCaptures)
            _recentList.Items.Add(r);
    }

    void UpdateMarkdownPreview(string title, string content)
    {
        if (_markdownBrowser == null) return;
        try
        {
            var html = new StringBuilder();
            html.AppendLine("<html><head><style>");
            html.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; padding: 24px; max-width: 700px; margin: auto; color: #e0e0e0; background:#1e1e2e; line-height: 1.7; }");
            html.AppendLine("h1 { color: #818cf8; border-bottom: 1px solid #3a3a4e; padding-bottom: 10px; }");
            html.AppendLine("h2 { color: #a5b4fc; margin-top: 28px; }");
            html.AppendLine("h3 { color: #c7d2fe; }");
            html.AppendLine("code { background: #2a2a3e; padding: 2px 8px; border-radius: 4px; font-size: 90%; color: #f0f0f0; }");
            html.AppendLine("pre { background: #2a2a3e; padding: 16px; border-radius: 8px; overflow-x: auto; border: 1px solid #3a3a4e; }");
            html.AppendLine("blockquote { border-left: 4px solid #6366f1; padding-left: 18px; color: #a0a0b0; margin-left: 0; }");
            html.AppendLine("table { border-collapse: collapse; width: 100%; margin: 16px 0; }");
            html.AppendLine("th, td { border: 1px solid #3a3a4e; padding: 10px 14px; text-align: left; }");
            html.AppendLine("th { background: #2a2a3e; color: #a5b4fc; }");
            html.AppendLine("hr { border: none; border-top: 1px solid #3a3a4e; margin: 28px 0; }");
            html.AppendLine("a { color: #818cf8; }");
            html.AppendLine("</style></head><body>");
            html.AppendLine("<h1>" + EscapeHtml(title) + "</h1>");
            html.AppendLine("<div>" + SimpleMarkdownToHtml(content) + "</div>");
            html.AppendLine("</body></html>");
            _markdownBrowser.DocumentText = html.ToString();
        }
        catch { }
    }

    string EscapeHtml(string text)
    {
        return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }

    string SimpleMarkdownToHtml(string md)
    {
        if (string.IsNullOrEmpty(md)) return "";
        var html = md;

        // Code blocks (```...```)
        html = Regex.Replace(html, @"```(\w*)\n([\s\S]*?)```", m =>
        {
            var code = EscapeHtml(m.Groups[2].Value);
            return "<pre><code>" + code + "</code></pre>";
        });

        // Inline code
        html = Regex.Replace(html, @"`([^`]+)`", "<code>" + EscapeHtml("$1") + "</code>");

        // Headers (### then ## then #)
        html = Regex.Replace(html, @"^### (.+)$", "<h3>$1</h3>", RegexOptions.Multiline);
        html = Regex.Replace(html, @"^## (.+)$", "<h2>$1</h2>", RegexOptions.Multiline);
        html = Regex.Replace(html, @"^# (.+)$", "<h2>$1</h2>", RegexOptions.Multiline);

        // Horizontal rules
        html = Regex.Replace(html, @"^---$", "<hr>", RegexOptions.Multiline);

        // Blockquotes
        html = Regex.Replace(html, @"^> (.+)$", "<blockquote>$1</blockquote>", RegexOptions.Multiline);

        // Bold
        html = Regex.Replace(html, @"\*\*(.+?)\*\*", "<strong>$1</strong>");

        // Italic
        html = Regex.Replace(html, @"\*(.+?)\*", "<em>$1</em>");

        // Tables (simple)
        html = Regex.Replace(html, @"\|(.+)\|", m =>
        {
            var cells = m.Groups[1].Value.Split('|');
            var sb2 = new StringBuilder("<tr>");
            foreach (var c in cells)
            {
                var trimmed = c.Trim();
                if (trimmed.StartsWith("---")) continue; // header separator
                sb2.Append("<td>" + trimmed + "</td>");
            }
            sb2.Append("</tr>");
            return sb2.ToString();
        });

        // Links
        html = Regex.Replace(html, @"\[([^\]]+)\]\(([^)]+)\)", "<a href='$2'>$1</a>");

        // Callout blocks ( > [!KEY] / [!TIP] )
        html = Regex.Replace(html, @"^> \[!(\w+)\](.*)$", m =>
        {
            var cls = m.Groups[1].Value.ToLower();
            var title = m.Groups[2].Value.Trim();
            var bg = cls == "tip" ? "#e8f5e9" : cls == "warning" ? "#fff3e0" : "#e3f2fd";
            return "<div style='background:" + bg + ";padding:8px 12px;border-radius:6px;margin:8px 0'><strong>" + title + "</strong></div>";
        }, RegexOptions.Multiline);

        // Paragraphs (double newline)
        html = Regex.Replace(html, @"\n\n+", "</p><p>");
        html = "<p>" + html + "</p>";

        return html;
    }

    internal static string SanitizeDisplay(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c == '\n' || c == '\r' || c == '\t') { sb.Append(c); continue; }
            if (char.IsControl(c)) continue;
            if (c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\uFEFF' || c == '\uFFFC') continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    string GenerateTitle(string text)
    {
        var snippet = text.Length > 4000 ? text.Substring(0, 4000) : text;
        var prompt = "You are a concise note-titling assistant. Based on the text below, generate a short 3–6 word descriptive title capturing the topic. Do NOT quote verbatim from the text — write an original summary title. Return ONLY the title, no quotes, no punctuation except hyphens and apostrophes:\n\n" + snippet;
        var result = CallAI(prompt);
        if (string.IsNullOrWhiteSpace(result)) return null;

        var title = result.Trim().Trim('"', '\'', '.', ',', '!', '?', ':', ';');
        var strip = new[] { " a ", " an ", " the ", " of ", " in ", " on ", " at ", " to ", " for ", " with ", " and ", " by ", " from " };
        bool changed;
        do
        {
            changed = false;
            foreach (var s in strip)
            {
                var tr = s.Trim();
                if (title.EndsWith(tr, StringComparison.OrdinalIgnoreCase))
                {
                    title = title.Substring(0, title.Length - tr.Length).Trim();
                    changed = true;
                }
            }
        } while (changed);
        var safe = new string(Array.FindAll(title.ToCharArray(), c => char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '-' || c == '_' || c == '\''));
        if (safe.Length > 40) safe = safe.Substring(0, 40).Trim();
        return string.IsNullOrWhiteSpace(safe) ? null : safe.Trim();
    }

    string SaveToFile(string text, string folder, string status, string title = null)
    {
        if (status == null) status = "raw";
        if (string.IsNullOrWhiteSpace(title)) title = GenerateTitle(text);
        if (string.IsNullOrWhiteSpace(title))
            title = DateTime.Now.ToString("yyyy-MM-dd HHmm");
        var safe = new string(Array.FindAll(title.ToCharArray(), c => char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '-' || c == '_' || c == '\''));
        if (safe.Length > 40) safe = safe.Substring(0, 40).Trim();
        if (string.IsNullOrWhiteSpace(safe)) safe = DateTime.Now.ToString("yyyy-MM-dd HHmm");

        if (string.IsNullOrWhiteSpace(folder)) folder = RootFolderName;

        var dir = folder == RootFolderName ? VaultPath : Path.Combine(VaultPath, folder);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        var filePath = Path.Combine(dir, safe.Trim() + ".md");
        var created = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        var content = string.Format("---\ncreated: {0}\nsource: clipboard\nstatus: {4}\nfolder: {1}\n---\n# {2}\n\n{3}",
            created, folder, safe.Trim(), text, status);

        File.WriteAllText(filePath, content, Encoding.UTF8);
        return filePath;
    }

    // ================================================================
    // AI API (Ollama / LM Studio / OpenAI-compatible)
    // ================================================================
    string CallAI(string userPrompt)
    {
        var ser = new JavaScriptSerializer();
        bool isOpenAI = _provider == "openai";

        // Build request body once
        var userMsg = new Dictionary<string, object>();
        userMsg["role"] = "user";
        userMsg["content"] = userPrompt;
        var allMsgs = new object[] { userMsg };
        var bodyObj = new Dictionary<string, object>();
        bodyObj["model"] = _model;
        bodyObj["messages"] = allMsgs;
        bodyObj["stream"] = false;
        if (isOpenAI)
            bodyObj["response_format"] = new Dictionary<string, object> { { "type", "json_object" } };
        else
            bodyObj["format"] = "json";
        var bodyJson = ser.Serialize(bodyObj);
        var bodyBytes = Encoding.UTF8.GetBytes(bodyJson);

        // Try each configured API key
        foreach (var key in _apiKeys)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (key == "YOUR_OLLAMA_CLOUD_API_KEY_HERE") continue;

            try
            {
                AddEvent("Calling AI (" + _provider + ") with key " + key.Substring(0, Math.Min(8, key.Length)) + "...");
                var result = DoPost(bodyBytes, "Bearer " + key);
                if (result != null) return result;
            }
            catch (Exception ex)
            {
                AddEvent("AI call failed: " + ex.Message);
            }
        }

        // If no keys OR all keys failed, try without auth (local LM Studio etc.)
        if (isOpenAI)
        {
            try
            {
                AddEvent("Trying local AI (no auth)...");
                var result = DoPost(bodyBytes, null);
                if (result != null) return result;
            }
            catch (Exception ex)
            {
                AddEvent("Local AI call failed: " + ex.Message);
            }
        }

        return null;
    }

    string DoPost(byte[] bodyBytes, string authHeader)
    {
        var ser = new JavaScriptSerializer();
        bool isOpenAI = _provider == "openai";

        var request = (HttpWebRequest)WebRequest.Create(_apiUrl);
        request.Method = "POST";
        request.ContentType = "application/json";
        request.Timeout = 30000;
        if (authHeader != null)
            request.Headers["Authorization"] = authHeader;

        request.ContentLength = bodyBytes.Length;
        using (var stream = request.GetRequestStream())
            stream.Write(bodyBytes, 0, bodyBytes.Length);

        using (var response = (HttpWebResponse)request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
        {
            var raw = reader.ReadToEnd();
            var outer = (Dictionary<string, object>)ser.DeserializeObject(raw);
            if (isOpenAI)
            {
                var choices = (object[])outer["choices"];
                var first = (Dictionary<string, object>)choices[0];
                var msg2 = (Dictionary<string, object>)first["message"];
                return (string)msg2["content"];
            }
            else
            {
                var msg2 = (Dictionary<string, object>)outer["message"];
                return (string)msg2["content"];
            }
        }
    }

    // ================================================================
    // AI CLASSIFICATION (with confidence)
    // ================================================================
    void Classify(string text, out string folder, out double confidence)
    {
        folder = RootFolderName;
        confidence = 0;

        var folders = new List<string>();
        if (Directory.Exists(VaultPath))
            foreach (var d in Directory.GetDirectories(VaultPath))
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith(".")) folders.Add(name);
            }

        if (folders.Count == 0) return;

        var prompt = new StringBuilder();
        prompt.AppendLine("You are a note-subject classifier.");
        prompt.AppendLine("You will receive:");
        prompt.AppendLine("1. A list of valid folder names (one per line), each a topic the user keeps notes on.");
        prompt.AppendLine("2. The text of a single note the user just captured from their clipboard.");
        prompt.AppendLine("Your job: decide which folder the note should be filed under.");
        prompt.AppendLine("Reply with a JSON object in this exact shape and nothing else:");
        prompt.AppendLine("  {\"folder\": \"<name>\", \"confidence\": <0.0-1.0>}");
        prompt.AppendLine("Where <name> is either:");
        prompt.AppendLine("- one of the folder names from the list, copied EXACTLY (case-sensitive), or");
        prompt.AppendLine("- \"Vault Root\" if nothing matches (this means save at vault root, no subfolder).");
        prompt.AppendLine("confidence is a number between 0.0 and 1.0 indicating how sure you are.");
        prompt.AppendLine("Hard rules: Do not invent new folders. No explanations. No code fences.");
        prompt.AppendLine("VALID FOLDER NAMES:");
        foreach (var f in folders) prompt.AppendLine("  - " + f);
        prompt.AppendLine("NOTE TEXT:");
        prompt.AppendLine(text);

        var result = CallAI(prompt.ToString());
        if (result == null)
        {
            AddEvent("Classification failed — falling back to root");
            return;
        }

        try
        {
            var ser = new JavaScriptSerializer();
            var parsed = (Dictionary<string, object>)ser.DeserializeObject(result);
            var predicted = (string)parsed["folder"];
            if (parsed.ContainsKey("confidence"))
                confidence = Convert.ToDouble(parsed["confidence"]);
            if (predicted == RootFolderName || folders.Contains(predicted))
            {
                folder = predicted;
                return;
            }
        }
        catch { }

        AddEvent("Falling back to root");
    }

    // ================================================================
    // AI SUGGESTIONS (rename + tags)
    // ================================================================
    Dictionary<string, string> GetAISuggestions(string text, string folder)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine("You are a note-titling and tagging assistant.");
        prompt.AppendLine("Given the raw note text below and its classified folder, suggest:");
        prompt.AppendLine("1. A short, descriptive title (max 30 chars, alphanumeric + spaces + ._-)");
        prompt.AppendLine("2. 3-5 comma-separated keywords/tags for the note");
        prompt.AppendLine("3. A one-paragraph summary of the content");
        prompt.AppendLine();
        prompt.AppendLine("Output ONLY a JSON object with these fields:");
        prompt.AppendLine("  {\"title\": \"...\", \"keywords\": \"tag1, tag2, tag3\", \"content\": \"...\"}");
        prompt.AppendLine();
        prompt.AppendLine("Folder: " + folder);
        prompt.AppendLine("NOTE TEXT (first 3000 chars):");
        prompt.AppendLine(text.Length > 3000 ? text.Substring(0, 3000) : text);

        var result = CallAI(prompt.ToString());
        if (result == null) return null;

        try
        {
            var ser = new JavaScriptSerializer();
            var parsed = (Dictionary<string, object>)ser.DeserializeObject(result);
            var dict = new Dictionary<string, string>();
            dict["title"] = (string)parsed["title"];
            dict["keywords"] = (string)parsed["keywords"];
            dict["content"] = (string)parsed["content"];
            return dict;
        }
        catch { return null; }
    }

    // ================================================================
    // THEME (app is permanently dark — kept for backward compat)
    // ================================================================
    void ToggleDarkMode()
    {
        MessageBox.Show("snapnote v0.5.0\nPermanent dark theme.\n\nCtrl+Y: Capture\nCtrl+O: Open Vault\nCtrl+K: Command Palette\nCtrl+Q: Quit", "About snapnote");
    }

    // ================================================================
    // COMMAND PALETTE
    // ================================================================
    void ShowCommandPalette()
    {
        using (var form = new Form())
        {
            form.Text = "Command Palette";
            form.Size = new Size(500, 120);
            form.StartPosition = FormStartPosition.CenterParent;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            form.Font = new Font("Segoe UI", 10);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1 };
            layout.Controls.Add(new Label { Text = "Enter command or search term:" });
            var searchBox = new TextBox { Dock = DockStyle.Fill, Height = 30 };
            layout.Controls.Add(searchBox);

            form.AcceptButton = new Button { Text = "Go", Dock = DockStyle.None, Visible = false };
            searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(searchBox.Text))
                {
                    e.SuppressKeyPress = true;
                    var cmd = searchBox.Text.Trim().ToLower();
                    form.Close();

                    if (cmd == "capture" || cmd == "c") { CaptureAndSave(); }
                    else if (cmd == "settings" || cmd == "s") { ShowSettings(); }
                    else if (cmd == "vault" || cmd == "v") { OpenVault(); }
                    else if (cmd == "dark" || cmd == "d" || cmd == "dark mode") { ToggleDarkMode(); }
                    else if (cmd == "refresh" || cmd == "r") { LoadFolders(); AddEvent("Refreshed folders"); }
                    else if (cmd == "exit" || cmd == "quit" || cmd == "q") { _tray.Visible = false; Application.Exit(); }
                    else
                    {
                        // Treat as vault search
                        var vaultFiles = Directory.Exists(VaultPath)
                            ? Directory.GetFiles(VaultPath, "*.md", SearchOption.AllDirectories)
                            : new string[0];
                        var matches = vaultFiles.Where(f => f.ToLower().Contains(cmd)).Take(10).ToArray();
                        if (matches.Length > 0)
                        {
                            var result = MessageBox.Show(string.Format("Found {0} matching files:\n{1}\n\nOpen vault?", matches.Length,
                                string.Join("\n", matches.Select(m => Path.GetFileName(m)))),
                                "Search Results", MessageBoxButtons.YesNo);
                            if (result == DialogResult.Yes) OpenVault();
                        }
                        else
                        {
                            MessageBox.Show("No matching files found.", "Search");
                        }
                    }
                }
            };

            layout.Controls.Add(searchBox);
            form.Controls.Add(layout);
            form.ShowDialog(this);
        }
    }

    // ================================================================
    // AI FORMATTING
    // ================================================================
    string FormatNoteAtomic(string text)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine("You are a high-precision educational architect. Transform the raw text below into a professional, visually structured Obsidian Study Guide.");
        prompt.AppendLine();
        prompt.AppendLine("Layout requirements:");
        prompt.AppendLine("- Use numbered sections (1. Title, 2. Title) for main concepts");
        prompt.AppendLine("- Include a 'Where' block for mathematical expansions");
        prompt.AppendLine("- Create comparison Markdown tables when comparing concepts");
        prompt.AppendLine("- Add callout sections: Key Points, Easy Memory Trick, Important Formula");
        prompt.AppendLine("- Use horizontal rules (---) to separate sections");
        prompt.AppendLine("- Use $$ ... $$ for standalone formulas, $ ... $ for inline");
        prompt.AppendLine("- No filler text. No conversational intros.");
        prompt.AppendLine();
        prompt.AppendLine("Output ONLY a JSON object: { \"title\": \"...\", \"content\": \"...\" }");
        prompt.AppendLine("where content is the full markdown body.");
        prompt.AppendLine();
        prompt.AppendLine("RAW TEXT:");
        prompt.AppendLine(text);

        return CallAI(prompt.ToString());
    }

    string FormatNoteSummary(string text)
    {
        var prompt = new StringBuilder();
        prompt.AppendLine("You are a concise note summarizer. Transform the raw text below into a clean, well-structured summary.");
        prompt.AppendLine();
        prompt.AppendLine("Output ONLY a JSON object: { \"title\": \"...\", \"content\": \"...\" }");
        prompt.AppendLine("where title is a short heading, and content is a brief markdown summary with bullet points.");
        prompt.AppendLine();
        prompt.AppendLine("RAW TEXT:");
        prompt.AppendLine(text);

        return CallAI(prompt.ToString());
    }

    // ================================================================
    // ACTIVITY LOG (RichTextBox with colored icons)
    // ================================================================
    void AddEvent(string message)
    {
        // Sanitize so the RichTextBox can't render stray control glyphs from
        // user/AI content or error message strings. Mirrors the preview path.
        var safe = SanitizeDisplay(message);
        var line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, safe);
        Debug.WriteLine(line);

        if (_activityLog != null && !_activityLog.IsDisposed)
        {
            if (_activityLog.InvokeRequired)
            {
                BeginInvoke((Action<string>)AddEvent, message);
                return;
            }

            char icon;
            Color color;
            if (safe.StartsWith("ERROR") || safe.Contains("failed") || safe.Contains("error"))
            {
                icon = '\u2715'; color = Theme.LogError;
            }
            else if (safe.StartsWith("Format") || safe.Contains("Saved") || safe.Contains("Formatted"))
            {
                icon = '\u2713'; color = Theme.LogOk;
            }
            else if (safe.Contains("Classified") || safe.Contains("Config"))
            {
                icon = '\u26a0'; color = Theme.LogWarn;
            }
            else
            {
                icon = '\u25cf'; color = Theme.LogInfo;
            }

            _activityLog.SelectionStart = _activityLog.TextLength;
            _activityLog.SelectionLength = 0;
            _activityLog.SelectionColor = color;
            _activityLog.AppendText(icon + " " + line + "\n");
            _activityLog.ScrollToCaret();

            while (_activityLog.Lines.Length > Sizing.ActivityLogMax)
            {
                var idx = _activityLog.Text.IndexOf('\n');
                if (idx >= 0) _activityLog.Select(0, idx + 1);
                _activityLog.SelectedText = "";
            }
        }
    }
}

// ================================================================
// ACCENT BUTTON (full owner-draw, no native chrome)
// ================================================================
class AccentButton : Button
{
    private bool _hover;
    private bool _pressed;
    private int _radius = 8;
    public Color AccentColor = Theme.Accent;
    public Color AccentHoverColor = Theme.AccentHover;

    public AccentButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, false);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 2, Height - 2);
        var r = _radius;

        using (var path = new System.Drawing.Drawing2D.GraphicsPath())
        {
            path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
            path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
            path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(rect.X, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();

            Color fill;
            if (_pressed) fill = ControlPaint.Dark(AccentColor);
            else if (_hover) fill = AccentHoverColor;
            else fill = AccentColor;
            using (var b = new SolidBrush(fill))
                g.FillPath(b, path);
        }

        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// ================================================================
// SECONDARY BUTTON (full owner-draw, no native chrome, replaces
// FlatStyle.Flat + FlatAppearance which can leak a focus rectangle)
// ================================================================
class SecondaryButton : Button
{
    private bool _hover;
    private bool _pressed;
    private int _radius = 6;
    public Color BaseColor = Theme.Card;
    public Color HoverColor = Theme.ButtonHover;
    public Color BorderColor = Theme.Border;

    public SecondaryButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, false);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var r = _radius;

        using (var path = new System.Drawing.Drawing2D.GraphicsPath())
        {
            path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
            path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
            path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(rect.X, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();

            Color fill = _pressed ? ControlPaint.Dark(BaseColor) : _hover ? HoverColor : BaseColor;
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            using (var pen = new Pen(BorderColor, 1)) g.DrawPath(pen, path);
        }

        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// ================================================================
// TAB BUTTON (borderless, custom underline; replaces FlatStyle.Flat
// which leaks a focus rectangle on theme passes)
// ================================================================
class TabButton : Button
{
    private bool _hover;

    public TabButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, false);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = new Rectangle(0, 0, Width, Height);

        // Subtle hover background (no focus rectangle)
        if (_hover)
            using (var b = new SolidBrush(Color.FromArgb(40, 50, 50, 70)))
                g.FillRectangle(b, rect);

        // Centered text
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        // Accent underline 3px on active tab. The active state is communicated
        // externally via the active TabButton being the only one with
        // Tag == current index. SnapnoteForm handles selection visuals via
        // ForeColor/Font, so we use a small heuristic: if ForeColor is
        // white (active), draw the underline. Avoids a back-pointer.
        if (ForeColor.ToArgb() == Color.White.ToArgb())
        {
            using (var pen = new Pen(Theme.Accent, 3))
                g.DrawLine(pen, rect.X + 12, rect.Bottom - 1, rect.Right - 12, rect.Bottom - 1);
        }
    }
}

// ================================================================
// SETTINGS DIALOG (dark theme)
// ================================================================
class SettingsForm : Form
{
    private TextBox _keysBox, _modelBox, _urlBox, _vaultBox;
    private ComboBox _providerCombo;
    private CheckBox _startupCheck;
    private SnapnoteForm _parent;

    public SettingsForm(SnapnoteForm parent)
    {
        _parent = parent;
        Text = "Settings";
        Size = new Size(560, 470);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, BackColor = Theme.Bg };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Provider
        panel.Controls.Add(DarkLabel("Provider:"), 0, 0);
        _providerCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 22
        };
        _providerCombo.DrawItem += DarkComboDraw;
        _providerCombo.Items.Add("Ollama Cloud / local Ollama");
        _providerCombo.Items.Add("LM Studio (local) / OpenAI");
        _providerCombo.SelectedIndex = _parent._provider == "openai" ? 1 : 0;
        _providerCombo.SelectedIndexChanged += (s, e) =>
        {
            if (_providerCombo.SelectedIndex == 0)
            {
                _urlBox.Text = "https://ollama.com/api/chat";
                _modelBox.Text = "gpt-oss:120b";
            }
            else
            {
                _urlBox.Text = "http://localhost:1234/v1/chat/completions";
                _modelBox.Text = "";
            }
        };
        panel.Controls.Add(_providerCombo, 1, 0);

        // Row 1: API URL
        panel.Controls.Add(DarkLabel("API URL:"), 0, 1);
        _urlBox = DarkTextBox(_parent._apiUrl);
        panel.Controls.Add(_urlBox, 1, 1);

        // Row 2: Model
        panel.Controls.Add(DarkLabel("Model:"), 0, 2);
        _modelBox = DarkTextBox(_parent._model);
        panel.Controls.Add(_modelBox, 1, 2);

        // Row 3: API Keys
        panel.Controls.Add(DarkLabel("API Keys\n(one per line)"), 0, 3);
        _keysBox = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 70,
            Font = new Font("Consolas", 9),
            Dock = DockStyle.Fill,
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        _keysBox.Text = string.Join(Environment.NewLine, _parent._apiKeys);
        panel.Controls.Add(_keysBox, 1, 3);

        // Row 4: Vault path
        panel.Controls.Add(DarkLabel("Vault path:"), 0, 4);
        _vaultBox = DarkTextBox(_parent._vaultPath);
        panel.Controls.Add(_vaultBox, 1, 4);

        // Row 5: Startup on boot
        _startupCheck = new CheckBox
        {
            Text = "Start snapnote at Windows startup",
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            Height = 28,
            Checked = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "snapnote.lnk"))
        };
        panel.Controls.Add(_startupCheck, 0, 5);
        panel.SetColumnSpan(_startupCheck, 2);

        // Row 6: Buttons
        var btnRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.TitleBar };
        var saveBtn = new AccentButton { Text = "Save", Width = 90, Height = 30, ForeColor = Color.White, AccentColor = Theme.Accent, AccentHoverColor = Theme.AccentHover };
        saveBtn.Click += (s, e) => { Save(); Close(); };
        var cancelBtn = new SecondaryButton { Text = "Cancel", Width = 90, Height = 30, ForeColor = Theme.Text, BaseColor = Theme.Surface, BorderColor = Theme.Border };
        cancelBtn.Click += (s, e) => Close();
        btnRow.Controls.Add(saveBtn);
        btnRow.Controls.Add(cancelBtn);
        panel.Controls.Add(btnRow, 1, 6);

        Controls.Add(panel);
    }

    Label DarkLabel(string text)
    {
        return new Label
        {
            Text = text,
            ForeColor = Theme.TextDim,
            TextAlign = ContentAlignment.MiddleLeft,
            Height = 30
        };
    }

    TextBox DarkTextBox(string initial)
    {
        return new TextBox
        {
            Text = initial,
            Dock = DockStyle.Fill,
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
    }

    void DarkComboDraw(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        e.DrawBackground();
        var cb = (ComboBox)sender;
        using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Accent : Color.Transparent))
            e.Graphics.FillRectangle(b, e.Bounds);
        TextRenderer.DrawText(e.Graphics, cb.Items[e.Index].ToString(), Font, e.Bounds, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    void Save()
    {
        var keys = _keysBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        _parent._apiKeys.Clear();
        foreach (var k in keys) { var t = k.Trim(); if (t.Length > 0) _parent._apiKeys.Add(t); }
        _parent._model = _modelBox.Text.Trim();
        _parent._apiUrl = _urlBox.Text.Trim();
        _parent._vaultPath = _vaultBox.Text.Trim();
        _parent._provider = _providerCombo.SelectedIndex == 0 ? "ollama" : "openai";

        if (!Directory.Exists(_parent._vaultPath))
            try { Directory.CreateDirectory(_parent._vaultPath); } catch { }

        // Startup shortcut
        var startupPath = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var shortcutPath = Path.Combine(startupPath, "snapnote.lnk");
        if (_startupCheck.Checked)
        {
            if (!File.Exists(shortcutPath))
            {
                try
                {
                    var shellType = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic shell = Activator.CreateInstance(shellType);
                    var shortcut = shell.CreateShortcut(shortcutPath);
                    shortcut.TargetPath = System.Windows.Forms.Application.ExecutablePath;
                    shortcut.Description = "snapnote Alt+Y capture tool";
                    shortcut.Save();
                }
                catch { }
            }
        }
        else
        {
            if (File.Exists(shortcutPath))
                try { File.Delete(shortcutPath); } catch { }
        }

        _parent.SaveConfigToDisk();
    }
}

// ================================================================
// FOLDER PICKER DIALOG (borderless, custom chrome, dark)
// ================================================================
class FolderPickerDialog : Form
{
    public string SelectedFolder { get; private set; }

    private const int TITLE_H = Sizing.PickerTitleH;
    private Rectangle _closeRect;
    private bool _closeHover;
    private Action<string> _log;

    public FolderPickerDialog(string clipText, string suggestedFolder, string vaultPath, Action<string> log = null)
    {
        _log = log;
        Text = "snapnote — Choose Folder";
        Size = new Size(520, 430);
        MinimumSize = new Size(400, 300);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(1, TITLE_H, 1, 1);

        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 14), ColumnCount = 1, RowCount = 5, BackColor = Theme.Bg };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // header
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // preview
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // AI suggest
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // folder row
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); // buttons

        // Row 0: Header
        var header = new Label
        {
            Text = "Save clipboard content to folder",
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Theme.Text,
            Height = 24,
            Padding = new Padding(0, 2, 0, 4)
        };
        layout.Controls.Add(header, 0, 0);

        // Row 1: Clipboard preview
        var previewBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9),
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None,
            Text = SnapnoteForm.SanitizeDisplay(clipText.Length > 1000 ? clipText.Substring(0, 1000) + "\n\n[...]" : clipText)
        };
        layout.Controls.Add(previewBox, 0, 1);

        // Row 2: Suggested folder
        var suggestLabel = new Label
        {
            Text = "Suggested:  " + suggestedFolder,
            Font = new Font("Segoe UI", 9, FontStyle.Italic),
            ForeColor = Theme.Accent,
            Height = 22,
            Padding = new Padding(0, 6, 0, 2)
        };
        layout.Controls.Add(suggestLabel, 0, 2);

        // Row 3: Folder picker row
        var folderRow = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, Height = 34 };

        var folderCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Dock = DockStyle.Fill,
            BackColor = Theme.ComboBg,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            Height = 28,
            Font = new Font("Segoe UI", 10)
        };
        folderCombo.Items.Add(SnapnoteForm.RootFolderName);
        if (Directory.Exists(vaultPath))
        {
            foreach (var d in Directory.GetDirectories(vaultPath))
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith(".")) folderCombo.Items.Add(name);
            }
        }
        var sidx = folderCombo.FindStringExact(suggestedFolder);
        if (sidx >= 0) folderCombo.SelectedIndex = sidx;
        else { folderCombo.SelectedIndex = 0; folderCombo.Text = suggestedFolder; }

        folderRow.Controls.Add(folderCombo, 0, 0);
        folderRow.SetColumnSpan(folderCombo, 2);

        var newBtn = new SecondaryButton
        {
            Text = "+",
            Width = Sizing.WBtnNewFolder,
            Height = Sizing.HComboCompact,
            ForeColor = Theme.Accent,
            Font = new Font("Segoe UI", 14, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(4, 0, 0, 0)
        };
        newBtn.Click += (s, e) => SnapnoteForm.PromptCreateFolder(folderCombo, vaultPath, _log ?? (_ => { }));
        folderRow.Controls.Add(newBtn, 2, 0);
        layout.Controls.Add(folderRow, 0, 3);

        // Row 4: Buttons (bottom-right aligned)
        var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent };
        var         saveBtn = new AccentButton
        {
            Text = "Save",
            Width = 80,
            Height = 30,
            ForeColor = Color.White,
            AccentColor = Theme.Accent,
            AccentHoverColor = Theme.AccentHover,
            Cursor = Cursors.Hand,
        };
        saveBtn.Click += (s, e) =>
        {
            var selected = folderCombo.Text.Trim();
            if (string.IsNullOrWhiteSpace(selected)) selected = SnapnoteForm.RootFolderName;
            if (selected != SnapnoteForm.RootFolderName)
            {
                var dir = Path.Combine(vaultPath, selected);
                if (!Directory.Exists(dir))
                    try { Directory.CreateDirectory(dir); } catch { }
            }
            SelectedFolder = selected;
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancelBtn = new SecondaryButton
        {
            Text = "Cancel",
            Width = 80,
            Height = 30,
            ForeColor = Theme.Text,
            Cursor = Cursors.Hand,
            BaseColor = Color.Transparent,
            BorderColor = Theme.Border,
        };
        cancelBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        btnRow.Controls.Add(saveBtn);
        btnRow.Controls.Add(cancelBtn);
        layout.Controls.Add(btnRow, 0, 4);

        Controls.Add(layout);

        // Apply dark scrollbar to preview
        previewBox.HandleCreated += (hs, he) => { try { NativeMethods.SetWindowTheme(previewBox.Handle, "DarkMode_Explorer", null); } catch { } };
    }

    // Custom title bar
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var titleRect = new Rectangle(0, 0, Width, TITLE_H);
        using (var b = new SolidBrush(Theme.TitleBar))
            g.FillRectangle(b, titleRect);
        using (var pen = new Pen(Theme.Border))
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        using (var brush = new SolidBrush(Theme.Text))
            g.DrawString("snapnote", Font, brush, 12, 8);

        _closeRect = new Rectangle(Width - 40, 0, 40, TITLE_H);
        var closeClr = _closeHover ? Theme.CloseHover : Color.Transparent;
        using (var b = new SolidBrush(closeClr)) g.FillRectangle(b, _closeRect);
        using (var pen = new Pen(_closeHover ? Color.White : Theme.TextDim, 1.5f))
        {
            g.DrawLine(pen, _closeRect.X + 14, _closeRect.Y + 10, _closeRect.X + 26, _closeRect.Y + 24);
            g.DrawLine(pen, _closeRect.X + 26, _closeRect.Y + 10, _closeRect.X + 14, _closeRect.Y + 24);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _closeHover = _closeRect.Contains(e.Location);
        Invalidate(new Region(_closeRect));
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_closeRect.Contains(e.Location)) { DialogResult = DialogResult.Cancel; Close(); }
        base.OnMouseClick(e);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x0084;
        const int HT_CAPTION = 2;
        const int HT_CLIENT = 1;
        if (m.Msg == WM_NCHITTEST)
        {
            var pos = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
            if (pos.Y < TITLE_H && !_closeRect.Contains(pos))
            {
                m.Result = (IntPtr)HT_CAPTION;
                return;
            }
            m.Result = (IntPtr)HT_CLIENT;
            return;
        }
        base.WndProc(ref m);
    }
}
