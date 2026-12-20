
namespace Freefall.Desktop;

internal sealed class SettingsDialog : Form
{
    private readonly AppSettings settings;
    private readonly ComboBox provider = new();
    private readonly TextBox model = new();
    private readonly TextBox key = new();
    private readonly TextBox speechKey = new();
    private readonly ToolTip modelTip = new();
    private readonly ComboBox decider = new();
    private readonly ComboBox stt = new();
    private readonly TextBox language = new();
    private readonly TextBox baseUrl = new();
    private readonly TextBox speechBaseUrl = new();
    private readonly TextBox speechModel = new();
    private readonly CheckBox keepKey = new();
    private readonly Label keyState = new();
    private readonly Button save = new();

    private static readonly (string Name, string Prefix, string DefaultModel, string Env, string Url)[] Providers =
    [
        ("Offline demo (no API key)", "fake", "demo", "", ""),
        ("OpenRouter", "openrouter", "google/gemini-3.1-flash-lite", "OPENROUTER_API_KEY", "https://openrouter.ai/api/v1"),
        ("OpenAI", "openai", "gpt-6-luna", "OPENAI_API_KEY", "https://api.openai.com/v1"),
        ("Anthropic", "anthropic", "claude-haiku-5-5", "ANTHROPIC_API_KEY", "https://api.anthropic.com/v1"),
        ("Google Gemini", "gemini", "gemini-3.1-flash-lite", "GEMINI_API_KEY", "https://generativelanguage.googleapis.com/v1beta"),
        ("DeepSeek", "deepseek", "deepseek-flash", "DEEPSEEK_API_KEY", "https://api.deepseek.com"),
        ("Vercel AI Gateway", "vercel", "google/gemini-3.1-flash-lite", "AI_GATEWAY_API_KEY", "https://ai-gateway.vercel.sh/v1"),
        ("Ollama (local)", "ollama", "qwen3-vl:2b-instruct", "OLLAMA_API_KEY", "http://127.0.0.1:11434/v1"),
        ("LM Studio (local)", "lmstudio", "local-model", "", "http://127.0.0.1:1234/v1"),
        ("vLLM (WSL2 / remote)", "vllm", "local-model", "", "http://127.0.0.1:8000/v1"),
        ("OpenAI compatible", "openai-compatible", "local-model", "OPENAI_COMPATIBLE_API_KEY", "http://127.0.0.1:8000/v1"),
        ("ChatGPT plan (Codex CLI)", "chatgpt", "", "", "")
    ];

    private static readonly (string Name, string Prefix, string DefaultModel, string Env)[] SpeechProviders =
    [
        ("OpenAI transcription (cloud)", "openai", "gpt-4o-mini-transcribe", "OPENAI_API_KEY"),
        ("Google Gemini transcription (cloud)", "gemini", "gemini-3.5-flash-lite", "GEMINI_API_KEY"),
        ("DeepSeek ASR (cloud)", "deepseek", "asr", "DEEPSEEK_API_KEY"),
        ("Whisper server on this PC (local)", "whisper-local", "whisper-1", ""),
        ("OpenAI-compatible speech server", "openai-compatible", "whisper-1", "OPENAI_COMPATIBLE_API_KEY"),
        ("Off (text input only)", "off", "", "")
    ];
    private int lastProviderIndex = -1;
    private int lastSpeechProviderIndex = -1;

    public SettingsDialog(AppSettings current)
    {
        settings = current;
        Text = "Freefall · Settings";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(690, 650);
        MinimumSize = new Size(650, 600);
        BackColor = Color.FromArgb(17, 21, 30);
        ForeColor = Color.FromArgb(238, 242, 249);
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Build();
        LoadValues();
    }

    private void Build()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        Controls.Add(root);
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 12, AutoScroll = true };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 12; i++) fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.Controls.Add(fields, 0, 0);

        AddLabel(fields, "AI provider", 0);
        provider.DropDownStyle = ComboBoxStyle.DropDownList;
        provider.Items.AddRange(Providers.Select(p => p.Name).ToArray());
        provider.SelectedIndexChanged += (_, _) => ProviderChanged();
        StyleCombo(provider); fields.Controls.Add(provider, 1, 0);

        AddLabel(fields, "Model", 1);
        StyleText(model); fields.Controls.Add(model, 1, 1);
        model.PlaceholderText = "Vision-capable model with tool calling";
        modelTip.SetToolTip(model, "Freefall sends screen images and uses tool/function calls. Choose a vision-capable model that supports tool calling; a text-only model cannot operate the desktop.");

        AddLabel(fields, "API key", 2);
        key.UseSystemPasswordChar = true; StyleText(key); fields.Controls.Add(key, 1, 2);
        keyState.ForeColor = Color.LightGreen; keyState.AutoSize = true; keyState.Text = "Saved keys are encrypted by Windows Credential Manager.";
        fields.Controls.Add(keyState, 1, 3);

        AddLabel(fields, "Safety checker", 4);
        decider.DropDownStyle = ComboBoxStyle.DropDownList;
        decider.Items.AddRange(["Offline local checker", "OpenAI", "Same as planner"]);
        StyleCombo(decider); fields.Controls.Add(decider, 1, 4);

        AddLabel(fields, "Speech recognition", 5);
        stt.DropDownStyle = ComboBoxStyle.DropDownList;
        stt.Items.AddRange(SpeechProviders.Select(p => p.Name).ToArray());
        StyleCombo(stt); fields.Controls.Add(stt, 1, 5);
        stt.SelectedIndexChanged += (_, _) => SpeechProviderChanged();

        AddLabel(fields, "Speech server URL", 10);
        StyleText(speechBaseUrl); fields.Controls.Add(speechBaseUrl, 1, 10);
        speechBaseUrl.PlaceholderText = "http://127.0.0.1:8178/v1";

        AddLabel(fields, "Speech model", 11);
        StyleText(speechModel); fields.Controls.Add(speechModel, 1, 11);

        AddLabel(fields, "Speech language", 6);
        StyleText(language); language.PlaceholderText = "auto, en, fr, ar, es…"; fields.Controls.Add(language, 1, 6);

        AddLabel(fields, "Local server URL", 7);
        StyleText(baseUrl); fields.Controls.Add(baseUrl, 1, 7);

        AddLabel(fields, "Speech API key", 8);
        speechKey.UseSystemPasswordChar = true; StyleText(speechKey); fields.Controls.Add(speechKey, 1, 8);
        speechKey.PlaceholderText = "Key for the selected speech provider (if required)";

        keepKey.Text = "Save/update entered keys in Windows Credential Manager (never in config files)";
        keepKey.Checked = true; keepKey.AutoSize = true; keepKey.ForeColor = Color.FromArgb(194, 204, 221);
        fields.Controls.Add(keepKey, 1, 9);

        var footer = new Panel { Dock = DockStyle.Fill };
        root.Controls.Add(footer, 0, 1);
        var cancel = new Button { Text = "CANCEL", Width = 110, Height = 38, Left = 390, Top = 8, Anchor = AnchorStyles.Right | AnchorStyles.Top, DialogResult = DialogResult.Cancel };
        var apply = new Button { Text = "SAVE SETTINGS", Width = 145, Height = 38, Left = 510, Top = 8, Anchor = AnchorStyles.Right | AnchorStyles.Top, BackColor = Color.FromArgb(111, 92, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        apply.FlatAppearance.BorderSize = 0;
        apply.Click += (_, _) => SaveSettings();
        footer.Controls.AddRange([cancel, apply]);
        AcceptButton = apply; CancelButton = cancel;
    }

    private static void AddLabel(TableLayoutPanel panel, string value, int row)
    {
        panel.Controls.Add(new Label { Text = value, ForeColor = Color.FromArgb(156, 169, 191), AutoSize = true, Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
    }
    private static void StyleText(TextBox t) { t.Dock = DockStyle.Fill; t.Margin = new Padding(0, 7, 0, 7); t.BackColor = Color.FromArgb(31, 39, 53); t.ForeColor = Color.White; t.BorderStyle = BorderStyle.FixedSingle; }
    private static void StyleCombo(ComboBox t) { t.Dock = DockStyle.Fill; t.Margin = new Padding(0, 7, 0, 7); t.BackColor = Color.FromArgb(31, 39, 53); t.ForeColor = Color.White; t.FlatStyle = FlatStyle.Flat; }

    private void LoadValues()
    {
        var idx = Array.FindIndex(Providers, p => p.Prefix == settings.Provider);
        provider.SelectedIndex = idx < 0 ? 0 : idx;
        model.Text = settings.Model;
        decider.SelectedIndex = settings.Decider switch { "openai" => 1, "same" => 2, _ => 0 };
        var sttParts = settings.Stt.Split(':', 2);
        var sttIndex = Array.FindIndex(SpeechProviders, p => p.Prefix == sttParts[0]);
        stt.SelectedIndex = sttIndex < 0 ? 0 : sttIndex;
        speechModel.Text = sttParts.Length > 1 ? sttParts[1] : SpeechProviders[Math.Max(0, stt.SelectedIndex)].DefaultModel;
        language.Text = settings.SttLanguage;
        baseUrl.Text = settings.BaseUrl;
        speechBaseUrl.Text = settings.SttBaseUrl;
        SpeechProviderChanged();
        var env = CurrentProvider.Env;
        var exists = env.Length > 0 && WindowsCredentialStore.Read(env) is not null;
        keyState.Text = exists ? "A key is already saved securely for this provider." : "No key saved for this provider.";
        ProviderChanged(false);
    }

    private (string Name, string Prefix, string DefaultModel, string Env, string Url) CurrentProvider =>
        Providers[Math.Max(0, provider.SelectedIndex)];

    private void ProviderChanged(bool updateModel = true)
    {
        if (provider.SelectedIndex < 0) return;
        if (updateModel)
        {
            var previousDefault = lastProviderIndex >= 0 ? Providers[lastProviderIndex].DefaultModel : "";
            if (string.IsNullOrWhiteSpace(model.Text) || model.Text == previousDefault)
                model.Text = CurrentProvider.DefaultModel;
        }
        if (updateModel || string.IsNullOrWhiteSpace(baseUrl.Text)) baseUrl.Text = CurrentProvider.Url;
        lastProviderIndex = provider.SelectedIndex;
        baseUrl.Enabled = CurrentProvider.Prefix is "ollama" or "lmstudio" or "vllm" or "openai-compatible";
        key.Enabled = CurrentProvider.Env.Length > 0;
        keepKey.Enabled = CurrentProvider.Env.Length > 0 || (stt.SelectedIndex >= 0 && SpeechProviders[stt.SelectedIndex].Env.Length > 0);
        keyState.Text = CurrentProvider.Prefix switch
        {
            "fake" => "Offline scripted demo: no API key, account or network connection required. Dry-run only.",
            "chatgpt" => "Requires the Codex CLI to be installed and signed in on this Windows account.",
            _ when CurrentProvider.Env.Length == 0 => "This provider does not use a cloud API key.",
            _ => WindowsCredentialStore.Read(CurrentProvider.Env) is null
                ? "No key saved for this provider."
                : "A key is already saved securely for this provider."
        };
    }

    private void SpeechProviderChanged()
    {
        if (stt.SelectedIndex < 0) return;
        var selected = SpeechProviders[stt.SelectedIndex];
        var previousDefault = lastSpeechProviderIndex >= 0 ? SpeechProviders[lastSpeechProviderIndex].DefaultModel : "";
        var previousPrefix = lastSpeechProviderIndex >= 0 ? SpeechProviders[lastSpeechProviderIndex].Prefix : "";
        if (string.IsNullOrWhiteSpace(speechModel.Text) || speechModel.Text == previousDefault)
            speechModel.Text = selected.DefaultModel;
        var previousUrl = previousPrefix == "whisper-local"
            ? "http://127.0.0.1:8178/v1"
            : "http://127.0.0.1:8000/v1";
        var nextUrl = selected.Prefix == "whisper-local"
            ? "http://127.0.0.1:8178/v1"
            : "http://127.0.0.1:8000/v1";
        if (string.IsNullOrWhiteSpace(speechBaseUrl.Text) || speechBaseUrl.Text == previousUrl)
            speechBaseUrl.Text = nextUrl;
        lastSpeechProviderIndex = stt.SelectedIndex;
        var local = selected.Prefix is "whisper-local" or "openai-compatible";
        speechBaseUrl.Enabled = local;
        speechModel.Enabled = selected.Prefix != "off";
        speechKey.Enabled = selected.Env.Length > 0;
        speechKey.Text = "";
        speechKey.PlaceholderText = selected.Env.Length == 0
            ? "No API key required"
            : WindowsCredentialStore.Read(selected.Env) is null ? "Enter speech API key" : "A key is already saved securely";
        keepKey.Enabled = CurrentProvider.Env.Length > 0 || selected.Env.Length > 0;
    }

    private void SaveSettings()
    {
        var p = CurrentProvider;
        if (p.Prefix != "chatgpt" && string.IsNullOrWhiteSpace(model.Text))
        {
            MessageBox.Show(this, "Enter a model name.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            settings.Provider = p.Prefix;
            settings.Model = model.Text.Trim();
            settings.Decider = decider.SelectedIndex switch { 1 => "openai", 2 => "same", _ => "local" };
            var speechProvider = SpeechProviders[Math.Max(0, stt.SelectedIndex)];
            if (speechProvider.Prefix != "off" && string.IsNullOrWhiteSpace(speechModel.Text))
            {
                MessageBox.Show(this, "Enter a speech model name.", "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            settings.Stt = speechProvider.Prefix == "off" ? "off" : speechProvider.Prefix + ":" + speechModel.Text.Trim();
            settings.SttLanguage = language.Text.Trim();
            settings.BaseUrl = baseUrl.Text.Trim();
            settings.SttBaseUrl = speechBaseUrl.Text.Trim();
            if (keepKey.Checked)
            {
                if (p.Env.Length > 0 && !string.IsNullOrWhiteSpace(key.Text)) WindowsCredentialStore.Save(p.Env, key.Text.Trim());
                if (speechProvider.Env.Length > 0 && !string.IsNullOrWhiteSpace(speechKey.Text))
                    WindowsCredentialStore.Save(speechProvider.Env, speechKey.Text.Trim());
            }
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not save settings: " + ex.Message, "Freefall", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

}
