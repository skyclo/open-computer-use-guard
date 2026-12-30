# Open Computer Use Guard

Sits between T3 Code and `open-computer-use` (OCU). OCU itself is not modified.

- Shows a border and banner on every monitor before each action, and refuses the action if they cannot be shown.
- Outlines the window being controlled, at that window's own level, so windows covering it also cover the outline.
- Asks before each app is used. Approvals last for one action or for the session (one thread). Esc on the popup means Deny; there is no shortcut for Allow, so a stray key cannot approve. The agent name is what the agent calls itself.
- **Esc** stops all sessions and clears approvals. Requests in the next 10 seconds are refused without a popup; after that, the next one asks again.
- **Tray icon** (it may be behind the ^ arrow, and exists only while a session is open): stop now, turn computer use off until you turn it back on, reset approvals, open the log.

## Files
- `guard.ts`: rules and MCP relay, shared by all platforms. `main.ts`: entry point.
- `overlay/Overlay.cs`: Windows overlay. Build with `build.ps1`; the exe is not in Git, so do this once after cloning.
- `config.json`: `blocked` takes program names (`"Discord.exe"`) or full paths. Changes apply to the next action.
- `%LOCALAPPDATA%\OpenComputerUseGuard` (set in `state-dir.ts`): `state.json` holds the off switch and last stop, shared by all sessions; `actions.log` records what was used and when. Typed text and window contents are never logged.
- `demo.ts`: shows the overlay without OCU. `node --test test/guard.test.ts` and `test/frame-test.ps1` run the tests.

## Limits
- This prevents surprises; it is not a security boundary. An agent with unrestricted shell access can bypass it.
- An action already sent when Esc is pressed may still finish.
- Popup buttons and Esc ignore simulated input, so they may not work through some remote-desktop tools.
- Exclusive fullscreen games can cover the overlay.
- Minimized apps are refused, and so are Win-key, Alt+Tab, Alt+Esc and Ctrl+Esc shortcuts.

## Undo
Point T3 Code's `open_computer_use` server back at OCU: `node <npm root>/open-computer-use/bin/open-computer-use mcp`.
