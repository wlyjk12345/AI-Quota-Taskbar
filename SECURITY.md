# Security notes

This repository contains experimental source code without a signed release binary. An earlier local build (2026-12-25) was flagged by 360 Security as `HEUR/QVM03.0.4CD9.Malware.Gen`. The application has since been refactored to remove all taskbar window enumeration/Z-order manipulation and to include standard PE version metadata, an `asInvoker` application manifest, and an embedded icon. However, any local build remains unsigned and may still trigger heuristic antivirus alerts until signed or reviewed by the vendor. Do not disable security software to run an unverified binary.

## Data and process access

| Purpose | Access |
| --- | --- |
| Codex quota | Starts `codex.exe app-server --listen stdio://` from the default local Codex installation, requests `account/rateLimits/read` over standard input/output, and closes stdin for graceful exit (falling back to termination only on timeout). |
| Antigravity quota | Starts `agy.exe usage --json` from its default local installation path every five minutes. The child process runs in an isolated working directory with auto-update disabled for the query. The CLI itself may contact Google. |
| Tray display | Uses standard Windows Forms `NotifyIcon` APIs. Calls `user32.dll` `DestroyIcon` solely to free GDI icon handles created by this process. Reads `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` on startup and theme change events to match light/dark mode. |
| Settings | Reads and writes only `group` in `%APPDATA%\AIQuotaTaskbar\settings.txt`. Creates `%APPDATA%\AIQuotaTaskbar\cli-query` as the CLI working directory. |
| Startup (optional) | The executable itself never writes registry `Run` keys or startup files; its tray menu only opens the user's `Startup` folder in Explorer when clicked. The optional standalone `startup.ps1` script creates or removes `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\AI Quota Taskbar.lnk` only when explicitly invoked by the user. |

The app does not enumerate or manipulate taskbar/system windows (`FindWindow`, `GetWindow`, `SetWindowPos` are not used). It does not read account tokens directly, store quota responses on disk, install startup entries from the executable, include telemetry, download dependencies during its build, or modify antivirus settings.

`build.ps1` invokes the Windows .NET Framework C# compiler with framework assemblies only and does not run the output. Source inspection alone cannot certify an unsigned executable; independent verification, vendor false-positive review, or code signing is recommended before broader distribution.
