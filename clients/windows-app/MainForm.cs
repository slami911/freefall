using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace Freefall.Windows;

internal sealed class MainForm : Form
{
    private readonly TextBox request = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
    private readonly ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox target = new();
    private readonly TextBox output = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false };
    private readonly Button run = new() { Text = "Run task", AutoSize = true };
    private readonly Button stop = new() { Text = "Stop", AutoSize = true, Enabled = false };
    private Process? active;

    public MainForm()
    {
        Text = "Freefall";
        MinimumSize = new Size(760, 560);
        Size = new Size(920, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);

        mode.Items.AddRange(["Dry-run", "Guide", "Background"]);
        mode.SelectedIndex = 0;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 2, RowCount = 7 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        root.Controls.Add(Label("Input mode"), 0, 0);
        root.Controls.Add(mode, 1, 0);
        mode.Dock = DockStyle.Fill;
        root.Controls.Add(Label("Target app (Background)"), 0, 1);
        root.Controls.Add(target, 1, 1);
        target.Dock = DockStyle.Fill;
        root.Controls.Add(Label("Task"), 0, 2);
        root.Controls.Add(request, 0, 3);
        root.SetColumnSpan(request, 2);
        request.Dock = DockStyle.Fill;
        request.PlaceholderText = "Describe what you want Freefall to do on your computer…";
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
        actions.Controls.Add(run);
        actions.Controls.Add(stop);
        root.Controls.Add(actions, 0, 4);
        root.SetColumnSpan(actions, 2);
        root.Controls.Add(output, 0, 5);
        root.SetColumnSpan(output, 2);
        output.Dock = DockStyle.Fill;
        root.Controls.Add(new Label { Text = "Powered by the original Freefall Windows client and brain. Dry-run is the default.", AutoEllipsis = true, Dock = DockStyle.Fill, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft }, 0, 6);
        root.SetColumnSpan(root.GetControlFromPosition(0, 6)!, 2);
        Controls.Add(root);

        mode.SelectedIndexChanged += (_, _) => UpdateMode();
        run.Click += async (_, _) => await RunTask();
        stop.Click += (_, _) => StopTask();
        FormClosing += (_, _) => StopTask();
        UpdateMode();
    }

    private static Control Label(string value) => new Label { Text = value, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };

    private void UpdateMode()
    {
        bool background = mode.SelectedIndex == 2;
        target.Enabled = background;
        if (!background) target.Clear();
    }

    private string FindClient()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "bin", "freefall-windows.exe"),
            Path.Combine(baseDir, "freefall-windows.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "bin", "freefall-windows.exe"))
        ];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("The original freefall-windows.exe was not found beside this application.");
    }

    private async Task RunTask()
    {
        string text = request.Text.Trim();
        if (text.Length == 0) { MessageBox.Show(this, "Enter a task first.", "Freefall"); return; }
        if (mode.SelectedIndex == 2 && string.IsNullOrWhiteSpace(target.Text))
        {
            MessageBox.Show(this, "Background mode needs the target app executable name, for example notepad.", "Freefall");
            return;
        }

        try
        {
            var start = new ProcessStartInfo(FindClient()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AppContext.BaseDirectory };
            start.ArgumentList.Add("--text"); start.ArgumentList.Add(text);
            start.ArgumentList.Add("--mode"); start.ArgumentList.Add(mode.SelectedIndex switch { 1 => "guide", 2 => "background", _ => "dry-run" });
            if (mode.SelectedIndex == 2) { start.ArgumentList.Add("--private"); start.ArgumentList.Add(target.Text.Trim()); }
            active = new Process { StartInfo = start, EnableRaisingEvents = true };
            if (!active.Start()) throw new InvalidOperationException("The Freefall client process did not start.");
            run.Enabled = false; stop.Enabled = true;
            Append("Freefall started. Press Esc twice in the active desktop session to stop it.\r\n");
            Task stdout = Pump(active.StandardOutput);
            Task stderr = Pump(active.StandardError);
            await Task.WhenAll(stdout, stderr, active.WaitForExitAsync());
            Append($"\r\nFreefall exited with code {active.ExitCode}.\r\n");
        }
        catch (Exception ex) { Append($"ERROR: {ex.Message}\r\n"); }
        finally
        {
            active?.Dispose(); active = null;
            if (!IsDisposed) { run.Enabled = true; stop.Enabled = false; }
        }
    }

    private async Task Pump(StreamReader reader)
    {
        while (await reader.ReadLineAsync() is { } line) Append(line + Environment.NewLine);
    }

    private void Append(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => Append(line)); return; }
        output.AppendText(line);
    }

    private void StopTask()
    {
        // The desktop UI exposes only Dry-run, Guide and Background. These modes
        // never use SendInput or hold real keyboard/mouse state, so terminating
        // their child process cannot strand a held Drive-mode input.
        try { if (active is { HasExited: false }) active.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
