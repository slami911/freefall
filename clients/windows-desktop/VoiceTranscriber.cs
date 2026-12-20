using System.Net.Http.Headers;
using System.Text.Json;

namespace Freefall.Desktop;

internal static class VoiceTranscriber
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public static async Task<string> TranscribeAsync(byte[] wav, string apiKey, string language, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var audio = new ByteArrayContent(wav);
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "file", "freefall-voice.wav");
        form.Add(new StringContent("gpt-4o-mini-transcribe"), "model");
        if (!string.IsNullOrWhiteSpace(language) && language != "auto") form.Add(new StringContent(language), "language");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/audio/transcriptions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = form;
        using var response = await Http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string detail;
            try { detail = JsonDocument.Parse(body).RootElement.GetProperty("error").GetProperty("message").GetString() ?? body; }
            catch { detail = body; }
            throw new InvalidOperationException("Speech transcription failed: " + detail);
        }
        using var json = JsonDocument.Parse(body);
        var text = json.RootElement.TryGetProperty("text", out var value) ? value.GetString()?.Trim() : null;
        return string.IsNullOrWhiteSpace(text) ? throw new InvalidOperationException("No speech was recognized. Please try again.") : text;
    }
}
