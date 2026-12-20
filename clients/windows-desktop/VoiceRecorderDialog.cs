using NAudio.Wave;

namespace Freefall.Desktop;

internal sealed class VoiceRecorderDialog : Form
{
    private readonly Label state = new();
    private readonly Button toggle = new();
    private readonly MemoryStream audio = new();
    private WaveInEvent? input;
    private WaveFileWriter? writer;
    private bool recording;
    private TaskCompletionSource<bool>? stopped;

    public byte[] WavData { get; private set; } = [];

    public VoiceRecorderDialog()
    {
        Text = "Freefall · Voice input";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        Size = new Size(430, 230);
        BackColor = Color.FromArgb(17, 21, 30);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        state.Text = "Press Start, speak your request, then press Stop.";
        state.AutoSize = false; state.TextAlign = ContentAlignment.MiddleCenter;
        state.Dock = DockStyle.Top; state.Height = 70;
        Controls.Add(state);
        toggle.Text = "START RECORDING";
        toggle.Size = new Size(190, 48);
        toggle.Location = new Point(112, 100);
        toggle.BackColor = Color.FromArgb(111, 92, 255);
        toggle.ForeColor = Color.White;
        toggle.FlatStyle = FlatStyle.Flat;
        toggle.FlatAppearance.BorderSize = 0;
        toggle.Click += async (_, _) =>
        {
            if (!recording) StartCapture();
            else await StopCaptureAsync(true);
        };
        Controls.Add(toggle);
        var cancel = new Button { Text = "CANCEL", DialogResult = DialogResult.Cancel, Size = new Size(90, 30), Location = new Point(165, 160), BackColor = Color.FromArgb(31, 39, 53), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        Controls.Add(cancel);
        CancelButton = cancel;
        FormClosing += async (_, e) =>
        {
            if (!recording) return;
            e.Cancel = true;
            await StopCaptureAsync(false);
            BeginInvoke(new Action(Close));
        };
    }

    private void StartCapture()
    {
        try
        {
            audio.SetLength(0);
            writer = new WaveFileWriter(audio, new WaveFormat(16000, 16, 1));
            input = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 100 };
            stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            input.DataAvailable += (_, e) => writer?.Write(e.Buffer, 0, e.BytesRecorded);
            input.RecordingStopped += (_, e) =>
            {
                writer?.Dispose(); writer = null;
                input?.Dispose(); input = null;
                recording = false;
                stopped?.TrySetResult(true);
                if (e.Exception is not null) BeginInvoke(new Action(() => state.Text = "Microphone error: " + e.Exception.Message));
            };
            input.StartRecording();
            recording = true;
            state.Text = "● Recording… Speak now.";
            toggle.Text = "STOP & TRANSCRIBE";
            toggle.BackColor = Color.FromArgb(164, 57, 71);
        }
        catch (Exception ex)
        {
            writer?.Dispose(); writer = null;
            input?.Dispose(); input = null;
            MessageBox.Show(this, "Microphone could not start: " + ex.Message, "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            input?.Dispose();
            writer?.Dispose();
            audio.Dispose();
        }
        base.Dispose(disposing);
    }

    private async Task StopCaptureAsync(bool accept)
    {
        if (input is not null && recording)
        {
            recording = false;
            try
            {
                input.StopRecording();
                if (stopped is not null) await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                state.Text = "Could not stop microphone cleanly: " + ex.Message;
                input?.Dispose(); input = null;
                writer?.Dispose(); writer = null;
                WavData = [];
                return;
            }
        }
        writer?.Dispose(); writer = null;
        if (!accept) { WavData = []; return; }
        WavData = audio.ToArray();
        if (WavData.Length < 1000)
        {
            state.Text = "No usable audio captured. Try again.";
            recording = false;
            toggle.Text = "START RECORDING";
            toggle.BackColor = Color.FromArgb(111, 92, 255);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }
}
