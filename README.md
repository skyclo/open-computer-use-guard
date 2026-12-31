<div align="center">

# Open Computer Use Guard

**See, approve and stop AI agents that use your apps.**

[![Test](https://github.com/skyclo/open-computer-use-guard/actions/workflows/test.yml/badge.svg?branch=main)](https://github.com/skyclo/open-computer-use-guard/actions/workflows/test.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-ffd000)](LICENSE)

<img src="https://raw.githubusercontent.com/skyclo/open-computer-use-guard/main/docs/overlay.png" width="820" alt="Yellow border around the screen, a banner saying Claude is using Notepad, and a popup asking for permission">

</div>
<br/>

[Open Computer Use](https://github.com/ifuryst/open-computer-use) (OCU) lets AI agents click, type and take screenshots in your apps, but nothing on screen tells you when it happens.

Open Computer Use Guard makes agents ask first, shows you when they're working, and lets you stop them with one key. It works with Claude Code, Codex, OpenCode, T3 Code and other MCP clients.

**This is a beta.** Expect rough edges, and please [report problems](https://github.com/skyclo/open-computer-use-guard/issues).

## Contents

- [Features](#features)
- [Install](#install)
  - [Windows](#windows)
- [Usage](#usage)
- [Limits](#limits)
- [Development](#development)
- [License](#license)

## Features

- ✋ Agents need your permission for each app, either for one action or for the whole session.
- 🟡 A yellow border and banner appear on every monitor while an agent is working.
- 🔲 The window being controlled gets its own outline.
- 🛑 Esc stops every agent session and takes back all approvals.
- 🔌 A tray icon lets you turn computer use off completely.
- 🚫 Apps on your block list are always refused.
- 📝 A log on your computer records which apps were used and when.

## Install

### Windows

You need [Node.js](https://nodejs.org) 22 or newer. In Command Prompt:

```
npm install -g open-computer-use-guard
open-computer-use-guard setup
```

Then restart your AI clients. The next time an agent wants to use an app, you get a popup.

`setup` builds the overlay with the C# compiler included in Windows. It then links Claude Code, Codex and OpenCode, whichever you have, for all your projects. To link only some, name them: `open-computer-use-guard setup claude codex`.

> [!IMPORTANT]
> `setup` also **removes links straight to OCU** from those clients' user settings, because they would bypass the guard.

You don't need to install OCU yourself. If you already did, run `npm uninstall -g open-computer-use` so agents can't start it without the guard. npm may warn that an install script of `open-computer-use` was blocked. That's fine; the script only prints a message.

**T3 Code and other MCP clients:** add a server named `open_computer_use` with the command `setup` prints at the end. "Claude Code" doesn't include the Claude desktop app.

**Update:** close your AI clients, then run the same two commands. Your block list is kept.

**Uninstall:**

```
open-computer-use-guard remove
npm uninstall -g open-computer-use-guard
```

If you added the guard to another client yourself, remove it there too. Your block list and log stay in `%LOCALAPPDATA%\OpenComputerUseGuard` until you delete that folder.

## Usage

- **Answering the popup:** allow one action, allow the app for the rest of the session, or deny it. Esc also denies. If you don't answer within 50 seconds, it's denied.
- **Stopping an agent:** press Esc while it's working. Agents can't ask again for 10 seconds.
- **Turning computer use off:** use the tray icon. It stays off until you turn it back on. The icon only appears while an agent session is open. On Windows, it may be hidden behind the **^** arrow.
- **Resetting approvals or opening the log:** these are in the tray icon's menu too.
- **Blocking an app:** add it to `config.json`, for example `"blocked": ["Discord.exe"]`.

On Windows, `config.json` and the log (`actions.log`) are in `%LOCALAPPDATA%\OpenComputerUseGuard`. The log doesn't include what was typed or shown.

`setup` also adds a skill that tells agents to try once more after a refusal, then give up. It tells them never to go around the guard. For other clients, copy [`skill/SKILL.md`](skill/SKILL.md) into their skills folder.

## Limits

- The guard is not a security boundary. An agent with unrestricted shell access can bypass it.
- Only Windows is supported so far, and it has only been tested by hand on Windows 10.
- Pressing Esc may not stop an action that has already been sent.
- The popup shows whatever name the agent gives itself.
- Fullscreen games and always-on-top mini windows, such as Calculator's, can cover the border and popup.
- The popup and Esc ignore simulated input, so they may not work over some remote desktop tools.
- System-wide shortcuts such as Win-key combinations and Alt+Tab are always blocked.
- `setup` doesn't find direct OCU links in a project's own files (`.mcp.json`, `opencode.json`, `.codex/config.toml`) or in plugins. Remove those yourself.

## Development

Read [AGENTS.md](AGENTS.md) first, even if you're not an agent. It explains how to work on the guard without disturbing the one you're using.

```
node --test test/*.test.ts                                          # guard and client links
powershell -ExecutionPolicy Bypass -File test/frame-test.ps1        # window outline
node test/package-test.mjs                                          # npm package: install, update, unlink
```

To release, update the version in `package.json` and push a matching tag, such as `v0.1.0`. GitHub runs the tests, then publishes to npm.

## License

[MIT](LICENSE) © 2026 Conor Daly. This is an unofficial project, not affiliated with Open Computer Use.
