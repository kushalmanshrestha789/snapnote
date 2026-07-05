using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// snapnote-setup.cs — self-contained Windows installer.
// Build with windows\build-installer.ps1 (recommended) or manually:
//   csc /nologo /target:winexe
//       /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.dll
//       /resource:snapnote.ps1 /resource:snapclassify.ps1 /resource:snapformat.ps1
//       /resource:snapnote-watcher.ps1 /resource:snapnote-hotkey.cs
//       /resource:classifier_prompt.txt /resource:config.example.json
//       /out:dist\snapnote-setup.exe snapnote-setup.cs

static class SnapnoteSetup
{
    static readonly string BinDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin");
    static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "snapnote");
    static readonly string VaultDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Work", "personal_notes", "snapnotes");
    static readonly string StartupDir =
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    // Resources embedded in snapnote-setup.exe and extracted to ~/.local/bin
    // at install time. Includes both text/script files and the snapnote.exe
    // GUI binary. The text files use stream.CopyTo just like the binary —
    // GetManifestResourceStream returns a Stream regardless of underlying type.
    static readonly string[] Scripts = {
        "snapnote.ps1", "snapclassify.ps1", "snapformat.ps1",
        "snapnote-watcher.ps1", "snapnote-hotkey.cs",
        "snapnote.exe"
    };

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var form = new InstallForm();
        Application.Run(form);

        if (form.Success)
        {
            MessageBox.Show(
                "snapnote installed successfully!\n\nPress Alt+Y to capture your clipboard.",
                "snapnote",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    class InstallForm : Form
    {
        public bool Success { get; private set; }
        private readonly ListBox _log;
        private readonly Button _installBtn;
        private readonly Button _exitBtn;
        private readonly CheckBox _desktopShortcutChk;

        public InstallForm()
        {
            Text = "snapnote Setup";
            Size = new System.Drawing.Size(520, 360);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            var label = new Label
            {
                Text = "This will install snapnote for your user (no admin needed).",
                Location = new System.Drawing.Point(12, 12),
                Size = new System.Drawing.Size(480, 20)
            };
            Controls.Add(label);

            // Desktop shortcut option. Unchecked by default — user opts in.
            // Reads at install time via _desktopShortcutChk.Checked.
            _desktopShortcutChk = new CheckBox
            {
                Text = "Create desktop shortcut to snapnote.exe",
                Location = new System.Drawing.Point(12, 32),
                Size = new System.Drawing.Size(480, 20),
                Checked = false
            };
            Controls.Add(_desktopShortcutChk);

            _log = new ListBox
            {
                Location = new System.Drawing.Point(12, 56),
                Size = new System.Drawing.Size(480, 204),
                ScrollAlwaysVisible = true,
                HorizontalScrollbar = true
            };
            Controls.Add(_log);

            _installBtn = new Button
            {
                Text = "Install",
                Location = new System.Drawing.Point(12, 280),
                Size = new System.Drawing.Size(120, 30)
            };
            _installBtn.Click += (sender, args) => DoInstall();
            Controls.Add(_installBtn);

            _exitBtn = new Button
            {
                Text = "Exit",
                Location = new System.Drawing.Point(372, 280),
                Size = new System.Drawing.Size(120, 30),
                Enabled = false
            };
            _exitBtn.Click += (sender, args) => Close();
            Controls.Add(_exitBtn);
        }

        void Log(string msg)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string>(Log), msg);
                return;
            }
            _log.Items.Add(msg);
            _log.TopIndex = _log.Items.Count - 1;
        }

        void DoInstall()
        {
            _installBtn.Enabled = false;
            Log("snapnote installer starting...");
            Log(string.Format("Bin dir:     {0}", BinDir));
            Log(string.Format("Config dir:  {0}", ConfigDir));
            Log(string.Format("Vault dir:   {0}", VaultDir));
            Log("");

            try
            {
                Step1_Directories();
                Step2_ExtractFiles();
                Step3_Config();
                Step4_Path();
                Step5_WatcherTask();
                Step6_CompileHotkey();
                Step7_StartupShortcut();
                Step8_DesktopShortcut();
                Log("");
                Log("=== install complete ===");
                Success = true;
                _exitBtn.Enabled = true;
            }
            catch (Exception ex)
            {
                Log(string.Format("ERROR: {0}", ex.Message));
                Log("Installation failed. Fix the issue and re-run.");
                _installBtn.Enabled = true;
                _installBtn.Text = "Retry";
            }
        }

        void Step1_Directories()
        {
            Log("[1/8] Creating directories...");
            foreach (var dir in new[] { BinDir, ConfigDir, VaultDir })
            {
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                    Log(string.Format("  Created {0}", dir));
                }
                else
                {
                    Log(string.Format("  Exists  {0}", dir));
                }
            }
        }

        void Step2_ExtractFiles()
        {
            Log("[2/8] Installing scripts and GUI binary...");
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in Scripts)
            {
                var dstPath = Path.Combine(BinDir, name);
                using (var stream = asm.GetManifestResourceStream(name))
                {
                    if (stream == null)
                    {
                        Log(string.Format("  MISSING EMBEDDED: {0}", name));
                        continue;
                    }
                    using (var fs = new FileStream(dstPath, FileMode.Create, FileAccess.Write))
                    {
                        stream.CopyTo(fs);
                    }
                }
                Log(string.Format("  Installed {0}", name));
            }

            // Extract classifier_prompt.txt
            var promptPath = Path.Combine(BinDir, "classifier_prompt.txt");
            using (var stream = asm.GetManifestResourceStream("classifier_prompt.txt"))
            {
                if (stream != null)
                {
                    using (var fs = new FileStream(promptPath, FileMode.Create, FileAccess.Write))
                    {
                        stream.CopyTo(fs);
                    }
                    Log("  Installed classifier_prompt.txt");
                }
            }

            Log(string.Format("  All files -> {0}", BinDir));
        }

        void Step3_Config()
        {
            Log("[3/8] Setting up configuration...");
            var configPath = Path.Combine(ConfigDir, "config.json");
            if (!File.Exists(configPath))
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("config.example.json"))
                {
                    if (stream != null)
                    {
                        using (var fs = new FileStream(configPath, FileMode.Create, FileAccess.Write))
                        {
                            stream.CopyTo(fs);
                        }
                    }
                }
                Log(string.Format("  Created {0} (add your API keys)", configPath));
            }
            else
            {
                Log(string.Format("  Exists  {0} (left unchanged)", configPath));
            }
        }

        void Step4_Path()
        {
            Log("[4/8] Adding to user PATH...");
            var userPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
            if (userPath.IndexOf(BinDir, StringComparison.OrdinalIgnoreCase) < 0)
            {
                var newPath = userPath.TrimEnd(';') + ";" + BinDir;
                Environment.SetEnvironmentVariable("PATH", newPath, EnvironmentVariableTarget.User);
                Log(string.Format("  Added {0} to user PATH", BinDir));
            }
            else
            {
                Log("  Already on PATH");
            }
        }

        void Step5_WatcherTask()
        {
            Log("[5/8] Registering watcher (Task Scheduler)...");
            var taskName = "SnapnoteWatcher";
            var psScript = Path.Combine(BinDir, "snapnote-watcher.ps1");

            // Use PowerShell to register the scheduled task
            var psScriptBlock = string.Format(@"
$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File ""{0}""'
$trigger = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$existing = Get-ScheduledTask -TaskName '{1}' -ErrorAction SilentlyContinue
if ($existing) {{
    Set-ScheduledTask -TaskName '{1}' -Action $action -Trigger $trigger -Principal $principal -Settings $settings
}} else {{
    Register-ScheduledTask -TaskName '{1}' -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description 'snapnote AI auto-formatter watcher'
}}
try {{ Start-ScheduledTask -TaskName '{1}' -ErrorAction SilentlyContinue }} catch {{}}
", psScript, taskName);

            RunPowerShell(psScriptBlock, 60);
            Log(string.Format("  Registered Task Scheduler task '{0}'", taskName));
        }

        void Step6_CompileHotkey()
        {
            Log("[6/8] Compiling hotkey daemon...");

            var csSource = Path.Combine(BinDir, "snapnote-hotkey.cs");
            var exeDest = Path.Combine(BinDir, "snapnote-hotkey.exe");
            var cscPaths = new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "Microsoft.NET", "Framework", "v4.0.30319", "csc.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe")
            };

            string csc = null;
            foreach (var p in cscPaths)
            {
                if (File.Exists(p)) { csc = p; break; }
            }

            if (csc == null)
            {
                // Try finding it via PATH
                var which = RunPowerShellForOutput("(Get-Command csc.exe -ErrorAction SilentlyContinue).Source", 10);
                if (!string.IsNullOrEmpty(which) && File.Exists(which))
                    csc = which;
            }

            if (csc == null)
            {
                Log("  WARNING: C# compiler (csc.exe) not found. Hotkey won't be compiled.");
                Log("  Install .NET Framework 4.x SDK or re-run from the repo.");
                return;
            }

            Log(string.Format("  Compiler: {0}", csc));

            var psi = new ProcessStartInfo
            {
                FileName = csc,
                Arguments = string.Format("/nologo /target:winexe /reference:System.Windows.Forms.dll " +
                    "/reference:System.Drawing.dll /reference:System.dll " +
                    "/out:\"{0}\" \"{1}\"", exeDest, csSource),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var proc = Process.Start(psi))
            {
                proc.WaitForExit(30000);
                var output = proc.StandardOutput.ReadToEnd();
                var error = proc.StandardError.ReadToEnd();

                if (proc.ExitCode == 0 && File.Exists(exeDest))
                {
                    var size = new FileInfo(exeDest).Length;
                    Log(string.Format("  Compiled: {0} ({1:N0} bytes)", exeDest, size));
                }
                else
                {
                    Log(string.Format("  Compilation failed (exit code {0})", proc.ExitCode));
                    if (!string.IsNullOrEmpty(output)) Log("  " + output.Trim());
                    if (!string.IsNullOrEmpty(error)) Log("  " + error.Trim());
                }
            }
        }

        void Step7_StartupShortcut()
        {
            Log("[7/8] Creating startup shortcut...");
            var exePath = Path.Combine(BinDir, "snapnote-hotkey.exe");
            var shortcutPath = Path.Combine(StartupDir, "snapnote-hotkey.lnk");

            if (!File.Exists(exePath))
            {
                Log("  WARNING: snapnote-hotkey.exe not found. Shortcut not created.");
                Log("  Run build-hotkey-exe.ps1 from the repo to compile it.");
                return;
            }

            try
            {
                var shell = Activator.CreateInstance(
                    Type.GetTypeFromProgID("WScript.Shell"));
                var shortcut = shell.GetType().InvokeMember(
                    "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                shortcut.GetType().InvokeMember(
                    "TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exePath });
                shortcut.GetType().InvokeMember(
                    "WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { BinDir });
                shortcut.GetType().InvokeMember(
                    "Description", BindingFlags.SetProperty, null, shortcut, new object[] { "snapnote Alt+Y global hotkey" });
                shortcut.GetType().InvokeMember(
                    "Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Log(string.Format("  Created shortcut -> {0}", shortcutPath));
                Log(string.Format("  Target: {0}", exePath));
            }
            catch (Exception ex)
            {
                Log(string.Format("  Failed to create shortcut: {0}", ex.Message));
                Log("  Create manually: right-click shell:startup, New -> Shortcut, browse to " + exePath);
            }
        }

        // Optional desktop shortcut to the GUI binary. Skipped unless the user
        // checked the box. WScript.Shell COM is the same late-bound pattern
        // used by Step7 — no COMReference needed in csc.
        void Step8_DesktopShortcut()
        {
            if (!_desktopShortcutChk.Checked)
            {
                Log("[8/8] Desktop shortcut: skipped (checkbox unchecked)");
                return;
            }
            var exePath = Path.Combine(BinDir, "snapnote.exe");
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var shortcutPath = Path.Combine(desktopDir, "snapnote.lnk");

            if (!File.Exists(exePath))
            {
                Log("  WARNING: snapnote.exe not found at " + exePath + ". Shortcut not created.");
                Log("  Check the [2/8] log above for extraction errors.");
                return;
            }

            try
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                var shortcut = shell.GetType().InvokeMember(
                    "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                shortcut.GetType().InvokeMember(
                    "TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exePath });
                shortcut.GetType().InvokeMember(
                    "WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { BinDir });
                shortcut.GetType().InvokeMember(
                    "Description", BindingFlags.SetProperty, null, shortcut, new object[] { "snapnote — clipboard-to-Obsidian capture (Alt+Y)" });
                shortcut.GetType().InvokeMember(
                    "Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Log(string.Format("  Created shortcut -> {0}", shortcutPath));
                Log(string.Format("  Target: {0}", exePath));
            }
            catch (Exception ex)
            {
                Log(string.Format("  Failed to create desktop shortcut: {0}", ex.Message));
                Log("  Create manually: right-click desktop, New -> Shortcut, browse to " + exePath);
            }
        }

        static void RunPowerShell(string script, int timeoutSec)
        {
            var bytes = Encoding.Unicode.GetBytes(script);
            var b64 = Convert.ToBase64String(bytes);
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -EncodedCommand {0}", b64),
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using (var proc = Process.Start(psi))
            {
                if (!proc.WaitForExit(timeoutSec * 1000))
                {
                    proc.Kill();
                    proc.WaitForExit();
                }
            }
        }

        static string RunPowerShellForOutput(string script, int timeoutSec)
        {
            var bytes = Encoding.Unicode.GetBytes(script);
            var b64 = Convert.ToBase64String(bytes);
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -EncodedCommand {0}", b64),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true
            };
            using (var proc = Process.Start(psi))
            {
                if (!proc.WaitForExit(timeoutSec * 1000))
                {
                    proc.Kill();
                    proc.WaitForExit();
                }
                return proc.StandardOutput.ReadToEnd().Trim();
            }
        }
    }
}
