<p align="center">
  <b>English</b> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<h1 align="center">TempTray</h1>
<p align="center"><b>Keep your hardware in sight.</b></p>
<p align="center"><b>v2.0.4</b> · Windows 10 / 11 (x64) · 7 languages · MIT</p>
<p align="center"><a href="https://github.com/MagInIimo/TempTray/releases/tag/v2.0.4"><b>Download the release</b></a> · <a href="CHANGELOG.md">Changelog</a></p>

Lightweight native **CPU** and **GPU** temperature monitor widget for the **Windows 10 / 11** taskbar, styled to match Fluent Design.

<p align="center">
  <img src="docs/popup_en.png" alt="Overview" width="350" />
  <img src="docs/popup_graphs_en.png" alt="Graphs" width="350" />
</p>
<p align="center"><sub>Overview and live graphs — synthetic demo data</sub></p>

![TempTray pill (two rows)](docs/widget_stacked.png)

![TempTray pill (single row)](docs/widget_horizontal.png)

![TempTray pill (two rows with icons)](docs/widget_stacked_nolabels.png)


<p align="center">
  <img src="docs/color_dialog.png" alt="TempTray custom background picker" width="320" />
</p>

<p align="center"><img src="docs/support_dialog_en.png" alt="Support dialog" width="430" /></p>

## Features

- **Real hardware sensors** (no fake ACPI dummy readings):
  - **Intel Core CPUs:** Package and per-core temperatures via **PawnIO** + embedded `IntelMSR.bin` (Intel DTS), plus load, power (RAPL, W), and clock.
  - **AMD Ryzen (Zen 1–5, Family 17h–1Ah):** `Tdie` (with proper `Tctl` offset) and `CCD` chiplet temps via **PawnIO** + embedded `AMDFamily17.bin`, plus load, power (RAPL, W), and clock.
  - **Older AMD CPUs (FX / Phenom / Athlon / A-series, Family 10h–16h):** via **PawnIO** + embedded `AMDFamily10.bin`.
  - **NVIDIA GPUs:** via `nvml.dll` — temp, load, VRAM, power (with NVAPI `% TDP` fallback or clean auto-hide on older cards like GTX 1050 Ti), fan speed, and clock.
  - **AMD Radeon GPUs (RX 400–9000, Vega, R9, HD 7000, APUs):** via `atiadlxx.dll` (ADL2 PMLog + Overdrive5 fallback).
  - **Intel Arc / Iris Xe / UHD GPUs:** via `ControlLib.dll` (Intel IGCL).
  - Automatically prefers the discrete GPU on multi-GPU systems.
- **3 distinct taskbar layouts** (toggle via LMB or RMB):
  - *Two rows* — classic labels (`CPU`/`GPU`) or crisp CPU & RTX-style GPU icons when labels are hidden.
  - *Single row* — horizontal pill with crisp vector icons (with or without labels).
  - *Compact (Mini)* — ultra-narrow color bars + temperatures.
- **Smart Windows 11 behavior:**
  - Docks cleanly to the left of the system tray chevron (`^`), stays aligned side-by-side next to **CodexTray** (`4 px` gap, instant slot sync), and adapts to tray changes, Light/Dark theme, DPI scaling, and `explorer.exe` restarts.
  - Rounded Fluent hover tooltip (`TempTray`, CPU, GPU) matching CodexTray's style.
  - Dynamic width measurement — zero clipping even at `100°`.
  - Instant `0 ms` hide/show in fullscreen games and videos (Firefox/Chrome YouTube, `Win` key / Start Menu, physical taskbar occlusion check, `DWMWA_TRANSITIONS_FORCEDISABLED` with no animation wobble).
  - Customizable pill background & Fluent color picker (RMB → *Background*: Transparent, Subtle, Dark, Light, or custom `#HEX` + opacity + border).
  - Details panel (LMB) with two tabs: Overview for current readings, min/max and cores/CCD; Graphs for actual temperature and load history. Missing readings show unavailable, not invented zeros. The panel resizes smoothly around its anchor; Style, Autostart and Exit are equally sized.
  - Optional local panel picture: right-click → Panel image → Choose image / Reset image. PNG, JPEG and supported static WebP are normalized and stored locally. Updates are checked periodically; installing an unsigned elevated update requires your explicit approval.
  - Dark/light Fluent context menu (RMB) that closes immediately on outside click, `Alt+Tab`, or `Esc`.
  - **Silent startup without UAC prompts**, integrated two-way with **Task Manager → Startup apps** (on-demand Task Scheduler `RunLevel: Highest`).
- **Seven languages:** English, Russian, Ukrainian, Spanish, Brazilian Portuguese, German and French. Change via right-click → Language; automatic detection follows Windows.
- **Compact executable:** one `.exe` using .NET Framework 4.8 or newer. CPU sensors may require the separate official PawnIO driver.

## Requirements

- Windows 10 / 11 (64-bit)
- **Intel or AMD CPU** + [PawnIO](https://pawnio.eu/) driver (the installer can install it via `winget` or the official release)
- **NVIDIA, AMD Radeon, or Intel Arc / Iris Xe / UHD GPU** (uses the standard vendor driver)

## Installation (1 file)

1. Download **`TempTray.exe`** from [Releases](https://github.com/MagInIimo/TempTray/releases/latest) (see what's new in [`CHANGELOG.md`](CHANGELOG.md)).
2. Run **`TempTray.exe`**, confirm **UAC**, and click **Install**.
   - Installs to `C:\Program Files\TempTray\`.
   - Adds a **Start Menu** shortcut and a **Windows Settings → Apps → Installed apps** entry.
   - Configures silent startup (Task Scheduler) and optionally installs the official **PawnIO** driver.
3. Done — you can safely delete the downloaded file from `Downloads`.

## Windows Defender / SmartScreen note

Because this free open-source build is not yet signed with a commercial Authenticode certificate and reads low-level hardware sensors via **PawnIO** (with administrator elevation), Windows Defender or SmartScreen may occasionally show a false positive.

You can verify safety anytime:
- All source code is open in [`src/`](src/).
- Reproducible cloud builds run in [GitHub Actions](.github/workflows/build.yml) with published `SHA-256` checksums.
- You can build it yourself locally in one command (see below).

## Uninstall

Use **Windows Settings → Apps → Installed apps → TempTray** or **Control Panel → Programs and Features → TempTray** (also `Uninstall.ps1`).

## Build from source

Only built-in Windows `csc.exe` (`.NET Framework 4.x`, 64-bit) is required:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Support the project

If you find **TempTray** useful, you can support development on the [donation page (`DONATE.md`)](DONATE.md) or via the **♥ Sponsor** button at the top of this repository:

<details>
<summary><b>Show wallet addresses (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

### Bitcoin (BTC)
```text
bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq
```
```text
bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j
```

### Ethereum (ETH)
```text
0xD944B27A340786b107B3190E6A5C6232fE4fdF1D
```
```text
0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58
```

### GRAM (TON)
```text
UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW
```
```text
UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-
```
```text
UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk
```

### Solana (SOL)
```text
7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz
```
```text
CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh
```

### Tron (TRC-20)
```text
TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ
```
```text
TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw
```

</details>

*(Also accessible inside the app: LMB → **♥** button in the panel header, or RMB → **Support project**. Found a bug? [Open an issue](https://github.com/MagInIimo/TempTray/issues).)*

## Related projects

- **[CodexTray](https://github.com/MagInIimo/CodexTray)** — lightweight native taskbar rate-limit monitor & multi-chat auto-continue widget for OpenAI Codex Desktop (docks cleanly next to TempTray!).

## License & credits

- **TempTray** source code: [MIT License](LICENSE).
- Code signing & privacy policy: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).
- Embedded modules `IntelMSR.bin`, `AMDFamily17.bin`, and `AMDFamily10.bin` are signed modules by **namazso** from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), licensed under **LGPL-2.1** (see [`assets/COPYING`](assets/COPYING)).
