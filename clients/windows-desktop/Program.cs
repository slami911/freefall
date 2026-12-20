using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using System.Drawing.Drawing2D;
using System.Text;
using System.Text.Json;

namespace Freefall.Desktop;

internal sealed class AppSettings
{
    public string ClientPath { get; set; } = "";
    public string Mode { get; set; } = "dry-run";
    public string PrivateApp { get; set; } = "";
    public int Seconds { get; set; } = 180;
    public string Provider { get; set; } = "fake";
    public string Model { get; set; } = "demo";
    public string Decider { get; set; } = "local";
    public string Stt { get; set; } = "off";
    public string SttLanguage { get; set; } = "";
    public string SttBaseUrl { get; set; } = "";
    public string BaseUrl { get; set; } = "";
}

internal static class Program
{
    internal static bool SmokeTest { get; private set; }
    internal static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Freefall", "Logs");
    internal static string LogFile => Path.Combine(LogDirectory, "desktop.log");

    [STAThread]
    private static void Main(string[] args)
    {
        SmokeTest = args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);
        WriteTrace("Process entry point reached.");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatal("UI thread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportFatal("Unhandled process exception", e.ExceptionObject as Exception
                ?? new Exception(Convert.ToString(e.ExceptionObject) ?? "Unknown fatal error"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteLog("Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        try
        {
            WriteTrace("Initializing WinForms.");
            ApplicationConfiguration.Initialize();
            WriteTrace("Creating main window.");
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            ReportFatal("Application startup", ex);
        }
    }

    private static void ReportFatal(string source, Exception ex)
    {
        WriteLog(source, ex);
        try
        {
            MessageBox.Show(
                $"Freefall could not continue. A diagnostic log was saved here:\n{LogFile}\n\n{ex.GetType().Name}: {ex.Message}",
                "Freefall - startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    internal static void WriteTrace(string message)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(LogFile, $"[{DateTimeOffset.Now:O}] {message}\r\n");
        }
        catch { }
    }

    internal static void WriteLog(string source, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(LogFile,
                $"[{DateTimeOffset.Now:O}] {source}\r\n{ex}\r\n{new string('-', 72)}\r\n");
        }
        catch { }
    }
}

internal sealed class MainForm : Form
{
    private readonly string settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Freefall", "desktop.json");
    private AppSettings settings = new();
    private readonly bool firstRun;
    private readonly TextBox taskBox = new();
    private readonly ComboBox modeBox = new();
    private readonly TextBox appBox = new();
    private readonly NumericUpDown secondsBox = new();
    private readonly TextBox clientPathBox = new();
    private readonly RichTextBox output = new();
    private readonly Label status = new();
    private readonly Label gpuStatus = new();
    private readonly Button runButton = new();
    private readonly Button stopButton = new();
    private readonly Button settingsButton = new();
    private readonly Button testButton = new();
    private readonly Button talkButton = new();
    private NotifyIcon? trayIcon;
    private const int HotkeyId = 0xF101;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private Process? activeProcess;
    private bool hotkeyRegistered;

    private static readonly Color Back = Color.FromArgb(14, 17, 24);
    private static readonly Color Panel = Color.FromArgb(23, 28, 38);
    private static readonly Color Field = Color.FromArgb(31, 38, 51);
    private static readonly Color Accent = Color.FromArgb(120, 100, 255);
    private static readonly Color Muted = Color.FromArgb(151, 163, 184);
    private static readonly Color White = Color.FromArgb(239, 242, 249);

    public MainForm()
    {
        Program.WriteTrace("MainForm constructor entered.");
        Text = "Freefall";
        Icon = LoadAppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(780, 680);
        Size = new Size(980, 790);
        BackColor = Back;
        ForeColor = White;
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.Sizable;
        DoubleBuffered = true;

        firstRun = !File.Exists(settingsPath);
        Program.WriteTrace("Loading desktop settings.");
        LoadSettings();
        Program.WriteTrace("Initializing optional system tray.");
        BuildTray();
        Program.WriteTrace("Building main window controls.");
        BuildInterface();
        Program.WriteTrace("Checking bundled runtime.");
        // Defer asynchronous UI diagnostics until WinForms has installed its UI synchronization context.
        Program.WriteTrace("NVIDIA detection will start after the window is shown.");
        Program.WriteTrace("MainForm initialization complete.");
        Shown += (_, _) =>
        {
            _ = CheckRuntimeAsync();
            _ = RefreshGpuStatusAsync();
            if (!firstRun || Program.SmokeTest) return;
            SaveSettings();
            BeginInvoke(new Action(() =>
            {
                MessageBox.Show(this,
                    "Welcome to Freefall. You can try the offline demo immediately in Dry run; it needs no API key and sends nothing to a cloud service. Open Settings when you are ready to connect a real cloud or local AI model.",
                    "Welcome to Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information);
                OpenSettings();
            }));
        };
        FormClosing += (_, _) => { SaveSettings(); StopProcess(); if (trayIcon is not null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; } };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
    }

    private static Icon LoadAppIcon()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "freefall.ico");
        try { return File.Exists(path) ? new Icon(path) : SystemIcons.Application; }
        catch (Exception ex)
        {
            Program.WriteLog("Application icon load", ex);
            return SystemIcons.Application;
        }
    }

    private void BuildTray()
    {
        if (Program.SmokeTest)
        {
            Program.WriteTrace("Smoke-test mode; system tray skipped.");
            return;
        }
        // GitHub's headless Windows runner may not have an Explorer notification
        // area. The main window must still work without a tray shell.
        try
        {
            if (Process.GetProcessesByName("explorer").Length == 0)
            {
                Program.WriteTrace("Explorer shell not present; tray icon skipped.");
                return;
            }
            var tray = new NotifyIcon();
            trayIcon = tray;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open Freefall", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
            menu.Items.Add("Talk (Ctrl+Shift+Space)", null, (_, _) => StartVoiceFromShortcut());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Close());
            tray.Icon = LoadAppIcon();
            tray.Text = "Freefall Desktop";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; Activate(); };
            tray.Visible = true;
        }
        catch (Exception ex)
        {
            Program.WriteLog("System tray initialization", ex);
            trayIcon?.Dispose();
            trayIcon = null;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Program.SmokeTest) return;
        hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, ModControl | ModShift | ModNoRepeat, 0x20);
        if (!hotkeyRegistered)
            status.Text = "Global talk shortcut unavailable (Ctrl+Shift+Space is in use)";
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (hotkeyRegistered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            hotkeyRegistered = false;
        }
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
            BeginInvoke(new Action(StartVoiceFromShortcut));
        base.WndProc(ref m);
    }

    private void StartVoiceFromShortcut()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        _ = RunVoiceAsync();
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(26), BackColor = Back };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 245));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Back };
        var title = new Label { Text = "freefall", Font = new Font("Segoe UI Semibold", 27, FontStyle.Bold), ForeColor = White, AutoSize = true, Location = new Point(0, 0) };
        var subtitle = new Label { Text = "DESKTOP AGENT  •  WINDOWS", ForeColor = Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), AutoSize = true, Location = new Point(3, 45) };
        var clientButton = new Button { Text = "LOCATE CLIENT", Size = new Size(125, 32), FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = White, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(520, 16) };
        clientButton.FlatAppearance.BorderSize = 0;
        clientButton.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Select Freefall Windows client", Filter = "Freefall client|freefall-windows.exe|Executable files|*.exe" };
            if (dialog.ShowDialog(this) == DialogResult.OK) { settings.ClientPath = dialog.FileName; SaveSettings(); AppendOutput("Client path saved: " + dialog.FileName + Environment.NewLine); }
        };
        header.Controls.Add(clientButton);
        gpuStatus.Text = "Checking NVIDIA GPU…";
        gpuStatus.ForeColor = Muted;
        gpuStatus.AutoSize = true;
        gpuStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        gpuStatus.Location = new Point(650, 20);
        header.Controls.AddRange([title, subtitle, gpuStatus]);
        root.Controls.Add(header, 0, 0);

        var taskPanel = Card();
        taskPanel.Dock = DockStyle.Fill;
        var taskLabel = LabelText("WHAT SHOULD I DO?");
        taskLabel.Location = new Point(18, 16);
        taskPanel.Controls.Add(taskLabel);
        taskBox.Multiline = true;
        taskBox.AcceptsReturn = true;
        taskBox.ScrollBars = ScrollBars.Vertical;
        taskBox.PlaceholderText = "Describe a task… e.g. Open Notepad and write a short note.";
        StyleField(taskBox);
        taskBox.Location = new Point(18, 45);
        taskBox.Size = new Size(870, 82);
        taskBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        taskPanel.Controls.Add(taskBox);

        var modeLabel = LabelText("MODE");
        modeLabel.Location = new Point(18, 145);
        taskPanel.Controls.Add(modeLabel);
        modeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        modeBox.Items.AddRange(["Dry run (safe preview)", "Guide (you perform actions)", "Background (selected app only)", "Drive (live mouse & keyboard)"]);
        modeBox.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { "dry-run", "guide", "background", "drive" }, settings.Mode));
        StyleCombo(modeBox);
        modeBox.Location = new Point(18, 168);
        modeBox.Size = new Size(280, 34);
        modeBox.SelectedIndexChanged += (_, _) => UpdateModeVisibility();
        taskPanel.Controls.Add(modeBox);

        var appLabel = LabelText("TARGET APP");
        appLabel.Location = new Point(320, 145);
        taskPanel.Controls.Add(appLabel);
        StyleField(appBox);
        appBox.PlaceholderText = "e.g. notepad";
        appBox.Text = settings.PrivateApp;
        appBox.Location = new Point(320, 168);
        appBox.Size = new Size(210, 34);
        taskPanel.Controls.Add(appBox);

        var timeLabel = LabelText("TIME LIMIT");
        timeLabel.Location = new Point(550, 145);
        taskPanel.Controls.Add(timeLabel);
        secondsBox.Minimum = 15;
        secondsBox.Maximum = 3600;
        secondsBox.Increment = 15;
        secondsBox.Value = Math.Clamp(settings.Seconds, 15, 3600);
        secondsBox.Location = new Point(550, 168);
        secondsBox.Size = new Size(105, 34);
        secondsBox.BackColor = Field;
        secondsBox.ForeColor = White;
        secondsBox.BorderStyle = BorderStyle.FixedSingle;
        taskPanel.Controls.Add(secondsBox);
        root.Controls.Add(taskPanel, 0, 1);

        var outputPanel = Card();
        outputPanel.Dock = DockStyle.Fill;
        var outTitle = LabelText("ACTIVITY");
        outTitle.Location = new Point(18, 15);
        outputPanel.Controls.Add(outTitle);
        output.Dock = DockStyle.None;
        output.BackColor = Color.FromArgb(10, 13, 19);
        output.ForeColor = Color.FromArgb(205, 215, 231);
        output.BorderStyle = BorderStyle.None;
        output.Font = new Font("Cascadia Mono", 9.5f);
        output.ReadOnly = true;
        outputPanel.Controls.Add(output);
        output.Location = new Point(18, 42);
        output.Size = new Size(870, 300);
        output.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        root.Controls.Add(outputPanel, 0, 2);

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Back };
        status.Text = "Ready";
        status.ForeColor = Muted;
        status.AutoSize = true;
        status.Location = new Point(2, 14);
        footer.Controls.Add(status);
        testButton.Text = "TEST MODEL";
        StyleButton(testButton, Field);
        testButton.Size = new Size(105, 38);
        testButton.Location = new Point(300, 4);
        testButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        testButton.Click += async (_, _) => await TestProviderAsync();
        footer.Controls.Add(testButton);

        settingsButton.Text = "SETTINGS";
        StyleButton(settingsButton, Field);
        settingsButton.Size = new Size(105, 38);
        settingsButton.Location = new Point(410, 4);
        settingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        settingsButton.Click += (_, _) => OpenSettings();
        footer.Controls.Add(settingsButton);

        talkButton.Text = "TALK";
        StyleButton(talkButton, Color.FromArgb(42, 91, 82));
        talkButton.Size = new Size(105, 38);
        talkButton.Location = new Point(520, 4);
        talkButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        talkButton.Click += async (_, _) => await RunVoiceAsync();
        footer.Controls.Add(talkButton);

        stopButton.Text = "STOP";
        StyleButton(stopButton, Color.FromArgb(61, 42, 49));
        stopButton.Size = new Size(100, 38);
        stopButton.Location = new Point(630, 4);
        stopButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        stopButton.Enabled = false;
        stopButton.Click += (_, _) => StopProcess();
        footer.Controls.Add(stopButton);
        runButton.Text = "RUN TASK  →";
        StyleButton(runButton, Accent);
        runButton.Size = new Size(150, 38);
        runButton.Location = new Point(740, 4);
        runButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        runButton.Click += async (_, _) => await RunTaskAsync();
        footer.Controls.Add(runButton);
        root.Controls.Add(footer, 0, 3);

        UpdateModeVisibility();
        Resize += (_, _) => {
            taskBox.Width = taskPanel.Width - 36;
            output.Width = outputPanel.Width - 36;
            output.Height = outputPanel.Height - 58;
            gpuStatus.Left = Math.Max(640, header.Width - gpuStatus.Width - 4);
            testButton.Left = footer.Width - 570;
            this.settingsButton.Left = footer.Width - 460;
            talkButton.Left = footer.Width - 350;
            stopButton.Left = footer.Width - 240;
            runButton.Left = footer.Width - 140;
        };
        root.PerformLayout();
    }

    private async Task TestProviderAsync()
    {
        if (settings.Provider == "fake")
        {
            MessageBox.Show(this, "The offline demo is ready. It uses a scripted example and does not contact a cloud model.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var provider = settings.Provider switch
        {
            "fake" => "the built-in offline demo on this PC (no cloud service)",
            "ollama" => $"your local Ollama server ({settings.BaseUrl})",
            "lmstudio" => $"your local LM Studio server ({settings.BaseUrl})",
            "vllm" => $"your configured vLLM server ({settings.BaseUrl})",
            "openai-compatible" => $"your configured OpenAI-compatible endpoint ({settings.BaseUrl})",
            "chatgpt" => "your signed-in ChatGPT/Codex CLI",
            _ => $"the {settings.Provider} cloud service"
        };
        if (MessageBox.Show(this,
            $"Send a tiny text-only test request to {provider}? No screen or microphone audio is captured. The provider may charge a small amount for the request.",
            "Test model connection", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;

        var spec = settings.Provider == "chatgpt" ? "chatgpt:" : settings.Provider + ":" + settings.Model;
        await RunPythonCliAsync(new[] { "doctor", "--ping", "--ping-spec", spec }, "Provider test");
    }

    private bool ConfirmTaskConsent(string mode)
    {
        var provider = settings.Provider switch
        {
            "fake" => "the built-in offline demo on this PC",
            "ollama" => $"your local Ollama server ({settings.BaseUrl})",
            "lmstudio" => $"your local LM Studio server ({settings.BaseUrl})",
            "vllm" => $"your configured vLLM server ({settings.BaseUrl})",
            "openai-compatible" => $"your configured OpenAI-compatible endpoint ({settings.BaseUrl})",
            "chatgpt" => "your signed-in ChatGPT/Codex provider",
            _ => $"the {settings.Provider} cloud service"
        };
        var capture = mode == "background"
            ? $"only the selected app window ({appBox.Text.Trim()})"
            : "your full desktop screen";
        var action = mode == "drive"
            ? "Freefall will also control your real mouse and keyboard and can click, type and change things on this PC."
            : mode == "dry-run"
                ? "Dry run previews proposed actions and does not inject mouse or keyboard input."
                : mode == "guide"
                    ? "Guide mode shows suggested actions for you to perform."
                    : "Background mode works inside the selected app without moving your pointer.";
        var safetyRecipient = settings.Decider switch
        {
            "openai" when settings.Provider != "openai" => "OpenAI (cloud safety checker; it receives action details)",
            "openai" => "OpenAI (same provider as the planner)",
            "same" => provider,
            _ => "local/offline safety checker"
        };
        var dataFlow = settings.Provider == "fake"
            ? $"Freefall will capture {capture} locally on this PC. The offline demo uses a scripted response; no screen images, task text or audio are sent to a cloud service. "
            : $"Before the task starts, Freefall will capture {capture} and send screen images, your task prompt and relevant visible app text to {provider}. ";
        var message = $"{dataFlow}\r\nSafety checker: {safetyRecipient}.\r\n\r\n{action}\r\n\r\nYou can stop a run with Esc twice or the STOP button. Continue?";
        return MessageBox.Show(this, message, "Freefall screen-sharing and control consent",
            MessageBoxButtons.YesNo, mode == "drive" ? MessageBoxIcon.Warning : MessageBoxIcon.Information) == DialogResult.Yes;
    }

    private async Task RunTaskAsync()
    {
        var task = taskBox.Text.Trim();
        if (task.Length == 0) { MessageBox.Show(this, "Enter a task first.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        var mode = modeBox.SelectedIndex switch { 1 => "guide", 2 => "background", 3 => "drive", _ => "dry-run" };
        if (settings.Provider == "fake" && mode != "dry-run")
        {
            MessageBox.Show(this, "The offline demo is limited to Dry run. Select a real AI provider before using Guide, Background or Drive modes.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (mode == "background" && string.IsNullOrWhiteSpace(appBox.Text))
        {
            MessageBox.Show(this, "Background mode requires a target app name, for example: notepad.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!ConfirmTaskConsent(mode)) return;
        if (mode == "drive")
        {
            await RunDriveCliAsync(task);
            return;
        }
        var client = ResolveClient();
        if (client is null)
        {
            MessageBox.Show(this, "Could not find freefall-windows.exe. Install the complete Freefall Windows package first.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        SaveSettings();
        output.Clear();
        AppendOutput("Starting Freefall…\r\n");
        var start = new ProcessStartInfo(client) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("--brain");
        start.ArgumentList.Add($"ws://127.0.0.1:{FindFreePort()}/v1/session");
        // The desktop has already obtained explicit consent in ConfirmTaskConsent.
        // Pass --yes so the headless Rust client does not wait for terminal input.
        start.ArgumentList.Add("--yes");
        start.ArgumentList.Add("--text"); start.ArgumentList.Add(task);
        start.ArgumentList.Add("--mode"); start.ArgumentList.Add(mode);
        start.ArgumentList.Add("--seconds"); start.ArgumentList.Add(((int)secondsBox.Value).ToString());
        if (mode == "background") { start.ArgumentList.Add("--private"); start.ArgumentList.Add(appBox.Text.Trim()); }
        ApplyCredentials(start);

        try
        {
            activeProcess = new Process { StartInfo = start, EnableRaisingEvents = true };
            activeProcess.OutputDataReceived += (_, e) => { if (e.Data is not null) PostToUi(() => AppendOutput(e.Data + Environment.NewLine)); };
            activeProcess.ErrorDataReceived += (_, e) => { if (e.Data is not null) PostToUi(() => AppendOutput("[!] " + e.Data + Environment.NewLine)); };
            activeProcess.Exited += (_, _) => PostToUi(() =>
            {
                var code = activeProcess?.ExitCode ?? -1;
                AppendOutput($"\r\nProcess finished (exit code {code}).\r\n");
                status.Text = code == 0 ? "Task finished" : "Task stopped or failed";
                status.ForeColor = code == 0 ? Color.LightGreen : Color.Orange;
                SetBusy(false);
                activeProcess?.Dispose();
                activeProcess = null;
            });
            SetBusy(true);
            status.Text = "Running…";
            status.ForeColor = Color.LightGreen;
            activeProcess.Start();
            activeProcess.BeginOutputReadLine();
            activeProcess.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            AppendOutput("Failed to start: " + ex.Message + Environment.NewLine);
            SetBusy(false);
        }
        await Task.CompletedTask;
    }

    private void StopProcess()
    {
        var process = activeProcess;
        if (process is null) return;
        try
        {
            if (process.HasExited) return;
            // Do not synthesize Esc into whichever application happens to be
            // foreground: that could dismiss a dialog in the user's app.
            // The Stop button owns this process tree; the agent's global
            // double-Esc hook remains available as the keyboard kill switch.
            AppendOutput("Stopping the Freefall process tree…\r\n");
            process.Kill(true);
            if (!process.WaitForExit(5000))
                AppendOutput("The agent process did not exit within five seconds.\r\n");
        }
        catch (Exception ex) { AppendOutput("Stop: " + ex.Message + Environment.NewLine); }
    }

    private void PostToUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void SetBusy(bool busy) { runButton.Enabled = !busy; talkButton.Enabled = !busy; settingsButton.Enabled = !busy; testButton.Enabled = !busy; stopButton.Enabled = busy; }
    private void AppendOutput(string line) { if (!IsDisposed) { output.AppendText(line); output.SelectionStart = output.TextLength; output.ScrollToCaret(); } }
    private Panel Card() => new() { BackColor = Panel, Padding = new Padding(18), Margin = new Padding(0) };
    private Label LabelText(string value) => new() { Text = value, AutoSize = true, ForeColor = Muted, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
    private void StyleField(TextBox box) { box.BackColor = Field; box.ForeColor = White; box.BorderStyle = BorderStyle.FixedSingle; box.Font = new Font("Segoe UI", 10); box.Padding = new Padding(8); }
    private void StyleCombo(ComboBox box) { box.BackColor = Field; box.ForeColor = White; box.FlatStyle = FlatStyle.Flat; }
    private void StyleButton(Button button, Color color) { button.BackColor = color; button.ForeColor = Color.White; button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0; button.Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold); button.Cursor = Cursors.Hand; }

    private void UpdateModeVisibility()
    {
        var bg = modeBox.SelectedIndex == 2;
        appBox.Enabled = bg;
        appBox.BackColor = bg ? Field : Panel;
    }

    private void OpenSettings()
    {
        using var dialog = new SettingsDialog(settings);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SaveSettings();
            AppendOutput("Settings saved. Provider: " + settings.Provider + ":" + settings.Model + Environment.NewLine);
        }
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private void ApplyCredentials(ProcessStartInfo start)
    {
        var providerSpec = settings.Provider == "chatgpt" ? "chatgpt:" : settings.Provider + ":" + settings.Model;
        var deciderSpec = settings.Decider switch { "openai" => "openai:gpt-6-luna", "same" => providerSpec, _ => "local" };
        start.Environment["FREEFALL_PROVIDER"] = providerSpec;
        start.Environment["FREEFALL_DECIDER"] = deciderSpec;
        start.Environment["FREEFALL_STT"] = settings.Stt;
        start.Environment["FREEFALL_STT_LANGUAGE"] = settings.SttLanguage;
        var speechVendor = settings.Stt.Split(':', 2)[0];
        if (speechVendor == "whisper-local")
            start.Environment["FREEFALL_WHISPER_LOCAL_BASE_URL"] = settings.SttBaseUrl;
        else if (speechVendor == "openai-compatible")
            start.Environment["FREEFALL_OPENAI_COMPATIBLE_BASE_URL"] =
                settings.Provider == "openai-compatible" ? settings.BaseUrl : settings.SttBaseUrl;
        start.Environment["FREEFALL_MAX_SECONDS"] = Math.Clamp(settings.Seconds, 15, 3600).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (settings.Provider is "ollama" or "lmstudio" or "vllm" or "openai-compatible")
            start.Environment["FREEFALL_" + settings.Provider.ToUpperInvariant().Replace("-", "_") + "_BASE_URL"] = settings.BaseUrl;
        var env = settings.Provider switch
        {
            "openai" => "OPENAI_API_KEY",
            "anthropic" => "ANTHROPIC_API_KEY",
            "gemini" => "GEMINI_API_KEY",
            "openrouter" => "OPENROUTER_API_KEY",
            "deepseek" => "DEEPSEEK_API_KEY",
            "openai-compatible" => "OPENAI_COMPATIBLE_API_KEY",
            _ => ""
        };
        if (env.Length > 0 && WindowsCredentialStore.Read(env) is { Length: > 0 } secret) start.Environment[env] = secret;
        foreach (var name in new[] { "OPENAI_API_KEY", "GEMINI_API_KEY", "DEEPSEEK_API_KEY", "OPENROUTER_API_KEY", "ANTHROPIC_API_KEY", "AI_GATEWAY_API_KEY", "OLLAMA_API_KEY", "OPENAI_COMPATIBLE_API_KEY" })
            if (WindowsCredentialStore.Read(name) is { Length: > 0 } value) start.Environment[name] = value;
    }

    private string? ResolvePython()
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "brain", "python", "python.exe")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Freefall", "brain", "python", "python.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private async Task RunVoiceAsync()
    {
        if (settings.Provider == "fake")
        {
            MessageBox.Show(this, "The offline demo is text-only. Select a real planner in Settings to use voice tasks.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenSettings();
            return;
        }
        if (settings.Stt == "off")
        {
            MessageBox.Show(this, "Speech recognition is disabled. Choose a speech provider in Settings.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            OpenSettings();
            return;
        }

        var speechVendor = settings.Stt.Split(':', 2)[0];
        var localAudio = speechVendor == "whisper-local" || speechVendor is "parakeet" or "canary" or "whisper";
        var destination = localAudio
            ? "Audio will stay on this PC and be sent only to your configured local speech server."
            : speechVendor == "openai-compatible"
                ? "Audio will be sent to your configured OpenAI-compatible speech endpoint (which may be local or remote)."
                : $"Audio will be sent to the selected speech provider ({settings.Stt}) for transcription.";
        if (MessageBox.Show(this,
            $"{destination}\r\nThe recognized text is then sent to your selected Freefall planner. The WAV recording is temporarily stored on this PC during transcription and deleted afterwards; a sudden crash could leave the temporary file. Screen images are captured only after you start the task, according to its mode. Continue?",
            "Voice privacy notice", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;

        var python = ResolvePython();
        var helper = Path.Combine(AppContext.BaseDirectory, "transcribe.py");
        if (python is null || !File.Exists(helper))
        {
            MessageBox.Show(this, "The bundled speech runtime is incomplete. Reinstall the latest Freefall Windows package.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var recorder = new VoiceRecorderDialog();
        if (recorder.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            status.Text = "Transcribing voice…";
            SetBusy(true);
            var transcript = await VoiceTranscriber.TranscribeAsync(
                python, helper, recorder.WavData, settings.Stt, settings.SttLanguage, ApplyCredentials);
            taskBox.Text = transcript;
            AppendOutput("Recognized: " + transcript + Environment.NewLine);
            SetBusy(false);
            await RunTaskAsync();
        }
        catch (Exception ex)
        {
            SetBusy(false);
            AppendOutput("Voice transcription error: " + ex.Message + Environment.NewLine);
            MessageBox.Show(this, ex.Message, "Freefall voice input", MessageBoxButtons.OK, MessageBoxIcon.Error);
            status.Text = "Voice input failed";
        }
    }

    private async Task RunDriveCliAsync(string task)
    {
        var python = ResolvePython();
        if (python is null)
        {
            MessageBox.Show(this, "The bundled Freefall Python runtime was not found. Install the complete Freefall Windows package first.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var runsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Freefall", "runs");
        Directory.CreateDirectory(runsDirectory);
        var start = new ProcessStartInfo(python)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // The MSI lives under Program Files (read-only for standard users).
            // Give the brain a writable per-user working directory for any
            // relative paths used by the CLI and its dependencies.
            WorkingDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Freefall")
        };
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add("-B");
        start.ArgumentList.Add("-m");
        start.ArgumentList.Add("freefall.cli");
        foreach (var arg in new[] { "run", "--runs-dir", runsDirectory, "--live", "--yes-live", "--text", task })
            start.ArgumentList.Add(arg);
        ApplyCredentials(start);

        using var process = new Process { StartInfo = start };
        try
        {
            output.Clear();
            AppendOutput("Drive task starting… per-action confirmations will appear here.\r\n");
            if (!process.Start()) throw new InvalidOperationException("Could not start the Freefall Drive process.");
            activeProcess = process;
            SetBusy(true);
            status.Text = "Drive mode running…";
            status.ForeColor = Color.LightGreen;

            var outputTask = PumpDriveOutputAsync(process);
            var errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await outputTask;
            var error = await errorTask;
            if (!string.IsNullOrWhiteSpace(error))
                AppendOutput("[!] " + error.Trim() + Environment.NewLine);
            var code = process.ExitCode;
            AppendOutput($"\r\nDrive task finished (exit code {code}).\r\n");
            status.Text = code == 0 ? "Drive task finished" : "Drive task stopped or failed";
            status.ForeColor = code == 0 ? Color.LightGreen : Color.Orange;
        }
        catch (Exception ex)
        {
            AppendOutput("Drive task failed: " + ex.Message + Environment.NewLine);
            status.Text = "Drive task failed";
            status.ForeColor = Color.Orange;
        }
        finally
        {
            if (ReferenceEquals(activeProcess, process)) activeProcess = null;
            SetBusy(false);
        }
    }

    private async Task PumpDriveOutputAsync(Process process)
    {
        const string promptEnd = "Run it? [y/N] ";
        var buffer = new char[512];
        var pending = new StringBuilder();
        while (true)
        {
            var count = await process.StandardOutput.ReadAsync(buffer.AsMemory());
            if (count == 0) break;
            var chunk = new string(buffer, 0, count);
            PostToUi(() => AppendOutput(chunk));
            pending.Append(chunk);

            while (true)
            {
                var text = pending.ToString();
                var end = text.IndexOf(promptEnd, StringComparison.Ordinal);
                if (end < 0) break;
                var start = text.LastIndexOf("[confirm]", end, StringComparison.Ordinal);
                if (start < 0) start = Math.Max(0, end - 400);
                var prompt = text[start..(end + promptEnd.Length)];
                var accepted = AskDriveConfirmation(prompt);
                await process.StandardInput.WriteLineAsync(accepted ? "y" : "n");
                await process.StandardInput.FlushAsync();
                pending.Remove(0, end + promptEnd.Length);
            }
            if (pending.Length > 4096) pending.Remove(0, pending.Length - 1024);
        }
    }

    private bool AskDriveConfirmation(string prompt)
    {
        if (IsDisposed || !IsHandleCreated) return false;
        var detail = prompt.Replace("[confirm]", "", StringComparison.Ordinal)
            .Replace("Run it? [y/N]", "", StringComparison.Ordinal).Trim();
        bool Ask()
            => MessageBox.Show(this,
                $"Freefall requests permission for this action:\r\n\r\n{detail}\r\n\r\nAllow this one action?",
                "Confirm high-risk action", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        try { return InvokeRequired ? (bool)Invoke(new Func<bool>(Ask)) : Ask(); }
        catch (InvalidOperationException) { return false; }
    }

    private async Task RunPythonCliAsync(string[] arguments, string label)
    {
        var python = ResolvePython();
        if (python is null)
        {
            MessageBox.Show(this, "The bundled Freefall Python runtime was not found. Install the complete Freefall Windows package first.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var start = new ProcessStartInfo(python) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("-I"); start.ArgumentList.Add("-B"); start.ArgumentList.Add("-m"); start.ArgumentList.Add("freefall.cli");
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        ApplyCredentials(start);
        output.Clear();
        AppendOutput(label + " starting…\r\n");
        try
        {
            activeProcess = new Process { StartInfo = start, EnableRaisingEvents = true };
            activeProcess.OutputDataReceived += (_, e) => { if (e.Data is not null) PostToUi(() => AppendOutput(e.Data + Environment.NewLine)); };
            activeProcess.ErrorDataReceived += (_, e) => { if (e.Data is not null) PostToUi(() => AppendOutput("[!] " + e.Data + Environment.NewLine)); };
            activeProcess.Exited += (_, _) => PostToUi(() =>
            {
                var code = activeProcess?.ExitCode ?? -1;
                AppendOutput($"\r\n{label} finished (exit code {code}).\r\n");
                status.Text = code == 0 ? label + " finished" : label + " stopped or failed";
                status.ForeColor = code == 0 ? Color.LightGreen : Color.Orange;
                SetBusy(false);
                activeProcess?.Dispose(); activeProcess = null;
            });
            SetBusy(true);
            status.Text = label + " running…";
            status.ForeColor = Color.LightGreen;
            activeProcess.Start();
            activeProcess.BeginOutputReadLine();
            activeProcess.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            AppendOutput(label + " failed: " + ex.Message + Environment.NewLine);
            SetBusy(false);
        }
        await Task.CompletedTask;
    }

    private string? ResolveClient()
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.ClientPath)) candidates.Add(settings.ClientPath);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "bin", "freefall-windows.exe"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "freefall-windows.exe"));
        // The desktop executable is installed in <root>\\desktop; the client is a sibling in <root>\\bin.
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "bin", "freefall-windows.exe")));
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        candidates.Add(Path.Combine(pf, "Freefall", "bin", "freefall-windows.exe"));
        candidates.Add(Path.Combine(pf, "Freefall", "freefall-windows.exe"));
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var folder in path.Split(Path.PathSeparator)) candidates.Add(Path.Combine(folder.Trim(), "freefall-windows.exe"));
        return candidates.FirstOrDefault(File.Exists);
    }

    private async Task CheckRuntimeAsync()
    {
        var client = ResolveClient();
        var python = ResolvePython();
        var helper = Path.Combine(AppContext.BaseDirectory, "transcribe.py");
        var missing = new List<string>();
        if (client is null) missing.Add("Windows control client");
        if (python is null) missing.Add("bundled Python brain");
        if (!File.Exists(helper)) missing.Add("voice transcription helper");
        if (missing.Count > 0)
        {
            status.Text = "Installation incomplete";
            status.ForeColor = Color.Orange;
            AppendOutput("Missing runtime components: " + string.Join(", ", missing) + Environment.NewLine);
            AppendOutput("Repair or reinstall the complete Freefall Windows package.\r\n");
            Program.WriteTrace("Runtime files missing: " + string.Join(", ", missing));
            return;
        }

        status.Text = "Checking runtime…";
        status.ForeColor = Muted;
        AppendOutput("Runtime files found. Running executable self-tests…\r\n");
        Program.WriteTrace("Runtime self-test started. Client: " + client + "; Python: " + python);

        var clientProbe = await ProbeExecutableAsync(client, new[] { "--help" }, TimeSpan.FromSeconds(8));
        var pythonProbe = await ProbeExecutableAsync(python, new[]
        {
            "-I", "-B", "-c",
            "import freefall.cli, pywintypes, win32api, win32con, win32job, mcp.os.win32.utilities; print('Freefall brain imports OK')"
        }, TimeSpan.FromSeconds(15));

        if (IsDisposed || !IsHandleCreated) return;
        var failures = new List<string>();
        if (!clientProbe.Success)
        {
            failures.Add("Windows control client could not start or failed its --help test");
            AppendOutput("Client self-test failed: " + clientProbe.Detail + Environment.NewLine);
            Program.WriteTrace("Client self-test failed: " + clientProbe.Detail);
        }
        else AppendOutput("Windows control client: OK\r\n");

        if (!pythonProbe.Success)
        {
            failures.Add("Python brain or one of its Windows dependencies could not load");
            AppendOutput("Python brain self-test failed: " + pythonProbe.Detail + Environment.NewLine);
            Program.WriteTrace("Python brain self-test failed: " + pythonProbe.Detail);
        }
        else AppendOutput("Python brain and Windows dependencies: OK\r\n");

        if (failures.Count > 0)
        {
            status.Text = "Runtime self-test failed";
            status.ForeColor = Color.Orange;
            AppendOutput("Diagnosis: " + string.Join("; ", failures) + Environment.NewLine);
            AppendOutput("Open the diagnostic log for full details: " + Program.LogFile + Environment.NewLine);
            return;
        }

        var keyEnv = settings.Provider switch
        {
            "openai" => "OPENAI_API_KEY",
            "anthropic" => "ANTHROPIC_API_KEY",
            "gemini" => "GEMINI_API_KEY",
            "openrouter" => "OPENROUTER_API_KEY",
            "deepseek" => "DEEPSEEK_API_KEY",
            "vercel" => "AI_GATEWAY_API_KEY",
            _ => ""
        };
        var keyAvailable = keyEnv.Length > 0 &&
            (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(keyEnv)) ||
             WindowsCredentialStore.Read(keyEnv) is not null);
        if (keyEnv.Length > 0 && !keyAvailable)
        {
            status.Text = "Provider API key required";
            status.ForeColor = Color.Orange;
            AppendOutput($"Setup required: save {keyEnv} in SETTINGS before testing this cloud provider.\r\n");
            AppendOutput("You can also select Offline demo (no API key or network) in Settings to verify the installed app.\r\n");
        }
        else
        {
            status.Text = settings.Provider == "fake" ? "Ready · offline demo" : "Ready · runtime verified";
            status.ForeColor = Color.LightGreen;
        }
        Program.WriteTrace("Runtime self-test completed successfully.");
    }

    private static async Task<(bool Success, string Detail)> ProbeExecutableAsync(
        string executable, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = AppContext.BaseDirectory
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = new Process { StartInfo = start };
            if (!process.Start()) return (false, "Process.Start returned false.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            using var timeoutSource = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                await process.WaitForExitAsync();
                return (false, "The executable did not respond before the timeout.");
            }
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var detail = string.Join(Environment.NewLine,
                new[] { stdout.Trim(), stderr.Trim() }.Where(value => value.Length > 0));
            if (process.ExitCode != 0)
                return (false, $"Exit code {process.ExitCode}. {detail}".Trim());
            return (true, detail.Length == 0 ? "OK" : detail);
        }
        catch (Exception ex)
        {
            return (false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsPath))
                settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsPath)) ?? new();
        }
        catch (Exception ex)
        {
            settings = new();
            try
            {
                Directory.CreateDirectory(Program.LogDirectory);
                File.AppendAllText(Program.LogFile, $"[{DateTimeOffset.Now:O}] Settings file could not be read: {ex}\r\n");
            }
            catch { }
        }
        settings.ClientPath ??= "";
        settings.Mode ??= "dry-run";
        settings.PrivateApp ??= "";
        settings.Provider ??= "openrouter";
        settings.Model ??= "google/gemini-3.1-flash-lite";
        settings.Decider ??= "local";
        settings.Stt ??= "openai:gpt-4o-mini-transcribe";
        settings.SttLanguage ??= "";
        settings.SttBaseUrl ??= "";
        settings.BaseUrl ??= "";
        clientPathBox.Text = settings.ClientPath;
    }

    private void SaveSettings()
    {
        settings.Mode = modeBox.SelectedIndex switch { 1 => "guide", 2 => "background", 3 => "drive", _ => "dry-run" };
        settings.PrivateApp = appBox.Text.Trim();
        settings.Seconds = (int)secondsBox.Value;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            File.WriteAllText(settingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { AppendOutput("Could not save preferences: " + ex.Message + Environment.NewLine); }
    }

    private async Task RefreshGpuStatusAsync()
    {
        gpuStatus.Text = "Checking NVIDIA GPU…";
        var result = await Task.Run(() =>
        {
            try
            {
                var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
                var candidates = new[]
                {
                    Path.Combine(programFiles, "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe"),
                    Path.Combine(system, "nvidia-smi.exe")
                };
                var nvidiaSmi = candidates.FirstOrDefault(File.Exists) ?? "nvidia-smi";
                var start = new ProcessStartInfo(nvidiaSmi, "--query-gpu=name --format=csv,noheader")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(start);
                if (p is null) return (Found: false, Name: "");
                if (!p.WaitForExit(2500))
                {
                    try { p.Kill(true); } catch { }
                    return (Found: false, Name: "");
                }
                var name = p.StandardOutput.ReadToEnd().Trim();
                return (Found: p.ExitCode == 0 && name.Length > 0, Name: name);
            }
            catch { return (Found: false, Name: ""); }
        });
        if (IsDisposed || !IsHandleCreated) return;
        gpuStatus.Text = result.Found ? "NVIDIA  •  " + result.Name : "NVIDIA GPU not detected";
        gpuStatus.ForeColor = result.Found ? Color.LightGreen : Muted;
    }
}
