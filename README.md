# Open Computer Use Guard

[Open Computer Use](https://github.com/ifuryst/open-computer-use) (OCU) lets AI agents click, type and take screenshots in your Windows apps, without showing you when it happens. This guard sits between the agent and OCU so you can see it, choose which apps it may use, and stop it.

![Yellow border around the screen, a banner saying which agent is using which app, and a popup asking for permission](docs/overlay.png)

- **You approve each app** the first time an agent wants it, for one action or for the session. No answer means no.
- **You can see it.** A yellow border and banner appear on every monitor before each action, and the controlled window gets an outline. If the border cannot be shown, the action is refused.
- **Esc stops it** in every session at once and clears all approvals.
- **A tray icon** turns computer use off until you turn it back on.

It works with Claude Code, Codex, OpenCode, T3 Code and other MCP clients. Windows only for now; it has been tested by hand on Windows 10. This is an unofficial project, not affiliated with Open Computer Use, which it does not modify.

## Install

1. Install [Node.js](https://nodejs.org) 24 or newer if you do not have it (22.18+ also works).
2. Download [open-computer-use-guard.zip](https://github.com/skyclo/open-computer-use-guard/releases/latest/download/open-computer-use-guard.zip), then right-click it and choose **Extract All**.
3. Double-click `install.cmd` in the extracted folder. Windows may warn you because it came from the internet and is not signed; it is a short text file you can read first.
4. Restart your AI clients.

The next time an agent wants to use an app, you get a popup.

The installer:
1. copies the guard to `%LOCALAPPDATA%\Programs\OpenComputerUseGuard`
2. installs OCU with npm if it is missing
3. builds the overlay with the C# compiler included in Windows
4. checks that the guard starts, then adds it to Claude Code, Codex and OpenCode, whichever you have, for all your projects. **Links straight to OCU in their user settings are removed**, because they would bypass the guard.

**T3 Code and other MCP clients:** add a server named `open_computer_use` with the command the installer prints at the end. "Claude" above means Claude Code, not the Claude desktop app.

**Update:** do the same with the new zip. Your block list is kept.

**Uninstall:** run this, then delete `%LOCALAPPDATA%\Programs\OpenComputerUseGuard` and `%LOCALAPPDATA%\OpenComputerUseGuard`. OCU itself stays; remove it with `npm uninstall -g open-computer-use`.

```powershell
node "$env:LOCALAPPDATA\Programs\OpenComputerUseGuard\link.ts" --remove
```

## Use

- On the popup, Esc means Deny. There is no shortcut for Allow, so a stray key cannot approve.
- After Esc stops an agent, requests in the next 10 seconds are refused without a popup. After that, the next one asks again.
- The tray icon may be behind the ^ arrow, and exists only while an agent session is open. It can also stop now, reset approvals and open the log.
- To block apps for good, add them to `blocked` in `config.json` in the install folder, as program names (`"Discord.exe"`) or full paths. Changes apply to the next action.
- `%LOCALAPPDATA%\OpenComputerUseGuard\actions.log` records which apps were used and when. Typed text and window contents are never logged.

## Limits

- This prevents surprises; it is not a security boundary. An agent with unrestricted shell access can bypass it.
- The agent name on the popup is what the agent calls itself.
- An action already sent when Esc is pressed may still finish.
- Links in a project's own files (`.mcp.json`, `opencode.json`, `.codex/config.toml`) and OCU installed as a plugin are not found by the installer. Remove those yourself.
- Popup buttons and Esc ignore simulated input, so they may not work through some remote-desktop tools.
- Exclusive fullscreen games can cover the overlay, and so can apps in Windows' mini mode, such as Calculator's "Always on top". OCU does not find Calculator in that mode.
- Minimized apps are refused, and so are Win-key, Alt+Tab, Alt+Esc and Ctrl+Esc shortcuts.

## Development

From a clone, `powershell -ExecutionPolicy Bypass -File install.ps1` installs from that folder instead. Add `-Link none` to leave your clients alone, or name them: `-Link codex,claude,opencode`. The links point at the folder, so run it again if you move it.

- `guard.ts`: rules and MCP relay. `main.ts`: entry point. `link.ts`: client setup. `state-dir.ts`: where state is kept.
- `overlay/Overlay.cs`: the Windows overlay. Rebuild with `build.ps1`. `demo.ts` shows it without OCU.
- Tests: `node --test test/*.test.ts`, `test/frame-test.ps1` and `test/install-test.ps1` (which tests the last commit).
- Release: push a tag such as `v1.0.0`. GitHub runs the tests and publishes the release.

## License

[MIT](LICENSE)
