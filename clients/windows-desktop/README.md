# Freefall Desktop for Windows

A native Windows Forms desktop shell for the existing Freefall Windows client. It does not replace or fork the Rust agent, Python brain, safety gate, screen capture, or accessibility implementation.

## Current first milestone

- Native Windows desktop window (no browser tab).
- Task composer, Dry-run / Guide / Background mode selection.
- Background mode requires an explicit target application name.
- Time limit, live stdout/stderr activity, stop button.
- Finds the installed `freefall-windows.exe` automatically or beside the desktop app.
- Saves preferences under `%APPDATA%\Freefall\desktop.json`.
- Detects an NVIDIA driver/GPU through `nvidia-smi` and displays the detected device. This is detection only: model GPU acceleration is configured by the selected inference provider, not enabled by this UI.
- Runs without administrator elevation.

## Build

Requires Windows 10/11 and .NET 8 SDK:

```powershell
dotnet publish .\clients\windows-desktop\Freefall.Desktop.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

Output: `clients\windows-desktop\bin\Release\net8.0-windows\win-x64\publish\Freefall.Desktop.exe`

Install the existing Freefall Windows MSI first so the Rust client and Python brain are available. The desktop shell discovers the client from the Freefall install folder or PATH.

## Known limitations in this milestone

- This is the first GUI shell, not yet feature parity with the macOS companion.
- Voice capture / push-to-talk, onboarding and provider credentials UI are not implemented yet.
- Drive mode remains unavailable because the Windows client requires an explicit consent UI before it can safely enable live input. This shell deliberately does not bypass that restriction.
- NVIDIA detection does not install CUDA, drivers, models, or configure Ollama/vLLM. Use a provider that supports your GPU.
