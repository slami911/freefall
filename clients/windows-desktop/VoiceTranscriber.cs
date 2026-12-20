using System.Diagnostics;

namespace Freefall.Desktop;

internal static class VoiceTranscriber
{
    public static async Task<string> TranscribeAsync(
        string pythonPath,
        string helperPath,
        byte[] wav,
        string stt,
        string language,
        Action<ProcessStartInfo> configure,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(pythonPath))
            throw new FileNotFoundException("The bundled Python runtime was not found.", pythonPath);
        if (!File.Exists(helperPath))
            throw new FileNotFoundException("The Freefall speech helper was not found.", helperPath);
        if (stt == "off")
            throw new InvalidOperationException("Speech recognition is disabled. Choose a speech provider in Settings.");

        var tempDir = Path.Combine(Path.GetTempPath(), "Freefall", "Voice");
        Directory.CreateDirectory(tempDir);
        var wavPath = Path.Combine(tempDir, $"voice-{Guid.NewGuid():N}.wav");
        await File.WriteAllBytesAsync(wavPath, wav, cancellationToken);

        try
        {
            var start = new ProcessStartInfo(pythonPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(helperPath)!
            };
            start.ArgumentList.Add("-I");
            start.ArgumentList.Add("-B");
            start.ArgumentList.Add(helperPath);
            start.ArgumentList.Add("--wav");
            start.ArgumentList.Add(wavPath);
            start.ArgumentList.Add("--stt");
            start.ArgumentList.Add(stt);
            if (!string.IsNullOrWhiteSpace(language))
            {
                start.ArgumentList.Add("--language");
                start.ArgumentList.Add(language);
            }
            configure(start);

            using var process = new Process { StartInfo = start };
            if (!process.Start()) throw new InvalidOperationException("Could not start the Freefall speech engine.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            if (process.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(detail)
                        ? $"Speech recognition failed (exit code {process.ExitCode})."
                        : detail.Trim());
            }
            var transcript = stdout.Trim();
            if (string.IsNullOrWhiteSpace(transcript))
                throw new InvalidOperationException("No speech was recognized. Please try again.");
            return transcript;
        }
        finally
        {
            try { File.Delete(wavPath); } catch { }
        }
    }
}