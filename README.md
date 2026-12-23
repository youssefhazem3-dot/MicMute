<div align="center">

<img src="docs/screenshots/logo.png" alt="MicMute logo" width="88" height="88" />

# MicMute

**Mute your microphone with one key, in any app or game.**

A small tray app for Windows 10 and 11. It never listens to your microphone, it only switches it on and off.

<a href="https://github.com/youssefhazem3-dot/MicMute/releases/latest/download/MicMute-win-x64.zip"><img src="https://img.shields.io/badge/Download_(0.6_MB)-475569?style=for-the-badge" alt="Download the small build" height="34" /></a>
&nbsp;
<a href="https://github.com/youssefhazem3-dot/MicMute/releases/latest/download/MicMute-win-x64-standalone.zip"><img src="https://img.shields.io/badge/Standalone_(no_.NET_needed)-27272A?style=for-the-badge" alt="Download the standalone build" height="34" /></a>

[![Latest release](https://img.shields.io/github/v/release/youssefhazem3-dot/MicMute?style=flat-square&label=release&labelColor=18181B&color=475569)](https://github.com/youssefhazem3-dot/MicMute/releases/latest)
[![Tests](https://img.shields.io/github/actions/workflow/status/youssefhazem3-dot/MicMute/ci.yml?branch=main&style=flat-square&label=tests&labelColor=18181B)](https://github.com/youssefhazem3-dot/MicMute/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-475569?style=flat-square&labelColor=18181B)](LICENSE)

[Download](#download) · [Features](#features) · [Quick start](#quick-start) · [Build](#build-from-source) · [What's new](docs/CHANGELOG.md) · [Report an issue](https://github.com/youssefhazem3-dot/MicMute/issues)

<br />

| Dark | Light |
| :---: | :---: |
| <img src="docs/screenshots/panel-dark.png" alt="MicMute in dark mode with a live microphone" width="330" /> | <img src="docs/screenshots/panel-light.png" alt="MicMute in light mode with a muted microphone" width="330" /> |

| Live | Muted | Tray menu |
| :---: | :---: | :---: |
| <img src="docs/screenshots/osd-active.png" alt="On-screen popup: active" width="150" /> | <img src="docs/screenshots/osd-muted.png" alt="On-screen popup: muted" width="150" /> | <img src="docs/screenshots/tray-menu.png" alt="Tray menu" width="192" /> |

</div>

## Download

| Package | Size | You need |
| :--- | :--- | :--- |
| [**MicMute-win-x64.zip**](https://github.com/youssefhazem3-dot/MicMute/releases/latest/download/MicMute-win-x64.zip) (recommended) | 0.6 MB | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| [**MicMute-win-x64-standalone.zip**](https://github.com/youssefhazem3-dot/MicMute/releases/latest/download/MicMute-win-x64-standalone.zip) | 63 MB | Nothing else |

Unpack the `.zip` and start `MicMute.exe`. There is no installer.

If Windows asks for the .NET Desktop Runtime, install it with one command:

```powershell
winget install Microsoft.DotNet.DesktopRuntime.10
```

If Windows blocks the downloaded file, right-click `MicMute.exe`, open **Properties** and tick **Unblock**. Every release includes `SHA256SUMS.txt`, so you can check your download.

## Features

**Shortcut**
- Any key, key combination or mouse button (middle, 4 and 5), in every app and in games. The key still reaches the app you are using.
- **Toggle** mode, or **Hold** mode for push-to-talk and push-to-mute. Letting go always returns to the state from before.
- **Run as administrator** makes the shortcut work over elevated windows and protected games. Without it, MicMute tells you when a window such as Task Manager blocks the shortcut.

**Safe muting**
- If you are muted and plug in or switch to another microphone, that one is muted too.
- **Mute Lock** stops other apps from changing your mute state.
- **Sync All Mics** mutes and unmutes every microphone together.
- Start with the last state, always muted or always live, even when the headset connects later.

**Feedback**
- A round popup shows **ACTIVE** or **MUTED**: at the center, top or bottom, for 0.1 to 30 seconds.
- An optional sound with its own volume.
- The tray icon shows the state. Left-click opens MicMute, right-click opens the menu.

**Light on your PC**
- About 20 MB of memory and no measurable CPU use while it waits in the tray.
- Animations are short, never use the graphics card and follow the Windows **Animation effects** setting.
- MicMute only gets a copy of each key press, so it never delays your keyboard or mouse in games.
- While the popup is on screen, Windows shows a full-screen game one frame later. Switch the popup off, or use the sound instead, if you want to avoid that.

**Private**
- No recording, no analytics, no account. The only connection is the update check on GitHub.
- Updates are verified and never installed without your OK.
- Settings stay on your PC in `%APPDATA%\MicMute`. Put an empty `portable.flag` file next to `MicMute.exe` to keep them there instead.

How releases are built and signed is described in the [code signing policy](CODE_SIGNING_POLICY.md).

## Quick start

1. Start `MicMute.exe`.
2. Press **F1**, or click the big button, to mute and unmute.
3. Click **Record** to choose another shortcut, and **Toggle** to switch to Hold mode.
4. Click **Settings** for the popup, sound and startup options, or the sun and moon icon for the theme.

| Option | What it does |
| :--- | :--- |
| `--minimized` | Starts in the tray |
| `--show` | Opens the window, even with **Start Minimized** on |
| `--diagnostic` | Shows a live log of audio and shortcut events |

If something goes wrong, details are in `error.log` in the settings folder. The previous settings are kept in `settings.json.bak` and restored if the file is damaged.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) on 64-bit Windows.

```powershell
git clone https://github.com/youssefhazem3-dot/MicMute.git
cd MicMute
dotnet build MicMute.sln -c Release
dotnet run --project tests/MicMute.Tests/MicMute.Tests.csproj -c Release
```

The tests use fake microphones and never change yours. To create the release file in `publish/`, run:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
```

Add `-SelfContained` for the standalone build.

<details>
<summary>Project layout</summary>

```text
MicMute/
├── .github/workflows/     Tests and release packaging
├── docs/                  Changelog and screenshots
├── scripts/               Build, test, publish and diagnostic scripts
├── src/MicMute/
│   ├── Assets/            Icon, manifest, Figtree typeface and sounds
│   ├── Audio/             Microphone control (WASAPI), device tracking and sounds
│   ├── Hotkeys/           Keyboard events (Raw Input) and shortcut state
│   ├── Platform/          Startup, updates, administrator mode and logging
│   ├── Settings/          Settings file, backup and portable mode
│   └── UI/                Windows, popup, tray menu, text and motion
└── tests/MicMute.Tests/   Automated tests
```

</details>

Bug reports, ideas and pull requests are welcome. Please include your Windows version and the steps to reproduce a problem, and run the tests before you open a pull request.

## License

MicMute is released under the [MIT License](LICENSE). The built-in typeface is [Figtree](https://github.com/erikdkennedy/figtree), Copyright 2022 The Figtree Project Authors, under the [SIL Open Font License 1.1](https://openfontlicense.org).
