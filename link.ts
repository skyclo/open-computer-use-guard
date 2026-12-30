// Connects the guard to Codex, Claude Code and OpenCode, adds a skill that tells their agents how to use it, and removes links that go straight to Open Computer Use (OCU).
// Used by the setup, remove and check commands in cli.ts.
import { execFileSync, spawn } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { home, packaged } from "./state-dir.ts";

const NAME = "open_computer_use";
const MAIN = join(import.meta.dirname, packaged ? "main.js" : "main.ts");
const ENV = "OPEN_COMPUTER_USE_ALLOW_GLOBAL_POINTER_FALLBACKS=1"; // real mouse and shortcuts; the guard still asks first

/** True for an earlier guard link and for any link straight to OCU, whatever it is called. */
export function isOcu(name: string, server: any): boolean {
  return /^open[-_]computer[-_]use$/i.test(name)
    || /open-computer-use/i.test([server?.command, server?.args].flat(2).filter(Boolean).join(" "));
}

type Node = { value: any; start: number; end: number; props?: Record<string, { from: number; node: Node }> };

/** Minimal JSON-with-comments reader that remembers where each property is, so one can be cut out without touching the rest. */
export function parseJsonc(text: string): Node {
  let i = 0;
  const fail = (): never => { throw new Error(`unexpected content at character ${i}`); };
  const skip = () => { i += /^(?:\s|\/\/[^\n]*|\/\*[\s\S]*?\*\/)*/.exec(text.slice(i))![0].length; };
  const read = (): Node => {
    skip();
    const start = i, open = text[i];
    if (open === "{" || open === "[") {
      const close = open === "{" ? "}" : "]", value: any = open === "{" ? {} : [], props: Node["props"] = {};
      i++;
      for (skip(); text[i] !== close; skip()) {
        const from = i;
        if (open === "{") {
          const key = read().value; skip();
          if (typeof key !== "string" || text[i++] !== ":") fail();
          const node = read(); value[key] = node.value; props![key] = { from, node };
        } else value.push(read().value);
        skip();
        if (text[i] === ",") i++; else if (text[i] !== close) fail();
      }
      return { value, start, end: ++i, props };
    }
    const token = /^(?:"(?:[^"\\]|\\.)*"|[-+\w.]+)/.exec(text.slice(i))?.[0] ?? fail();
    i += token.length;
    return { value: JSON.parse(token), start, end: i };
  };
  const root = read(); skip();
  if (i < text.length) fail();
  return root;
}

/** Removes OCU servers from OpenCode's config text: both `mcp.<name>` (older) and `mcp.servers.<name>`. */
export function removeFromOpencode(text: string): { text: string; removed: string[] } {
  const removed: string[] = [];
  for (;;) {
    const mcp = parseJsonc(text).props?.mcp?.node;
    let hit: { name: string; from: number; end: number } | undefined;
    for (const group of [mcp?.props?.servers?.node, mcp]) for (const [name, { from, node }] of Object.entries(group?.props ?? {})) {
      if (!hit && !(group === mcp && name === "servers") && isOcu(name, node.value)) hit = { name, from, end: node.end };
    }
    if (!hit) return { text, removed };
    const comma = /^(?:\s|\/\/[^\n]*|\/\*[\s\S]*?\*\/)*,/.exec(text.slice(hit.end));
    let { from, end } = hit;
    // Without a comma after it this was the last entry; the one before keeps its comma, which JSONC allows.
    if (comma) end += comma[0].length;
    const indent = /\n[ \t]*$/.exec(text.slice(0, from)), rest = /^[ \t]*(?=\r?\n)/.exec(text.slice(end));
    if (indent && rest) { from -= indent[0].length; if (text[from - 1] === "\r") from--; end += rest[0].length; }
    text = text.slice(0, from) + text.slice(end);
    removed.push(hit.name);
  }
}

/** The approval popup can take 50 seconds and Codex gives up on a call after 60, so allow more. */
export function withCodexTimeout(toml: string): string {
  return toml.replace(new RegExp(`^\\[mcp_servers\\.${NAME}\\][ \\t]*(\\r?\\n)(?!tool_timeout_sec)`, "m"), (header, newline) => `${header}tool_timeout_sec = 120${newline}`);
}

// Windows needs a shell to start .cmd launchers such as npm's; every argument is quoted.
function run(command: string, args: string[], cwd?: string): string {
  const windows = process.platform === "win32";
  if (windows && args.some(arg => /["%\r\n]/.test(arg))) throw new Error('paths containing " or % are not supported');
  return execFileSync(windows ? [command, ...args.map(arg => `"${arg}"`)].join(" ") : command, windows ? [] : args,
    { cwd, shell: windows, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], timeout: 60_000 });
}
const readJson = (file: string) => existsSync(file) ? JSON.parse(readFileSync(file, "utf8")) : {};

type Client = { label: string; skills: () => string; clean: () => string[]; add: () => void };
const clients: Record<string, Client> = {
  codex: {
    label: "Codex",
    skills: () => join(homedir(), ".agents", "skills"),
    clean() {
      const found = (JSON.parse(run("codex", ["mcp", "list", "--json"])) as any[]).filter(server => isOcu(server.name, server.transport)).map(server => server.name);
      for (const name of found) run("codex", ["mcp", "remove", name]);
      return found;
    },
    add() {
      run("codex", ["mcp", "add", NAME, "--env", ENV, "--", process.execPath, MAIN]);
      const file = join(process.env.CODEX_HOME || join(homedir(), ".codex"), "config.toml"), before = readFileSync(file, "utf8"), after = withCodexTimeout(before);
      if (after !== before) writeFileSync(file, after);
    },
  },
  claude: {
    label: "Claude Code",
    skills: () => join(process.env.CLAUDE_CONFIG_DIR || join(homedir(), ".claude"), "skills"),
    clean() {
      const config = readJson(join(process.env.CLAUDE_CONFIG_DIR || homedir(), ".claude.json")), removed: string[] = [];
      for (const [name, server] of Object.entries(config.mcpServers ?? {})) if (isOcu(name, server)) {
        run("claude", ["mcp", "remove", "--scope", "user", name]); removed.push(name);
      }
      // OCU's own installer adds itself per project, which would win over the link for all projects.
      for (const [project, settings] of Object.entries<any>(config.projects ?? {})) for (const [name, server] of Object.entries(settings?.mcpServers ?? {})) if (isOcu(name, server)) {
        if (!existsSync(project)) continue; // cannot be opened, so it cannot be used either
        run("claude", ["mcp", "remove", "--scope", "local", name], project); removed.push(`${name} in ${project}`);
      }
      return removed;
    },
    add() { run("claude", ["mcp", "add", "--scope", "user", NAME, "-e", ENV, "--", process.execPath, MAIN]); },
  },
  opencode: {
    label: "OpenCode",
    skills: () => join(process.env.XDG_CONFIG_HOME || join(homedir(), ".config"), "opencode", "skills"),
    clean() {
      const dir = join(process.env.XDG_CONFIG_HOME || join(homedir(), ".config"), "opencode"), all: string[] = [];
      for (const file of ["opencode.jsonc", "opencode.json", "config.json"].map(name => join(dir, name))) {
        if (!existsSync(file)) continue;
        const { text, removed } = removeFromOpencode(readFileSync(file, "utf8"));
        if (!removed.length) continue;
        copyFileSync(file, `${file}.before-ocu-guard`);
        writeFileSync(file, text);
        all.push(...removed);
      }
      return all;
    },
    add() { run("opencode", ["mcp", "add", "--global", "--env", ENV, NAME, "--", process.execPath, MAIN]); },
  },
};

/** Starts the guard as a client would and waits for its tool list. Controls nothing and shows nothing. */
function check(): Promise<number> {
  return new Promise((resolve, reject) => {
    const child = spawn(process.execPath, [MAIN], { stdio: ["pipe", "pipe", "pipe"] });
    let errors = "";
    const timer = setTimeout(() => done(new Error("no answer within 20 seconds")), 20_000);
    const done = (result: number | Error) => {
      clearTimeout(timer); child.stdin.end();
      if (typeof result === "number") resolve(result); else reject(new Error(`the guard did not start: ${result.message}\n${errors.trim()}`));
    };
    child.stdin.on("error", () => {});
    child.stderr.on("data", data => errors += data);
    child.on("error", done).on("exit", code => done(new Error(`it exited with code ${code}`)));
    createInterface({ input: child.stdout }).on("line", line => { const message = JSON.parse(line); if (message.id === 2) done(message.result?.tools?.length || new Error("it has no tools")); });
    for (const message of [
      { id: 1, method: "initialize", params: { protocolVersion: "2025-03-26", capabilities: {}, clientInfo: { name: "ocu-guard-check", version: "1" } } },
      { method: "notifications/initialized" }, { id: 2, method: "tools/list" },
    ]) child.stdin.write(JSON.stringify({ jsonrpc: "2.0", ...message }) + "\n");
  });
}

/** Links the named clients or every one that is installed. --remove unlinks, --check only tests that the guard starts. */
export async function link(args: string[]) {
  const remove = args.includes("--remove"), wanted = args.filter(arg => !arg.startsWith("--"));
  const unknown = [...wanted.filter(name => !Object.hasOwn(clients, name)), ...args.filter(arg => arg.startsWith("--") && !["--remove", "--check"].includes(arg))];
  if (unknown.length) throw new Error(`unknown: ${unknown.join(", ")}. Use codex, claude or opencode.`);
  if (!remove) {
    if (process.platform === "win32" && !existsSync(join(home, "overlay", "OpenComputerUseOverlay.exe"))) throw new Error("the overlay is not built. Run the setup command first.");
    console.log(`Guard starts and offers ${await check()} tools.`);
    if (args.includes("--check")) return;
  }
  for (const name of wanted.length ? wanted : Object.keys(clients)) {
    const { label, skills, clean, add } = clients[name], skill = join(skills(), "open-computer-use-guard");
    try { run(name, ["--version"]); } catch {
      console.log(`${label}: not installed, skipped.`);
      if (wanted.length) process.exitCode = 1;
      continue;
    }
    try {
      const removed = clean();
      if (removed.length) console.log(`${label}: removed ${removed.join(", ")}.`);
      if (remove) { rmSync(skill, { recursive: true, force: true }); if (!removed.length) console.log(`${label}: nothing to remove.`); continue; }
      add();
      mkdirSync(skill, { recursive: true });
      copyFileSync(join(import.meta.dirname, "skill", "SKILL.md"), join(skill, "SKILL.md"));
      console.log(`${label}: linked. Restart it to use the guard.`);
    } catch (error: any) {
      console.error(`${label}: failed. ${String(error.stderr || error.message).trim()}`);
      process.exitCode = 1;
    }
  }
}
