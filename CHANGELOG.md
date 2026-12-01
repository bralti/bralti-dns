# BraltiDNS v2.0.0 — What's New

## Highlights

- **Complete UI/UX Rebuild (Light-Only Apple & Cloudflare Aesthetic):**
  - Minimalist `#F6F6F8` light canvas with clean single-action Home screen (connection status pill, primary toggle switch, and clear inline error diagnostics) — technical flags and logs stay tucked away in **Settings -> Advanced**.
  - **Bilingual Arabic (Full RTL) & English (LTR):** Instant switcher inside Settings with persisted preferences across restarts.
- **Gaming-Safe Zero-Overhead Footprint (`Windows 10 & 11 x64`):**
  - WPF UI forced to `RenderMode.SoftwareOnly` (`0.0%` GPU utilization, zero Direct3D shader hooks or game overlay interference).
  - Closing or minimizing to system tray destroys the WPF window (`Window.Close()` + `EmptyWorkingSet`) instead of hiding an idle GPU surface; zero idle polling timers (`NotifyServiceStatusChangeW` APC wait + Named Pipe push events).
  - Suppresses non-critical tray notifications during full-screen gameplay / Focus Assist.
- **Reliable Permanent Windows Service & UAC-Free Startup:**
  - Split-privilege architecture: non-elevated `BraltiDNS.exe` (`asInvoker`) communicates with privileged `LocalSystem` `BraltiDnsService.exe` over an ACL-protected Named Pipe (`BraltiDNS_IPC_v1`) with server PID + privileged owner verification.
  - **Start with Windows (`HKCU\...\Run --minimized`)** no longer gets silently blocked by UAC at sign-in.
  - **Permanent Service:** `AutoStart` with `BFE`/`Tcpip` ordering and failure recovery when enabled; `DemandStart` (`STOPPED`, `0 MB` service RAM) when disabled while keeping one-click connect UAC-free.
  - Eliminates silent self-shutdowns via Windows Job Objects (`KILL_ON_JOB_CLOSE`), dual readiness verification (ConPTY stdout + WinDivert fallback), exit-cause discrimination (`ExternalScmStop` vs bounded `3x` crash recovery), and safe error reporting.
- **GoodbyeDPI C99 Engine & Preset Fixes:**
  - Raised `MAX_PACKET_SIZE` to `65575`, removed `20 s` `die()` sleep, unbuffered `stdout`/`stderr`, added bounded transient `WinDivertRecv` retries, and safe single-thread `WinDivertShutdown` teardown.
  - Reconciled all **6 Turkey ISP presets** (restored `-5` on `Superonline Alt 1`, `--set-ttl 5` on `Turkey Aggressive`, and IPv4/IPv6 DNS redirection across presets `0–4`) plus **Yandex (`:1253`)** and **Quad9 (`:9953`)** non-53 DNS selector.
- **Traditional Windows 10/11 x64 Installer (`BraltiDNS-Setup-x64.exe`):**
  - Full Inno Setup English & Arabic (RTL) wizard with clean upgrades, legacy `GoodbyeDPI` service cleanup, `braltidns_config.ini` migration, SID-based ACLs, and clean uninstallation.

---

## v1.0.0
- Initial Windows Forms release (`BraltiDNS.exe`), tray icon, basic service wrapper, and default Turkey preset.
