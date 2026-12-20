# Freefall Windows desktop host

This is a Windows Forms front end for the **original Freefall Windows client**.
It does not implement a second agent, planner, screen reader or input engine.
Every task is sent to the bundled `freefall-windows.exe`, which uses the
repository's Python brain, Rust session core, protocol, Windows Graphics
Capture, UI Automation, and native input backends.

## Modes currently exposed

- **Dry-run**: plan and explain; no input is posted.
- **Guide**: explain and guide; the client refuses acting commands.
- **Background**: act inside the selected application without moving the
  user's pointer. Enter the target executable name (for example `notepad`).

Drive mode is intentionally not exposed. The original Windows CLI refuses it
until a real consent UI is connected to the core session. This host does not
bypass that safety gate. Voice, Live conversation, drawing overlays, history,
and settings parity with the macOS app are also not yet implemented here.

## Build

On Windows with the .NET 8 SDK and the pinned Rust toolchain:

```powershell
dotnet build clients/windows-app/Freefall.Windows.csproj -c Release
```

The MSI build publishes this host self-contained into the install root and
places the original `freefall-windows.exe` in `bin\`, alongside the original
bundled brain in `brain\python\`. The desktop host locates that client and
starts it for each task.

## Safety

Dry-run is selected by default. Background mode requires an explicit target.
The Stop button terminates the child only in these three exposed modes; none
uses Drive-mode SendInput or leaves held Drive keys behind. The native client
also retains its own Esc-twice stop monitor.
