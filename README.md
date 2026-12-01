# BraltiDNS v2.0

> **Official Website:** [https://bralti.com](https://bralti.com)  
> **Source Base:** Fork of [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI) by [ValdikSS](https://github.com/ValdikSS)  
> **License:** [Apache License 2.0](LICENSE) (Core, Service & UI) & [GNU LGPLv3 / GPLv3](licenses/LICENSE-windivert.txt) (WinDivert)  
> **Supported Platforms:** Windows 10 (1903+) & Windows 11 (64-bit `x64`)

---

## What's New in v2.0.0

BraltiDNS v2.0 is a ground-up architectural, UI/UX, and reliability rebuild over `v1.0`:

1. **Modern Light-Only Consumer UI (`BraltiDNS.exe`):** Clean `#F6F6F8` Apple / Cloudflare-inspired interface keeping everyday Connect / Disconnect simple on Home while tucking ISP profiles, DNS resolver (`Yandex :1253` / `Quad9 :9953`), validated Custom Args, and bounded diagnostics inside **Settings → Advanced**.
2. **Native Arabic (RTL) & English (LTR):** Built-in language switcher in Settings with full RTL layout mirroring and persistent UI preferences.
3. **Zero-GPU Gaming Footprint:** Forced WPF `RenderMode.SoftwareOnly` (`0.0%` GPU), zero shader effects, and `Window.Close()` + `EmptyWorkingSet` when minimized to the system tray (zero hidden D3D windows or polling timers).
4. **Reliable Split-Privilege Service (`BraltiDnsService.exe`):** `LocalSystem` daemon supervises `goodbyedpi.exe` inside a `KILL_ON_JOB_CLOSE` Windows Job Object with ConPTY + WinDivert readiness verification, `ExternalScmStop` discrimination, bounded `3x` crash recovery, and an ACL-hardened Named Pipe (`BraltiDNS_IPC_v1`).
5. **UAC-Free Start with Windows & Clean Permanent Toggle:** Non-elevated (`asInvoker`) UI runs reliably from `HKCU\...\Run --minimized`; Permanent Service toggles cleanly between `AutoStart` (`BFE`/`Tcpip` dependencies) and `DemandStart` (`STOPPED`, `0 MB` RAM).
6. **C99 Engine & Traditional `x64` Windows Installer:** Patched `src/` packet buffer sizing (`MAX_PACKET_SIZE=65575`), immediate exit/flush, safe `WinDivertShutdown`, and Inno Setup installer (`BraltiDNS-Setup-x64.exe`) with English/Arabic setup and automatic `v1.0` migration.

See [CHANGELOG.md](CHANGELOG.md) for the full release summary.

---

## Presets & Non-53 DNS Modes

| Preset | Flags | Notes |
|---|---|---|
| **Turkey Standard** *(Default)* | `-5 --set-ttl 5` | Balanced DPI bypass for Turkish ISPs |
| **Superonline Alt 1** | `-5 --set-ttl 3` | Lower fake packet TTL for Turkcell Superonline |
| **Superonline Alt 2** | `-5` | Standard fragmentation without custom TTL |
| **Turkey Aggressive** | `-9 --set-ttl 5` | Aggressive bypass with QUIC/HTTP3 blocking |
| **Compatibility Mode** | `-1` | Conservative passive mode |
| **Custom Arguments** | User-validated flags | Strict allowlist validation (blocks shell/file-read flags) |

Presets `0–4` automatically append non-53 DNS redirection without touching system NIC DNS settings:
- **Yandex DNS** *(Default)*: `77.88.8.8:1253` & `2a02:6b8::feed:0ff:1253`
- **Quad9 DNS** *(Fast fallback)*: `9.9.9.9:9953` & `2620:fe::fe:9953`

---

## Installation & Quick Start

1. Download **`BraltiDNS-Setup-x64.exe`** from [GitHub Releases](https://github.com/bralti/bralti-dns/releases) (or build locally into `dist\BraltiDNS-Setup-x64.exe`).
2. Run the installer as Administrator (automatically stops legacy instances, removes old `GoodbyeDPI` service, and migrates valid `braltidns_config.ini` custom arguments).
3. Launch **BraltiDNS** — turn protection ON/OFF from the Home card, or open **Settings** (`Ctrl+,`) for Language (`English` / `العربية`), **Start with Windows**, **Permanent Background Service**, and **Advanced**.

---

## Repository Structure

```text
├── src_app/
│   ├── BraltiDNS.Core/        # Shared models, PresetCatalog, ArgumentValidator, ACL/SDDL, stores
│   ├── BraltiDNS.Service/     # LocalSystem Windows Service, Job Object, ConPTY & Named Pipe IPC
│   └── BraltiDNS.UI/          # .NET Framework 4.8 WPF (SoftwareOnly) UI, EN/AR strings & System Tray
├── src/                       # GoodbyeDPI C99 packet engine source (compiled via MinGW-w64)
├── x86_64/                    # 64-bit WinDivert drivers & GoodbyeDPI binary
├── installer/BraltiDNS.iss    # Inno Setup 6 x64 English/Arabic Windows Installer script
├── scripts/
│   ├── build.cmd              # Builds BraltiDNS.Core.dll, BraltiDnsService.exe & BraltiDNS.exe
│   ├── run_tests.cmd          # Compiles and executes the automated test suite (40 tests)
│   └── measure_footprint.ps1  # 60s RAM/CPU/GPU footprint sampler
├── tests/                     # Core, ServiceOrchestrator, IPC security & UI contract tests
├── licenses/                  # Apache 2.0, WinDivert LGPLv3/GPLv3, uthash, getline licenses
├── .github/workflows/build.yml
├── CHANGELOG.md
├── LICENSE
└── NOTICE
```

---

## Building & Testing from Source

Requires only built-in **Windows 10/11 (`.NET Framework 4.8`)** for the app and tests (plus **Inno Setup 6** for the installer and **MinGW-w64** in CI/Linux for `src/`):

```cmd
scripts\build.cmd
scripts\run_tests.cmd --no-build
```

To package the Windows installer (`dist\BraltiDNS-Setup-x64.exe`):

```cmd
"%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" installer\BraltiDNS.iss
```

---

## License & Credits

- **BraltiDNS (UI, Service, Core & Installer):** Copyright (c) 2026 [bralti.com](https://bralti.com) — [Apache License 2.0](LICENSE)
- **GoodbyeDPI Core Engine:** Copyright (c) 2017–2024 [ValdikSS](https://github.com/ValdikSS/GoodbyeDPI) — [Apache License 2.0](licenses/LICENSE-goodbyedpi.txt)
- **WinDivert:** Copyright (c) 2011–2020 [basil00](https://reqrypt.org/windivert.html) — [GNU LGPLv3 / GPLv3](licenses/LICENSE-windivert.txt)
- **uthash / getline:** [BSD 1-Clause](licenses/LICENSE-uthash.txt) / [BSD](licenses/LICENSE-getline.txt)
