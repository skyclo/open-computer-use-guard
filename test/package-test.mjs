// Builds the npm package, installs it like a user would, links the clients found on this PC, updates and unlinks.
// Every folder it writes to is temporary, so an installed guard and the real client settings are not touched.
import assert from "node:assert/strict";
import { execSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const root = join(import.meta.dirname, ".."), temp = mkdtempSync(join(tmpdir(), "ocu-guard-test-"));
const folder = name => { const path = join(temp, name); mkdirSync(path, { recursive: true }); return path; };
const env = { ...process.env, USERPROFILE: folder("home"), LOCALAPPDATA: folder("local"), APPDATA: folder("roaming"),
  CODEX_HOME: folder("codex"), CLAUDE_CONFIG_DIR: folder("claude"), XDG_CONFIG_HOME: folder("xdg"), npm_config_prefix: folder("npm") };
const run = command => { console.log(`> ${command}`); const text = execSync(command, { cwd: temp, env, encoding: "utf8", stdio: ["ignore", "pipe", "inherit"], timeout: 120_000 }); console.log(text.trim()); return text; };
const guard = `"${join(env.npm_config_prefix, "open-computer-use-guard.cmd")}"`;
const skills = () => readdirSync(temp, { recursive: true }).filter(file => /skills[\\/]open-computer-use-guard[\\/]SKILL\.md$/.test(file) && !file.startsWith("npm"));
try {
  execSync(`"${process.execPath}" --no-warnings build-package.mjs`, { cwd: root, stdio: "inherit" });
  const file = run(`npm pack "${join(root, "dist")}" --silent`).trim();
  run(`npm install -g --no-fund --no-audit "${join(temp, file)}"`);
  assert.ok(!existsSync(join(env.npm_config_prefix, "open-computer-use.cmd")), "OCU's own command, which skips the guard, is not added");

  const linked = [...run(`${guard} setup`).matchAll(/^(.+): linked/gm)].length;
  assert.equal(skills().length, linked, "every linked client got the skill");
  const config = join(env.LOCALAPPDATA, "OpenComputerUseGuard", "config.json");
  writeFileSync(config, '{ "blocked": ["mine.exe"], "approvalTimeoutSeconds": 50 }');

  run(`npm install -g --no-fund --no-audit "${join(temp, file)}"`);
  run(`${guard} setup`);
  assert.match(readFileSync(config, "utf8"), /mine\.exe/, "an update keeps the block list");

  run(`${guard} remove`);
  assert.equal(skills().length, 0, "unlinking removes the skill");
  console.log(`PASS install, setup (${linked} clients linked), update, remove`);
} finally {
  await new Promise(resolve => setTimeout(resolve, 3000)); // the checked guard is still closing
  try { rmSync(temp, { recursive: true, force: true, maxRetries: 5, retryDelay: 500 }); } catch { console.log(`could not delete ${temp}`); }
}
