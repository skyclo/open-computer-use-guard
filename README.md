<div align="center">

# Open Computer Use Guard

**See, approve and stop AI agents that use your Windows apps.**

[![Test](https://github.com/skyclo/open-computer-use-guard/actions/workflows/test.yml/badge.svg?branch=main)](https://github.com/skyclo/open-computer-use-guard/actions/workflows/test.yml)
![Windows](https://img.shields.io/badge/platform-Windows-ffd000)
[![MIT license](https://img.shields.io/badge/license-MIT-ffd000)](LICENSE)

[Install](#install) · [Everyday use](#everyday-use) · [Limits](#limits) · [Development](#development)

<img src="docs/overlay.png" width="820" alt="Yellow border around the screen, a banner saying Claude is using Notepad, and a popup asking for permission">

</div>

[Open Computer Use](https://github.com/ifuryst/open-computer-use) (OCU) lets AI agents click, type and take screenshots in your apps, but nothing on screen tells you when it happens. This guard sits between the agent and OCU and puts you in charge.

| | |
|---|---|
| ✋ **You approve each app** | A popup asks the first time an agent wants an app. Allow one action or the whole session. No answer means no. |
| 👀 **You see it happen** | Every monitor gets a yellow border and banner, and the controlled window gets an outline. If the border can't be shown, the action is refused. |
| 🛑 **Esc stops everything** | One key stops every session and clears all approvals. |
| 🔌 **There's an off switch** | The tray icon turns computer use off until you turn it back on. |

Works with **Claude Code, Codex, OpenCode, T3 Code** and other MCP clients.

## Install

1. Install [Node.js](https://nodejs.org) 24 or newer, if you don't have it.
2. Download **[open-computer-use-guard.zip](https://github.com/skyclo/open-computer-use-guard/releases/latest/download/open-computer-use-guard.zip)**, right-click it and choose **Extract All**.
3. Double-click **`install.cmd`** in the extracted folder.
4. Restart your AI clients.

The next time an agent wants to use an app, you get a popup.

> [!NOTE]
> Windows may warn you about `install.cmd` because it came from the internet and isn't signed. It's a short text file, so you can read it first.

> [!IMPORTANT]
> The installer adds the guard to Claude Code, Codex and OpenCode, whichever you have. It also **removes links straight to OCU** from their user settings, because those would bypass the guard.

**Using T3 Code or another MCP client?** Add a server named `open_computer_use` with the command the installer prints at the end.

<details>
<summary><b>What the installer does</b></summary>

1. Copies the guard to `%LOCALAPPDATA%\Programs\OpenComputerUseGuard`.
2. Installs OCU with npm if it's missing.
3. Builds the overlay with the C# compiler included in Windows.
4. Checks that the guard starts, then links your clients for all your projects. "Claude" means Claude Code, not the Claude desktop app.

</details>

<details>
<summary><b>Update</b></summary>

Download the new zip and run `install.cmd` again. Your block list is kept.

</details>

<details>
<summary><b>Uninstall</b></summary>

Unlink your clients in PowerShell:

```powershell
node "$env:LOCALAPPDATA\Programs\OpenComputerUseGuard\link.ts" --remove
```

Then delete `%LOCALAPPDATA%\Programs\OpenComputerUseGuard` and `%LOCALAPPDATA%\OpenComputerUseGuard`. If you added the guard to T3 Code or another client yourself, remove it there too. OCU stays installed; remove it with `npm uninstall -g open-computer-use`.

</details>

## Everyday use

- **Popup:** Esc means Deny. There's no shortcut for Allow, so a stray key can't approve anything.
- **After you press Esc:** requests are refused for 10 seconds without a popup. After that, the next one asks again.
- **Tray icon:** stop now, turn computer use off, reset approvals or open the log. It's only there while an agent session is open, and may be behind the **^** arrow.
- **Block an app for good:** add it to `blocked` in `config.json` in the install folder, for example `"blocked": ["Discord.exe"]`. Full paths work too.
- **Log:** `%LOCALAPPDATA%\OpenComputerUseGuard\actions.log` records which apps were used and when. It never contains typed text or window contents.

## Limits

> [!WARNING]
> The guard prevents surprises. It is not a security boundary: an agent with unrestricted shell access can bypass it.

- Windows only for now, and only tested by hand on Windows 10.
- An action already sent when you press Esc may still finish.
- The installer doesn't find OCU links in a project's own files (`.mcp.json`, `opencode.json`, `.codex/config.toml`) or OCU installed as a plugin. Remove those yourself.

<details>
<summary><b>Smaller limits</b></summary>

- The agent name on the popup is whatever the agent calls itself.
- Popup buttons and Esc ignore simulated input, so they may not work through some remote-desktop tools.
- Exclusive fullscreen games can cover the overlay. So can apps in Windows' mini mode, such as Calculator's "Always on top"; OCU doesn't find Calculator in that mode.
- Minimized apps are refused, and so are Win-key, Alt+Tab, Alt+Esc and Ctrl+Esc shortcuts.

</details>

## Development

To install from a clone and run it from that folder:

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

Add `-Link none` to leave your clients alone, or name them: `-Link codex,claude,opencode`. Run it again if you move the folder.

| File | Purpose |
|---|---|
| `guard.ts` | Rules, and the relay between client and OCU |
| `main.ts` | Entry point |
| `link.ts` | Adds the guard to clients and removes it |
| `state-dir.ts` | Where the off switch and log are kept |
| `overlay/Overlay.cs` | Border, popup, outline and tray icon. Rebuild with `build.ps1` |
| `demo.ts` | Shows the overlay without OCU |

```powershell
node --test test/*.test.ts   # guard and client links
./test/frame-test.ps1        # window outline
./test/install-test.ps1      # installer, from the last commit
```

To release, push a tag such as `v1.0.0`. GitHub runs the tests, then publishes the zip.

## License

[MIT](LICENSE) © 2026 Conor Daly. This is an unofficial project, not affiliated with Open Computer Use.
