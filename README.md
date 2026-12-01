<div align="center">

<img src="src/QuickAudioSwitcher/Assets/Square150x150Logo.png" alt="Quick Audio Switcher logo" width="96" />

# Quick Audio Switcher

**A keyboard-first audio controller for Windows 10 and Windows 11.**

Switch devices, control per-app volume and mute your microphone without leaving the window you are working in.

[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20(x64)-0078D4)](#requirements)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/)
[![Release](https://img.shields.io/github/v/release/hoangmanhtruong-dev/quick_audio_switcher)](https://github.com/hoangmanhtruong-dev/quick_audio_switcher/releases/latest)
[![License](https://img.shields.io/badge/license-Proprietary-lightgrey)](LICENSE)

[**Get it from Microsoft Store**](https://apps.microsoft.com/detail/9PC7TTDCCN2V) · [Releases](https://github.com/hoangmanhtruong-dev/quick_audio_switcher/releases) · [Privacy Policy](PRIVACY_POLICY.md)

</div>

---

## About

Quick Audio Switcher puts your speakers, headphones and microphones one shortcut away. It lives in the system tray, is built with WPF on .NET 8, and talks directly to the Windows Core Audio APIs. The interface is available in English and Vietnamese.

It is developed by **MTD Studio**. The core app is free, and **Pro** is a one-time purchase through Microsoft Store (no subscription). A 3-day Pro trial is included.

## Features

### Free

- **Instant device switching** for playback and recording devices, from the flyout or with global hotkeys.
- **Undo a switch** by swapping back to the previously used playback device.
- **Per-app volume** with <kbd>Alt</kbd> + mouse wheel over a window.
- **Global microphone mute** with an on-screen indicator.
- **Dynamic Island** with volume, active device, media playback, calendar, Pomodoro timer and Wi-Fi / Bluetooth toggles. Some controls inside it require Pro.
- **Settings backup** to JSON.

### Pro

| Area | Highlights |
|---|---|
| Routing and mixing | Per-app output routing, Virtual Chat-Mix between game and voice chat |
| Automation | Auto-switch rules, audio profiles, auto-ducking, Call Autopilot |
| Protection | Microphone level lock, device hijack guard, Safe Hearing volume guard, Bluetooth low-battery alerts |
| Desktop surfaces | Taskbar dock with spectrum, side edge notch, album glow, rounded screen corners |
| Power tools | Command palette, Focus mode, Radial Wheel |
| Integrations | Local REST / WebSocket API, Elgato Stream Deck plugin |

The version published on Microsoft Store may be behind the latest source while a submission is in certification.

## Installation

Install from **[Microsoft Store](https://apps.microsoft.com/detail/9PC7TTDCCN2V)**. This is the recommended route: the package is signed by Microsoft and updates automatically.

The MSIX attached to [GitHub Releases](https://github.com/hoangmanhtruong-dev/quick_audio_switcher/releases) is the **unsigned** Store submission package. Windows will not install it by double-clicking.

## Default hotkeys

All shortcuts can be changed in **Settings**.

| Action | Shortcut |
|---|---|
| Open the flyout | <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>V</kbd> |
| Cycle playback devices | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Q</kbd> |
| Cycle recording devices | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>W</kbd> |
| Swap to the previous playback device | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>D</kbd> |
| Mute / unmute the microphone | <kbd>Alt</kbd> + <kbd>M</kbd> |
| Focus mode (Pro) | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>F</kbd> |
| Command palette (Pro) | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>P</kbd> |
| Radial Wheel, hold (Pro) | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>R</kbd> |

## Local API and Stream Deck

When a Pro user enables it under **Settings → Integrations**, the app starts an HTTP / WebSocket server that listens on `127.0.0.1` only and requires a Bearer token. The Stream Deck plugin in [`integrations/streamdeck/`](integrations/streamdeck/) uses this API. It is also attached to each release that ships it.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- x64 processor

## Building from source

Building requires the [.NET SDK](https://dotnet.microsoft.com/download) 8.0 or later, on Windows. Please read the [license](#license) first.

```powershell
# Build
dotnet build QuickAudioSwitcher.sln -c Release

# Run the test suite (custom console runner)
dotnet run --project src/QuickAudioSwitcher.Tests -c Release

# Package a self-contained MSIX (needs makepri and makeappx from the Windows SDK)
.\build\package.ps1
.\build\package.ps1 -CertThumbprint <thumbprint>   # also sign, for local sideload testing
```

The app version is defined in [`Directory.Build.props`](Directory.Build.props). The package is written to `artifacts/`.

## Project structure

```text
src/
├── QuickAudioSwitcher.Core/    # Core Audio interop, services, local API, models
├── QuickAudioSwitcher/         # WPF app: tray, flyout, overlays, settings, localization
└── QuickAudioSwitcher.Tests/   # Unit, end-to-end and stress tests
integrations/streamdeck/        # Elgato Stream Deck plugin
build/                          # Packaging and soak-test scripts
docs/                           # Specifications, plans and release notes
```

## Documentation

- [Technical specifications](docs/specs/) (Vietnamese)
- [Test infrastructure](TEST_INFRA.md)
- [Release notes](https://github.com/hoangmanhtruong-dev/quick_audio_switcher/releases)

## Privacy

Quick Audio Switcher has no analytics, telemetry or advertising, and never records audio. See the [Privacy Policy](PRIVACY_POLICY.md).

## Feedback

Report bugs and request features in [GitHub Issues](https://github.com/hoangmanhtruong-dev/quick_audio_switcher/issues).

## License

Copyright © 2026 MTD Studio. All rights reserved.

This is **proprietary, source-available** software, not open source. The code is published for viewing and reference. Copying, redistributing, modifying or selling it requires prior written permission. See [LICENSE](LICENSE).

Third-party packages, including [WPF-UI](https://github.com/lepoco/wpfui), [Hardcodet NotifyIcon for WPF](https://github.com/hardcodet/wpf-notifyicon) and [CsWin32](https://github.com/microsoft/CsWin32), remain under their own licenses.
