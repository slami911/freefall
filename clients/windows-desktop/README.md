# Freefall Desktop for Windows

This is a native Windows desktop companion for the existing Freefall agent. It uses the project's Rust Windows client and Python brain; it is not a replacement agent or a reimplementation of the planner.

## Implemented in this branch

- Native Windows Forms desktop application with its own Freefall icon, tray icon, and crash diagnostics.
- Task entry and execution using the existing Rust Windows client.
- Dry-run, Guide and Background/private-app modes using the Windows capture and UI Automation backends.
- Drive mode with an explicit warning/consent step. Drive currently uses the project's Python Windows CLI live runner because the Rust Windows client still refuses Drive until its own consent handshake is implemented.
- Microphone recording through Windows audio capture (NAudio), then OpenAI speech-to-text. The recognized text is passed into the same Freefall task flow.
- Provider/model settings for OpenAI, Anthropic, Gemini, OpenRouter, DeepSeek, Ollama, LM Studio, vLLM, OpenAI-compatible servers and ChatGPT/Codex CLI.
- Provider keys stored in Windows Credential Manager, not in the JSON preferences or TOML configuration.
- Speech language and local server URL settings.
- Live stdout/stderr, stop control, execution time limit and persistent desktop preferences.
- NVIDIA GPU detection through `nvidia-smi`. Actual acceleration is performed by the selected model runtime (for example, Ollama or vLLM configured with CUDA); the desktop app does not install drivers or CUDA.

On first launch, Freefall opens setup so you can select a provider, model, API key and speech backend. Startup failures are written to `%LOCALAPPDATA%\\Freefall\\Logs\\desktop.log` and shown in a visible error dialog. The MSI validation launches the installed GUI and verifies that its main window is created, not just that the executable exists.\n\n## Build the desktop app

Requires Windows 10/11 and .NET 8 SDK:

```powershell
cd clients\windows-desktop
.\Build-Windows.ps1
```

## Build the complete MSI

The full MSI build now publishes the desktop companion into the install tree and adds a Start-menu shortcut:

```powershell
pwsh clients\windows\packaging\build-msi.ps1
```

The existing packaging script also builds the Rust client and stages the bundled Python brain and its pinned dependencies. It requires Rust, .NET 8 SDK, a matching host Python, WiX 5.0.2 and network access to fetch the pinned Python runtime and wheels.

## Configuration and data

- Desktop preferences: `%APPDATA%\Freefall\desktop.json`.
- Model and speech preferences: `%APPDATA%\Freefall\desktop.json`; the app passes them as per-process Freefall environment overrides and leaves any existing user `config.toml` untouched.
- API credentials: Windows Credential Manager entries prefixed with `Freefall/`.
- Task logs and brain data remain in Freefall's normal user data locations.

## Not yet at macOS feature parity

The current branch is a functional Windows companion milestone, not a claim of 100% feature parity. Remaining work includes continuous push-to-talk/global hotkeys, native Windows Live multimodal sessions, native Drive consent integration in the Rust client, local Parakeet/Canary/Whisper speech-model management, app-specific notes/history UI, updater, first-run onboarding and a complete permission/diagnostics wizard. These should be added and tested before calling the Windows app production-ready.
