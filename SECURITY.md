# Security notes

This repository is experimental source code. There is no signed release or independent malware verdict. A local test executable built on 2026-12-25 was flagged by 360 Security as `HEUR/QVM03.0.4CD9.Malware.Gen`. The detection has not been confirmed as either malware or a false positive. Do not restore a quarantined executable or disable protection to run it.

## Data and process access

| Purpose | Access |
| --- | --- |
| Codex quota | Starts `codex.exe app-server --listen stdio://` from the local Codex installation and requests `account/rateLimits/read` over standard input/output. |
| Antigravity quota | Starts `agy.exe usage --json` from its default local installation path every five minutes. The child process has auto-update disabled for this query. The CLI itself may contact Google. |
| Taskbar display | Uses `user32.dll` to find the taskbar, read window rectangles and adjust this widget's display order. |
| Settings | Reads and writes only `offset`, `visible` and `group` in `%APPDATA%\AIQuotaTaskbar\settings.txt`. Creates `%APPDATA%\AIQuotaTaskbar\cli-query` as the CLI working directory. |

The app does not read account tokens directly, store quota responses on disk, install startup entries, include telemetry or download dependencies during its build. It does not enumerate process command lines, read another application's local service token or bypass certificate checks. It does not change antivirus settings.

`build.ps1` invokes the Windows .NET Framework C# compiler with only framework assemblies. Building does not run the output. A local build remains unsigned, and source inspection alone cannot certify an executable as safe. Independent analysis of the exact build is needed before distribution or use.
