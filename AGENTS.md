# Working on Open Computer Use Guard

## Do not touch the user's installed guard

The user may be using the guard while you work on it, possibly to supervise you. Breaking it can leave their other agents without computer use, or without supervision. Keep all development and testing separate from it.

**Their clients may run the guard straight from this folder.** Before editing, check whether `open_computer_use` in these files points here:
- `~/.claude.json`
- `~/.codex/config.toml`
- `~/.config/opencode/opencode.jsonc` or `opencode.json`
- T3 Code's MCP server list

If any does, or you cannot tell, work in a separate copy (a `git worktree` or clone in a temporary folder) and bring the changes back once they pass the tests.

Without the user's explicit permission, do not:
- run `setup` or `remove` with their real settings, or `npm install -g` / `npm uninstall -g` without a temporary prefix
- edit their client settings, skills or `%LOCALAPPDATA%\OpenComputerUseGuard` (off switch, block list and log)
- run `build.ps1` in a folder their clients use; it stops the running overlay and replaces it
- stop `node`, `open-computer-use` or `OpenComputerUseOverlay` processes that you did not start

**To run the guard or `cli.ts` by hand,** run `npm install --no-package-lock` and `build.ps1` in your separate copy, which add OCU and the overlay there. Then point these at temporary folders, in that process only: `USERPROFILE`, `LOCALAPPDATA`, `APPDATA`, `CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `XDG_CONFIG_HOME` and `npm_config_prefix`. The folders must exist. `test/package-test.mjs` shows how. Running from source is not isolated by itself: it shares the off switch and log with the installed guard.

**Ask before anything appears on screen.** `demo.ts` shows the real overlay. `live-test.ts` opens Notepad, uses the real mouse and keyboard, and needs the user to answer popups.

## Tests

These are safe to run while the user works:

| Command | Covers |
|---|---|
| `node --test test/*.test.ts` | Guard rules and client links, with a fake OCU and overlay |
| `powershell -ExecutionPolicy Bypass -File test/frame-test.ps1` | Window outline, on windows outside the visible screen |
| `node test/package-test.mjs` | Builds the npm package, then installs, links, updates and unlinks it in temporary folders |

`package-test.mjs` briefly adds a second tray icon.

## Files

- `guard.ts`: rules, and the relay between client and Open Computer Use (OCU)
- `main.ts`: MCP server entry point. `cli.ts`: the `open-computer-use-guard` command
- `link.ts`: adds the guard and its skill to clients, and removes them
- `state-dir.ts`: where the off switch, log, block list and overlay are kept
- `overlay/Overlay.cs`: border, banner, popup, outline and tray icon. `build.ps1` compiles it
- `skill/SKILL.md`: what agents are told about using the guard
- `build-package.mjs`: writes the npm package to `dist/`

## Rules

- **Refuse when unsure.** If the overlay, state or config is unavailable, the action must be refused. The window outline is the exception: it is only informational.
- **Never add a way for an agent to approve itself.** Popup buttons and Esc accept only real mouse and keyboard input.
- **Never log typed text or window contents.**
- Node runs the `.ts` files directly, so use only TypeScript that can be stripped: no enums, namespaces or parameter properties. Import with the `.ts` extension.
- `Overlay.cs` must compile with the C# 5 compiler included in Windows: no `$""`, `?.`, `nameof` or expression bodies.
- Keep OCU pinned to the exact version that was tested, in `package.json`.
- Do not offer a "download and run" one-liner as an installer. Windows Defender blocks that pattern as malware.
- Do not commit, push, tag or publish unless the user asks.
