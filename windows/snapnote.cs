using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// snapnote.cs — full GUI desktop application for Windows.
// Compile with: windows\build-snapnote.ps1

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
    // WIN32 HOTKEY
    // ================================================================
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_Y = 0x59;
    private const int HOTKEY_ID = 1;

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

    // Left panel
    private Button _captureBtn, _openVaultBtn;
    private ComboBox _folderCombo, _formatCombo;
    private Label _suggestedFolder, _charCount;

    // Right panel
    private TextBox _clipPreview;
    private ListBox _activityList;

    // Status strip
    private ToolStripStatusLabel _statusLabel, _vaultStatusLabel;

    private bool _capturing;

    public SnapnoteForm()
    {
        // --- Window ---
        Text = "snapnote";
        Size = new Size(850, 560);
        MinimumSize = new Size(700, 450);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(245, 245, 245);
        KeyPreview = true;
        KeyDown += OnKeyDown;
        FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { Hide(); e.Cancel = true; } };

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

    // ================================================================
    // UI BUILDING
    // ================================================================
    void BuildUI()
    {
        // --- Menu strip ---
        var menuStrip = new MenuStrip();
        menuStrip.Items.Add(new ToolStripMenuItem("File", null, (s, e) => CaptureAndSave(), Keys.Control | Keys.C));
        var fileMenu = (ToolStripMenuItem)menuStrip.Items[0];
        fileMenu.DropDownItems.Add("Capture Now", null, (s, e) => CaptureAndSave());
        fileMenu.DropDownItems.Add("Open Vault", null, (s, e) => OpenVault());
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add("Settings...", null, (s, e) => ShowSettings());
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add("Exit", null, (s, e) => { _tray.Visible = false; Application.Exit(); });
        menuStrip.Items.Add(new ToolStripMenuItem("Help", null, (s, e) =>
            MessageBox.Show("snapnote v0.4.0\n\nClipboard-to-Obsidian capture tool.\nAlt+Y to capture and save.\nCtrl+O to open vault.\nCtrl+Q to quit.", "About snapnote")));
        Controls.Add(menuStrip);

        // --- Split container ---
        var split = new SplitContainer();
        split.Dock = DockStyle.Fill;
        split.SplitterWidth = 1;
        split.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(split);
        Load += (s2, e2) => { split.SplitterDistance = 280; split.Panel1MinSize = 240; split.Panel2MinSize = 350; };

        // =================== LEFT PANEL ===================
        var left = new TableLayoutPanel();
        left.Dock = DockStyle.Fill;
        left.Padding = new Padding(14);
        left.ColumnCount = 1;
        left.RowCount = 10;
        left.BackColor = Color.White;

        // Row 0: Capture heading
        left.Controls.Add(SectionLabel("CAPTURE"), 0, 0);

        // Row 1: Capture button
        _captureBtn = new Button
        {
            Text = "Capture Now  (Alt+Y)",
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(52, 119, 235),
            Cursor = Cursors.Hand,
            Dock = DockStyle.Fill
        };
        _captureBtn.Click += (s, e) => CaptureAndSave();
        left.Controls.Add(_captureBtn, 0, 1);
        left.SetRowSpan(_captureBtn, 1);

        // Row 2: Folder suggestion + char count
        var suggestionRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Height = 30 };
        _suggestedFolder = new Label { Text = "📁  —", ForeColor = Color.FromArgb(90, 90, 90), Font = new Font("Segoe UI", 9.5f), Dock = DockStyle.Fill };
        suggestionRow.Controls.Add(_suggestedFolder, 0, 0);
        _charCount = new Label { Text = "", ForeColor = Color.Gray, Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleRight, AutoSize = true };
        suggestionRow.Controls.Add(_charCount, 1, 0);
        left.Controls.Add(suggestionRow, 0, 2);

        // Row 3: spacer
        left.Controls.Add(new Label { Height = 6 }, 0, 3);

        // Row 4: Destination heading
        left.Controls.Add(SectionLabel("DESTINATION"), 0, 4);

        // Row 5: Folder combo
        _folderCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Height = 30,
            Dock = DockStyle.Fill
        };
        _folderCombo.Items.Add("root");
        _folderCombo.SelectedIndex = 0;
        _folderCombo.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(_folderCombo.Text))
            {
                var name = _folderCombo.Text.Trim();
                if (name != "root" && _folderCombo.FindStringExact(name) < 0)
                {
                    var dir = Path.Combine(VaultPath, name);
                    try
                    {
                        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        _folderCombo.Items.Insert(1, name);
                        _folderCombo.Text = name;
                        AddEvent("Created folder: " + name);
                    }
                    catch { }
                }
                e.SuppressKeyPress = true;
            }
        };
        left.Controls.Add(_folderCombo, 0, 5);

        // Row 6: Action buttons
        var actionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 34, WrapContents = false };
        _openVaultBtn = new Button { Text = "Open Vault", Height = 28, FlatStyle = FlatStyle.Flat, Width = 100 };
        _openVaultBtn.Click += (s, e) => OpenVault();
        var refreshBtn = new Button { Text = "Refresh", Height = 28, FlatStyle = FlatStyle.Flat, Width = 80 };
        refreshBtn.Click += (s, e) => LoadFolders();
        var settingsBtn = new Button { Text = "Settings", Height = 28, FlatStyle = FlatStyle.Flat, Width = 80 };
        settingsBtn.Click += (s, e) => ShowSettings();
        actionRow.Controls.Add(_openVaultBtn);
        actionRow.Controls.Add(refreshBtn);
        actionRow.Controls.Add(settingsBtn);
        left.Controls.Add(actionRow, 0, 6);

        // Row 7: Output format heading
        left.Controls.Add(SectionLabel("OUTPUT FORMAT"), 0, 7);

        // Row 8: Format combo
        _formatCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Height = 28,
            Dock = DockStyle.Fill
        };
        _formatCombo.Items.Add("Raw — save clipboard as-is");
        _formatCombo.Items.Add("Atomic — AI study guide");
        _formatCombo.Items.Add("Summary — AI summary");
        _formatCombo.SelectedIndex = 0;
        left.Controls.Add(_formatCombo, 0, 8);

        // Row 9: Hotkeys heading
        left.Controls.Add(SectionLabel("HOTKEYS"), 0, 9);

        // Row 10: Hotkey table
        var keysPanel = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill };
        keysPanel.Padding = new Padding(0, 2, 0, 0);
        AddHotkeyRow(keysPanel, 0, "Capture", "Alt + Y");
        AddHotkeyRow(keysPanel, 1, "Open Vault", "Ctrl + O");
        AddHotkeyRow(keysPanel, 2, "Settings", "Ctrl + ,");
        AddHotkeyRow(keysPanel, 3, "Quit", "Ctrl + Q");
        left.Controls.Add(keysPanel, 0, 10);

        split.Panel1.Controls.Add(left);

        // =================== RIGHT PANEL ===================
        var right = new TableLayoutPanel();
        right.Dock = DockStyle.Fill;
        right.Padding = new Padding(14);
        right.ColumnCount = 1;
        right.RowCount = 2;
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        right.BackColor = Color.FromArgb(245, 245, 245);

        // Top: clipboard preview
        var previewWrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        previewWrap.BackColor = Color.White;
        previewWrap.Padding = new Padding(10);
        previewWrap.Controls.Add(SectionLabel("CLIPBOARD PREVIEW"), 0, 0);
        _clipPreview = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10),
            BackColor = Color.White,
            BorderStyle = BorderStyle.None
        };
        previewWrap.Controls.Add(_clipPreview, 0, 1);
        right.Controls.Add(previewWrap, 0, 0);

        // Bottom: activity
        var activityWrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        activityWrap.BackColor = Color.FromArgb(30, 30, 30);
        activityWrap.Padding = new Padding(10);
        var activityHeader = SectionLabel("ACTIVITY");
        activityHeader.ForeColor = Color.FromArgb(150, 150, 150);
        activityWrap.Controls.Add(activityHeader, 0, 0);
        _activityList = new ListBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9),
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.FromArgb(0, 200, 0),
            BorderStyle = BorderStyle.None,
            IntegralHeight = false
        };
        activityWrap.Controls.Add(_activityList, 0, 1);
        right.Controls.Add(activityWrap, 0, 1);

        split.Panel2.Controls.Add(right);

        // --- Status strip ---
        var strip = new StatusStrip();
        strip.BackColor = Color.FromArgb(240, 240, 240);
        _statusLabel = new ToolStripStatusLabel { Text = "Ready" };
        _vaultStatusLabel = new ToolStripStatusLabel { Text = "", Spring = true, TextAlign = ContentAlignment.MiddleRight };
        strip.Items.Add(_statusLabel);
        strip.Items.Add(_vaultStatusLabel);
        Controls.Add(strip);
    }

    Label SectionLabel(string text)
    {
        return new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(130, 130, 130),
            Height = 20
        };
    }

    void AddHotkeyRow(TableLayoutPanel parent, int row, string action, string key)
    {
        parent.Controls.Add(new Label
        {
            Text = action,
            ForeColor = Color.FromArgb(120, 120, 120),
            Font = new Font("Segoe UI", 9),
            Dock = DockStyle.Fill,
            Height = 22
        }, 0, row);
        parent.Controls.Add(new Label
        {
            Text = key,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(60, 60, 60),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Height = 22
        }, 1, row);
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O) { OpenVault(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.Q) { _tray.Visible = false; Application.Exit(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.Oemcomma) { ShowSettings(); e.SuppressKeyPress = true; }
    }

    void OpenVault()
    {
        try { Process.Start("explorer.exe", VaultPath); } catch { }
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
        _hotkeyWindow.HotkeyPressed += () => BeginInvoke((Action)CaptureAndSave);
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
    }

    class HotkeyListener : NativeWindow
    {
        public event Action HotkeyPressed;
        private const int WM_HOTKEY = 0x0312;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                if (HotkeyPressed != null)
                    HotkeyPressed();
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
        var json = string.Format("{{\"api_keys\":{0},\"model\":\"{1}\",\"api_url\":\"{2}\",\"vault_path\":\"{3}\",\"provider\":\"{4}\"}}",
            keysJson, _model.Replace("\\", "\\\\").Replace("\"", "\\\""), escUrl, escVault, _provider);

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
        _folderCombo.Items.Add("root");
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
                _suggestedFolder.Text = "📁  —";
                _tray.ShowBalloonTip(2000, "snapnote", "Clipboard is empty.", ToolTipIcon.Warning);
                return;
            }

            _clipPreview.Text = text.Length > 2000 ? text.Substring(0, 2000) + "\n\n[...truncated]" : text;
            _charCount.Text = text.Length + " chars";
            AddEvent(string.Format("Clipboard: {0} chars", text.Length));

            // Step 2: classify
            _statusLabel.Text = "Classifying...";
            var folder = Classify(text);
            _suggestedFolder.Text = "📁  " + folder;
            _suggestedFolder.ForeColor = folder == "root" ? Color.FromArgb(120, 120, 120) : Color.FromArgb(0, 140, 0);
            AddEvent(string.Format("Classified as: {0}", folder));

            // Step 3: auto-save as raw
            _statusLabel.Text = "Saving...";
            var filePath = SaveToFile(text, folder, null);
            var fileName = Path.GetFileName(filePath);
            AddEvent(string.Format("Saved: {0}", fileName));
            _statusLabel.Text = string.Format("Saved to {0} as {1}.md", folder, Path.GetFileNameWithoutExtension(fileName));
            _tray.ShowBalloonTip(2000, "snapnote", string.Format("Saved: {0} in {1}", fileName, folder), ToolTipIcon.Info);

            // Step 4: AI format if not raw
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

            // Step 5: offer open in Obsidian
            var obsPath = "snapnotes";
            if (folder != "root") obsPath += "/" + folder;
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

    string SaveToFile(string text, string folder, string status)
    {
        if (status == null) status = "raw";
        var firstLine = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0] ?? "untitled";
        var safe = new string(Array.FindAll(firstLine.ToCharArray(), c => char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '-' || c == '_'));
        if (safe.Length > 30) safe = safe.Substring(0, 30).Trim();
        if (string.IsNullOrWhiteSpace(safe)) safe = DateTime.Now.ToString("yyyy-MM-dd HHmm");

        if (string.IsNullOrWhiteSpace(folder)) folder = "root";

        var dir = folder == "root" ? VaultPath : Path.Combine(VaultPath, folder);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        var filePath = Path.Combine(dir, safe.Trim() + ".md");
        var created = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        var content = string.Format("---\ncreated: {0}\nsource: clipboard\nstatus: {4}\nfolder: {1}\n---\n# Raw Capture: {2}\n\n{3}",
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
    // AI CLASSIFICATION
    // ================================================================
    string Classify(string text)
    {
        var folders = new List<string>();
        if (Directory.Exists(VaultPath))
            foreach (var d in Directory.GetDirectories(VaultPath))
            {
                var name = Path.GetFileName(d);
                if (!name.StartsWith(".")) folders.Add(name);
            }

        if (folders.Count == 0) return "root";

        var prompt = new StringBuilder();
        prompt.AppendLine("You are a note-subject classifier.");
        prompt.AppendLine("You will receive:");
        prompt.AppendLine("1. A list of valid folder names (one per line), each a topic the user keeps notes on.");
        prompt.AppendLine("2. The text of a single note the user just captured from their clipboard.");
        prompt.AppendLine("Your job: decide which folder the note should be filed under.");
        prompt.AppendLine("Reply with a JSON object in this exact shape and nothing else:");
        prompt.AppendLine("  {\"folder\": \"<name>\"}");
        prompt.AppendLine("Where <name> is either:");
        prompt.AppendLine("- one of the folder names from the list, copied EXACTLY (case-sensitive), or");
        prompt.AppendLine("- \"root\" if nothing matches.");
        prompt.AppendLine("Hard rules: Do not invent new folders. No explanations. No code fences.");
        prompt.AppendLine("VALID FOLDER NAMES:");
        foreach (var f in folders) prompt.AppendLine("  - " + f);
        prompt.AppendLine("NOTE TEXT:");
        prompt.AppendLine(text);

        var result = CallAI(prompt.ToString());
        if (result == null)
        {
            AddEvent("Classification failed — falling back to root");
            return "root";
        }

        try
        {
            var ser = new JavaScriptSerializer();
            var parsed = (Dictionary<string, object>)ser.DeserializeObject(result);
            var predicted = (string)parsed["folder"];
            if (predicted == "root" || folders.Contains(predicted))
            {
                AddEvent("Classified as: " + predicted);
                return predicted;
            }
        }
        catch { }

        AddEvent("Falling back to root");
        return "root";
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
    // ACTIVITY LOG
    // ================================================================
    void AddEvent(string message)
    {
        var line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
        Debug.WriteLine(line);

        if (_activityList != null && !_activityList.IsDisposed)
        {
            if (_activityList.InvokeRequired)
            {
                BeginInvoke((Action<string>)AddEvent, message);
                return;
            }

            _activityList.Items.Add(line);
            _activityList.TopIndex = _activityList.Items.Count - 1;

            while (_activityList.Items.Count > 200)
                _activityList.Items.RemoveAt(0);
        }
    }
}

// ================================================================
// SETTINGS DIALOG
// ================================================================
class SettingsForm : Form
{
    private TextBox _keysBox, _modelBox, _urlBox, _vaultBox;
    private ComboBox _providerCombo;
    private SnapnoteForm _parent;

    public SettingsForm(SnapnoteForm parent)
    {
        _parent = parent;
        Text = "Settings";
        Size = new Size(560, 420);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10);

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2 };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Row 0: Provider
        panel.Controls.Add(new Label { Text = "Provider:", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        _providerCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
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
        panel.Controls.Add(new Label { Text = "API URL:", TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        _urlBox = new TextBox { Text = _parent._apiUrl, Dock = DockStyle.Fill };
        panel.Controls.Add(_urlBox, 1, 1);

        // Row 2: Model
        panel.Controls.Add(new Label { Text = "Model:", TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
        _modelBox = new TextBox { Text = _parent._model, Dock = DockStyle.Fill };
        panel.Controls.Add(_modelBox, 1, 2);

        // Row 3: API Keys
        panel.Controls.Add(new Label { Text = "API Keys\n(one per line)", TextAlign = ContentAlignment.MiddleLeft, Height = 36 }, 0, 3);
        _keysBox = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 70, Font = new Font("Consolas", 9), Dock = DockStyle.Fill };
        _keysBox.Text = string.Join(Environment.NewLine, _parent._apiKeys);
        panel.Controls.Add(_keysBox, 1, 3);

        // Row 4: Vault path
        panel.Controls.Add(new Label { Text = "Vault path:", TextAlign = ContentAlignment.MiddleLeft }, 0, 4);
        _vaultBox = new TextBox { Text = _parent._vaultPath, Dock = DockStyle.Fill };
        panel.Controls.Add(_vaultBox, 1, 4);

        // Row 5: Buttons
        var btnRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft };
        var saveBtn = new Button { Text = "Save", Width = 80, Height = 28 };
        saveBtn.Click += (s, e) => { Save(); Close(); };
        var cancelBtn = new Button { Text = "Cancel", Width = 80, Height = 28 };
        cancelBtn.Click += (s, e) => Close();
        btnRow.Controls.Add(saveBtn);
        btnRow.Controls.Add(cancelBtn);
        panel.Controls.Add(btnRow, 1, 5);

        Controls.Add(panel);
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

        _parent.SaveConfigToDisk();
    }
}
