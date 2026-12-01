# Ollama Control Panel

[![Release](https://img.shields.io/github/v/release/Markwardt-Labs/Ollama-Control-Panel)](https://github.com/Markwardt-Labs/Ollama-Control-Panel/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Build](https://github.com/Markwardt-Labs/Ollama-Control-Panel/actions/workflows/build.yml/badge.svg)](https://github.com/Markwardt-Labs/Ollama-Control-Panel/actions/workflows/build.yml)
[![Coverage](.github/badges/badge_linecoverage.svg)](https://github.com/Markwardt-Labs/Ollama-Control-Panel/actions/workflows/build.yml)

A desktop app built on [Avalonia](https://avaloniaui.net/) and .NET for managing the Ollama
instance on a Debian-based Linux machine:

- Start, stop and restart the `ollama` systemd service, and choose whether it starts at boot.
- List, load (with keep alive and context length), unload, inspect, copy, delete and download models.
- See what is loaded, its memory use, CPU/GPU split and when it will unload.
- Edit the service's environment settings, such as listen address, models directory, keep alive and
  context length, without touching your other unit files. Values and combinations that would not work
  are blocked, with the reason.
- Read the service's journal.

Third-party license notices are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

## Requirements

- A Debian-based Linux distribution with systemd, x86-64 or ARM64, running a desktop session (X11,
  or Wayland with XWayland). No separate .NET runtime install is needed.
- The X11 and font libraries the window loads, which any desktop install has:
  `sudo apt install libx11-6 libxcursor1 libxext6 libxfixes3 libxi6 libxrandr2 libice6 libsm6 libfontconfig1`.
- Ollama installed as a systemd service, as its official Linux installer does.
- For starting, stopping and applying settings: `pkexec` and a running polkit authentication agent,
  which desktop environments provide.
- For the logs: membership of the `adm` or `systemd-journal` group.

## Installing

Download the executable for your machine from the latest [Release](https://github.com/Markwardt-Labs/Ollama-Control-Panel/releases),
`Markwardt.OllamaControlPanel-linux-x64` or `-linux-arm64`, then mark it executable and run it as your
normal user (not with `sudo`):

```sh
chmod +x Markwardt.OllamaControlPanel-linux-x64
./Markwardt.OllamaControlPanel-linux-x64
```

To build it yourself (.NET 10 SDK):

```sh
dotnet publish App/App.csproj --configuration Release --runtime linux-x64 --output publish/linux-x64
```

## Documentation

| File | Covers |
| --- | --- |
| [Docs/Api.md](Docs/Api.md) | How the services and view models fit together |
| [Docs/Usage.md](Docs/Usage.md) | Common tasks in the app |
| [Docs/Architecture.md](Docs/Architecture.md) | High-level design decisions |
| [Docs/Project.md](Docs/Project.md) | Scripts, publishing and CI |
| [Docs/Components/](Docs/Components) | Internal component deep dives |
