# Freefall Desktop for Windows

A native Windows companion for the Freefall agent. It reuses the repository's Rust Windows client and Python brain instead of implementing a second planner.

## Included

- Native Windows desktop application with a dedicated Freefall icon, Start-menu shortcut, system-tray menu and global `Ctrl+Shift+Space` voice shortcut.
- First-run setup for provider, model, credentials and speech backend.
- Dry run, Guide, Background/private-app and Drive modes.
- Explicit per-run consent before screen capture; the dialog explains which screen or app is shared, the selected provider, and whether real mouse/keyboard control is enabled.
- Live task output, stop control, time limits, saved desktop preferences and a text-only Test Model action that checks the selected provider without capturing the screen or microphone.
- Provider settings for OpenAI, Anthropic, Gemini, OpenRouter, DeepSeek, Vercel AI Gateway, Ollama (including optional authenticated gateways), LM Studio, vLLM, OpenAI-compatible servers and ChatGPT/Codex CLI.
- API keys stored in Windows Credential Manager, not in JSON preferences or TOML files.
- Voice recording with NAudio and transcription through Freefall's speech backends: OpenAI, Gemini, DeepSeek ASR, a local Whisper server, or an OpenAI-compatible speech endpoint. Speech model and endpoint can be configured separately from the planner.
- First-run offline demo (`fake:demo`) with no API key or network dependency. It is deliberately limited to Dry run and clearly discloses that its scripted actions are examples, not a live AI model.\n- Startup diagnostics and executable self-tests: the app runs the Windows client help probe and imports the bundled Python brain plus its Windows dependencies before reporting Ready. A fatal startup error is shown in a dialog and written to `%LOCALAPPDATA%\Freefall\Logs\desktop.log`.
- NVIDIA detection through `nvidia-smi`. GPU acceleration is provided by the chosen local model runtime, not by the desktop shell.

## Requirements and optional runtimes

- Windows 10 22H2 or Windows 11, x64.
- The MSI includes the Freefall Windows client, its bundled Python brain and the .NET desktop application. A separate .NET installation is not required to run the MSI build.
- Cloud providers require their own API key and may charge for usage.
- Ollama, LM Studio and vLLM are external local model servers; they are not bundled. Install and start one, download a model it supports, then select its local endpoint in Settings. The Ollama default is the smaller vision-capable `qwen3-vl:2b-instruct` (about 1.9 GB download); it requires Ollama 0.12.7 or newer. Larger variants need substantially more memory, and actual runtime memory exceeds the model file size.
- A local Whisper server is also external. The app can send audio to its loopback endpoint, but does not install the Whisper server or its speech model.
- NVIDIA acceleration requires a compatible NVIDIA GPU, current driver and a model runtime built with the appropriate GPU support. The app does not install NVIDIA drivers, CUDA, Ollama, or model weights.
- The MSI is currently unsigned; Windows SmartScreen may display a publisher warning until a trusted code-signing certificate is used.

## Build

Requires the .NET 10 SDK:

```powershell
cd clients\windows-desktop
.\Build-Windows.ps1
```

To build the complete MSI, use:

```powershell
pwsh clients\windows\packaging\build-msi.ps1
```

The complete build also requires Rust, a matching host Python, WiX 5.0.2 and network access to retrieve the pinned Python runtime and wheels.

## Data locations

- Preferences: `%APPDATA%\Freefall\desktop.json`.
- API credentials: Windows Credential Manager entries prefixed with `Freefall/`.
- Startup log: `%LOCALAPPDATA%\Freefall\Logs\desktop.log`.
- The app passes selected settings to each Freefall process through environment overrides and does not overwrite an existing user `config.toml`.

## Current limitations

This is a working Windows companion, not yet 100% feature-equivalent to the macOS app:

- The global shortcut opens a recording dialog; continuous, interruptible full-duplex Live voice is not implemented in this desktop shell.
- Native Windows Live multimodal sessions are not yet exposed in the UI.
- Drive mode uses the Python Windows CLI after the desktop consent dialog. The desktop bridges each high-risk CLI confirmation into a separate Windows Yes/No dialog; native Drive mode in the Rust Windows client is still not implemented.
- On-device Parakeet/Canary/Whisper model installation and management are not included in the MSI. A separate local Whisper server can be configured.
- Rich task history, app-specific notes, an in-app updater and a complete diagnostics/permissions wizard remain future work.

The MSI validation now launches the installed GUI in smoke-test mode, checks that its main window appears, verifies the embedded icon and required runtime files, and then uninstalls it. This is stronger than merely checking that the MSI installed files and shortcuts.
