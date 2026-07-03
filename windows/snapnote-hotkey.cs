using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class SnapnoteHotkey
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_Y = 0x59;
    private const int HOTKEY_ID = 1;

    private static NotifyIcon _tray;
    private static LogWindow _window;
    private static HotkeyWindow _hw;
    private static bool _hotkeyRegistered;

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        _tray = new NotifyIcon();
        _tray.Icon = SystemIcons.Application;
        _tray.Text = "snapnote (Alt+Y)";
        _tray.Visible = true;
        _tray.DoubleClick += (s, e) => ToggleWindow();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Show Log", null, (s, e) => ShowWindow());
        menu.Items.Add("-");
        menu.Items.Add("Exit", null, (s, e) => { _tray.Visible = false; Application.Exit(); });
        _tray.ContextMenuStrip = menu;

        _window = new LogWindow();
        _window.FormClosed += (s, e) => { _window.Hide(); _window.ShowInTaskbar = false; };
        _window.Show();
        _window.ShowInTaskbar = false;

        _hw = new HotkeyWindow();
        if (!RegisterHotKey(_hw.Handle, HOTKEY_ID, MOD_ALT | MOD_NOREPEAT, VK_Y))
        {
            Log("ERROR: Failed to register Alt+Y hotkey. Another app may have it reserved.");
            Log("       Close other apps and restart snapnote-hotkey.exe.");
            _tray.ShowBalloonTip(5000, "snapnote", "Failed to register Alt+Y hotkey.", ToolTipIcon.Error);
            Application.Run();
            return;
        }
        _hotkeyRegistered = true;
        _tray.ShowBalloonTip(2000, "snapnote", "Alt+Y hotkey active. Click tray icon to open log.", ToolTipIcon.Info);

        var vault = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Work", "personal_notes", "snapnotes");
        var scriptPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "bin", "snapnote.ps1");

        Log("snapnote hotkey daemon started");
        Log(string.Format("Hotkey:      Alt+Y ({0})", _hotkeyRegistered ? "registered" : "FAILED"));
        Log(string.Format("Script:      {0}  [{1}]", scriptPath, File.Exists(scriptPath) ? "found" : "MISSING"));
        Log(string.Format("Vault:       {0}  [{1}]", vault, Directory.Exists(vault) ? "found" : "will be created"));
        Log("Ready. Press Alt+Y to capture clipboard.");

        Application.Run();
    }

    static void Log(string message)
    {
        var line = string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
        if (_window != null && !_window.IsDisposed && _window.Ready)
            _window.AppendLog(line);
        else
            _window.BufferLog(line);
        Debug.WriteLine(line);
    }

    static void ShowWindow()
    {
        if (_window != null && !_window.IsDisposed)
        {
            _window.Show();
            _window.ShowInTaskbar = true;
            _window.Activate();
        }
    }

    static void ToggleWindow()
    {
        if (_window != null && !_window.IsDisposed && _window.Visible)
        {
            _window.Hide();
            _window.ShowInTaskbar = false;
        }
        else
        {
            ShowWindow();
        }
    }

    static void OnHotkey()
    {
        Log("Alt+Y pressed — launching snapnote.ps1...");

        var scriptPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "bin", "snapnote.ps1");
        var binDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "bin");
        var configPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "snapnote", "config.json");

        if (!File.Exists(scriptPath))
        {
            Log(string.Format("ERROR: snapnote.ps1 not found at {0}", scriptPath));
            Log("       Re-run installer or run build-installer.ps1.");
            _tray.ShowBalloonTip(5000, "snapnote", "snapnote.ps1 not found. Re-run installer.", ToolTipIcon.Error);
            return;
        }

        if (!File.Exists(configPath))
        {
            Log(string.Format("WARNING: config.json not found at {0}", configPath));
            Log("         Run installer or copy config.example.json and add your API key.");
        }

        try
        {
            var psi = new ProcessStartInfo();
            psi.FileName = "powershell.exe";
            psi.Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\"",
                scriptPath);
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WorkingDirectory = binDir;
            var proc = Process.Start(psi);
            Log(string.Format("Launched PowerShell (PID {0}). Check log window for output.", proc.Id));
        }
        catch (Exception ex)
        {
            Log(string.Format("ERROR: Failed to launch snapnote.ps1: {0}", ex.Message));
            _tray.ShowBalloonTip(5000, "snapnote",
                string.Format("Launch failed: {0}", ex.Message), ToolTipIcon.Error);
        }
    }

    class LogWindow : Form
    {
        private readonly TextBox _logBox;
        private readonly Button _clearBtn;
        private readonly Button _closeBtn;
        private readonly Label _statusLabel;
        private readonly System.Collections.Generic.List<string> _buffer;
        private int _lineCount;
        private bool _ready;

        public bool Ready { get { return _ready; } }

        public LogWindow()
        {
            _buffer = new System.Collections.Generic.List<string>();
            Text = "snapnote — Hotkey Log";
            Size = new Size(620, 420);
            StartPosition = FormStartPosition.Manual;
            Location = new Point(
                Screen.PrimaryScreen.WorkingArea.Right - 640,
                Screen.PrimaryScreen.WorkingArea.Bottom - 440);
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            ShowInTaskbar = false;
            MinimizeBox = false;

            _statusLabel = new Label
            {
                Text = "Alt+Y  |  Status: waiting...",
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(4, 2, 0, 0),
                BackColor = Color.FromArgb(240, 240, 240),
                Font = new Font("Consolas", 9)
            };
            Controls.Add(_statusLabel);

            _logBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9),
                BackColor = Color.Black,
                ForeColor = Color.Lime,
                WordWrap = false,
                ScrollBars = ScrollBars.Vertical
            };
            Controls.Add(_logBox);

            var bottomPanel = new Panel
            {
                Height = 36,
                Dock = DockStyle.Bottom,
                BackColor = Color.FromArgb(240, 240, 240)
            };

            _clearBtn = new Button
            {
                Text = "Clear Log",
                Location = new Point(6, 6),
                Size = new Size(80, 24),
                FlatStyle = FlatStyle.Flat
            };
            _clearBtn.Click += (s, e) => { _logBox.Clear(); _lineCount = 0; };
            bottomPanel.Controls.Add(_clearBtn);

            _closeBtn = new Button
            {
                Text = "Hide to Tray",
                Location = new Point(520, 6),
                Size = new Size(90, 24),
                FlatStyle = FlatStyle.Flat
            };
            _closeBtn.Click += (s, e) => { Hide(); ShowInTaskbar = false; };
            bottomPanel.Controls.Add(_closeBtn);

            Controls.Add(bottomPanel);

            Shown += (s, e) =>
            {
                _ready = true;
                _statusLabel.Text = "Alt+Y  |  Status: active";
                _statusLabel.BackColor = Color.FromArgb(220, 255, 220);
                foreach (var l in _buffer)
                    AppendLog(l);
                _buffer.Clear();
            };
        }

        public void BufferLog(string line)
        {
            if (_buffer != null)
                _buffer.Add(line);
        }

        public void AppendLog(string line)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string>(AppendLog), line);
                return;
            }

            _logBox.AppendText(line + Environment.NewLine);
            _lineCount++;
            _logBox.SelectionStart = _logBox.Text.Length;
            _logBox.ScrollToCaret();

            if (_lineCount > 500)
            {
                var idx = _logBox.Text.IndexOf(Environment.NewLine) + Environment.NewLine.Length;
                if (idx > 0 && idx < _logBox.Text.Length)
                {
                    _logBox.Text = _logBox.Text.Substring(idx);
                    _lineCount--;
                }
            }
        }
    }

    class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int WM_HOTKEY = 0x0312;

        public HotkeyWindow()
        {
            var cp = new CreateParams();
            cp.Caption = "snapnote-hotkey";
            cp.ExStyle = 0x80;
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                OnHotkey();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            DestroyHandle();
        }
    }
}
