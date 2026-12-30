// Shared, platform-neutral core. Speaks MCP to the client and to Open Computer Use (OCU), and
// lets an action through only after: not off or just stopped -> app approved -> overlay confirmed visible.
// Every uncertain case refuses. Runs directly on Node (type stripping), no build step.
import { spawn, type ChildProcess } from "node:child_process";
import { appendFileSync, mkdirSync, readFileSync, renameSync, statSync } from "node:fs";
import { join } from "node:path";
import { createInterface } from "node:readline";

type Json = Record<string, any>;
export type Command = { command: string; args: string[]; env?: NodeJS.ProcessEnv };
export type Options = { dir: string; stateDir: string; ocu: Command; overlay: Command; send: (message: Json) => void; onOcuExit?: () => void };
type Identity = { pid: number; path: string; name: string };
type Config = { blocked: string[]; approvalTimeoutSeconds: number };
type Call = { cancelled: boolean; abort: (reason: string) => void; aborted: Promise<never>; childId?: number };

// Tools this guard understands. Anything else (for example a tool added by an OCU update) is refused.
const APP_TOOLS: Record<string, string> = {
  list_windows: "It wants to see which windows are open.",
  get_app_state: "It wants to read the window and take a screenshot.",
  query: "It wants to look for a control.",
  click: "It wants to click something.",
  perform_secondary_action: "It wants to use a control.",
  scroll: "It wants to scroll.",
  drag: "It wants to drag something.",
  type_text: "It wants to type text.",
  press_key: "It wants to press keys.",
  set_value: "It wants to change a value.",
  select_text: "It wants to select text.",
};
const QUIET_MS = 10_000;
const STOPPED = "The user pressed Stop, which cancelled this and cleared all app approvals. Do not retry on your own or work around this: tell the user, and continue only if they ask you to.";
const OFF = "The user has turned computer use off. Do not retry or work around this. They can turn it back on from the Open Computer Use Guard tray icon (it may be behind the ^ arrow).";
const sleep = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));
class Refusal extends Error {}

class JsonChild {
  alive = true;
  private child: ChildProcess;
  constructor(command: Command, onMessage: (message: Json) => void, onExit: () => void) {
    this.child = spawn(command.command, command.args, { stdio: ["pipe", "pipe", "inherit"], windowsHide: true, env: command.env ?? process.env });
    const ended = () => { if (this.alive) { this.alive = false; onExit(); } };
    this.child.on("error", ended);
    this.child.on("exit", ended);
    this.child.stdin!.on("error", ended);
    createInterface({ input: this.child.stdout! }).on("line", line => {
      let message: Json;
      try { message = JSON.parse(line); } catch { return; }
      if (message && typeof message === "object") onMessage(message);
    });
  }
  send(message: Json) {
    if (!this.alive) throw new Refusal("A required helper process is not running.");
    this.child.stdin!.write(JSON.stringify(message) + "\n");
  }
  close() { this.child.stdin?.end(); }
}

type Waiter = { resolve: (value: Json) => void; reject: (error: Error) => void; timer?: NodeJS.Timeout };

export function isSystemShortcut(key: string): boolean {
  const parts = key.toLowerCase().split("+").map(part => part.trim());
  const has = (...names: string[]) => names.some(name => parts.includes(name));
  if (has("super", "win", "cmd", "meta", "super_l", "super_r", "lwin", "rwin")) return true;
  if (has("alt") && has("tab", "esc", "escape")) return true;
  return has("ctrl", "control") && has("esc", "escape");
}

// The agent's own introduction, passed on by T3 Code. It is a claim, not proof, so it is only ever used as a label.
export function agentName(client: any): string {
  const name = String(client?.name ?? "");
  const known: [RegExp, string][] = [[/claude/i, "Claude"], [/codex|chatgpt|openai/i, "Codex"], [/gemini/i, "Gemini"], [/antigravity/i, "Antigravity"],
    [/cursor/i, "Cursor"], [/opencode/i, "OpenCode"], [/copilot/i, "Copilot"], [/grok/i, "Grok"], [/kiro/i, "Kiro"], [/t3-pi/i, "Pi"]];
  const match = known.find(([pattern]) => pattern.test(name));
  if (match) return match[1];
  const label = String(client?.title ?? name).replace(/[^\p{L}\p{N} ._-]/gu, "").trim().slice(0, 24);
  return /^t3[ _-]?code/i.test(label) ? "" : label; // empty: the popup says "the AI agent"
}

// Built from the actual call, so it says what will really happen.
export function describe(tool: string, args: Json): string {
  if (tool === "get_app_state" && args.include_screenshot === false) return "It wants to read the text in the window.";
  if (tool === "get_app_state" && args.include_ax === false) return "It wants to take a screenshot of the window.";
  const key = String(args.key ?? "").replace(/[^\w+ -]/g, "").slice(0, 24);
  if (tool === "press_key" && key) return `It wants to press ${key}.`;
  return APP_TOOLS[tool];
}

// Which window to outline. Mirrors OCU's choice: the topmost ordinary window, or the dialog blocking it.
export function pickWindow(windows: Json[], query: string, asked?: unknown): number {
  const usable = windows.filter(window => window.kind !== "popup");
  const found = usable.find(window => window.window_id === asked)
    ?? usable.find(window => window.kind === "taskbar" && String(window.title).toLowerCase() === query.trim().toLowerCase())
    ?? usable.find(window => window.kind === "window" && window.enabled)
    ?? usable.find(window => window.kind === "owned" && window.enabled) ?? usable[0];
  return Number(found?.window_id) || 0;
}

export class Guard {
  private options: Options;
  private ocu: JsonChild;
  private ocuWaiting = new Map<number, Waiter>();
  private overlay?: JsonChild;
  private overlayWaiting = new Map<number, Waiter>();
  private nextId = 1;
  private queue: Promise<unknown> = Promise.resolve();
  private calls = new Map<string | number, Call>();
  private allowed = new Set<string>();
  private denied = new Set<string>();
  private epoch?: number;
  private stoppedAt = 0;
  private agent = "";
  private windows: Json[] = [];
  private observed = new Map<string, unknown>();

  constructor(options: Options) {
    this.options = options;
    // App launching would start programs before anyone could approve them.
    const env = { ...(options.ocu.env ?? process.env) };
    delete env.OPEN_COMPUTER_USE_WINDOWS_ALLOW_APP_LAUNCH;
    this.ocu = new JsonChild({ ...options.ocu, env }, message => {
      if (message.id == null) return;
      this.settle(this.ocuWaiting, message.id, message);
    }, () => {
      this.failAll(this.ocuWaiting, "Open Computer Use exited unexpectedly.");
      options.onOcuExit?.();
    });
    this.startOverlay();
  }

  close() { this.ocu.close(); this.overlay?.close(); }

  receive(line: string) {
    if (!line.trim()) return;
    let message: Json;
    try { message = JSON.parse(line); } catch { return this.fail(null, -32700, "Invalid JSON"); }
    if (!message || typeof message !== "object" || Array.isArray(message)) return this.fail(null, -32600, "Invalid request");
    const { id, method } = message;
    if (id == null) {
      if (method === "notifications/cancelled") this.cancel(message.params?.requestId);
      else if (method === "notifications/initialized" || method === "notifications/turn-ended") {
        try { this.ocu.send({ jsonrpc: "2.0", method, ...(message.params ? { params: message.params } : {}) }); } catch { /* exit handler reports it */ }
      }
      return;
    }
    if (method === "ping") return this.options.send({ jsonrpc: "2.0", id, result: {} });
    if (method === "initialize") this.log({ connected: message.params?.clientInfo });
    if (method === "initialize") this.agent = agentName(message.params?.clientInfo);
    if (method === "initialize" || method === "tools/list") return void this.passThrough(id, method, message.params);
    if (method === "tools/call") return void this.call(id, message.params);
    this.fail(id, -32601, "Method not supported");
  }

  private fail(id: any, code: number, message: string) { this.options.send({ jsonrpc: "2.0", id, error: { code, message } }); }

  private async passThrough(id: any, method: string, params: any) {
    try {
      const reply = await this.ask(method, params);
      if (method === "tools/list" && Array.isArray(reply.result?.tools)) {
        reply.result.tools = reply.result.tools.filter((tool: Json) => tool.name === "list_apps" || Object.hasOwn(APP_TOOLS, tool.name));
      }
      if (method === "initialize" && reply.result) {
        reply.result.instructions = `${reply.result.instructions ?? ""}\n\nOpen Computer Use Guard: the user approves each app in a popup, sees an on-screen indicator, and can press Esc to stop. If a call is refused or stopped, tell the user; never work around it with other tools.`;
      }
      this.options.send({ ...reply, id });
    } catch (error) { this.fail(id, -32603, (error as Error).message); }
  }

  private call(id: string | number, params: any) {
    let abort!: (reason: string) => void;
    const aborted = new Promise<never>((_, reject) => { abort = reason => reject(new Refusal(reason)); });
    aborted.catch(() => {});
    const call: Call = { cancelled: false, abort, aborted };
    this.calls.set(id, call);
    const tool = String(params?.name ?? "");
    // Strictly one action at a time, in order.
    const run = this.queue.then(() => this.guarded(call, tool, params?.arguments ?? {}));
    this.queue = run.catch(() => {});
    run.then(result => result, error => {
      this.log({ tool, outcome: "refused", reason: error.message });
      return { content: [{ type: "text", text: error.message }], isError: true };
    }).then(result => {
      this.calls.delete(id);
      if (!call.cancelled) this.options.send({ jsonrpc: "2.0", id, result });
    });
  }

  private cancel(id: any) {
    const call = this.calls.get(id);
    if (!call) return;
    call.cancelled = true;
    if (call.childId != null) {
      try { this.ocu.send({ jsonrpc: "2.0", method: "notifications/cancelled", params: { requestId: call.childId } }); } catch { /* already gone */ }
    }
    call.abort("Cancelled by the client.");
  }

  private check(call: Call) { if (call.cancelled) throw new Refusal("Cancelled by the client."); }

  private async guarded(call: Call, tool: string, args: Json): Promise<Json> {
    this.check(call);
    const appTool = Object.hasOwn(APP_TOOLS, tool);
    if (!appTool && tool !== "list_apps") throw new Refusal(`Open Computer Use Guard does not allow the tool "${tool}".`);
    const config = this.readConfig();
    if (!this.overlay?.alive) this.startOverlay();
    await this.askOverlay("ping", {}, 8000);
    const epoch = await this.checkState();

    if (!appTool) return this.perform(call, epoch, tool, args, "your app list", async result => this.hideTitles(result));

    if (typeof args.app !== "string" || !args.app.trim()) throw new Refusal("Missing required argument: app");
    if (tool === "press_key" && isSystemShortcut(String(args.key ?? ""))) {
      throw new Refusal("Open Computer Use Guard blocks system-wide shortcuts because they act outside the approved app.");
    }
    const once = new Set<string>();
    let apps: Identity[];
    for (let round = 0; ; round++) {
      if (round > 5) throw new Refusal("The target app keeps changing. No action was taken.");
      apps = await this.resolve(args.app);
      const next = apps.find(app => !this.permitted(app, config, once));
      if (!next) break;
      const decision = await this.approve(call, next, describe(tool, args), config);
      this.check(call);
      await this.checkState(epoch);
      const key = next.path.toLowerCase();
      this.log({ tool, app: next.path, decision });
      if (decision === "session") this.allowed.add(key);
      else if (decision === "once") once.add(key);
      else {
        if (decision === "deny") this.denied.add(key);
        throw new Refusal(`The user did not allow access to ${next.name}${decision === "timeout" ? " (no answer)" : ""}. Do not work around this.`);
      }
      // The answer may have taken a while: resolve again before acting.
    }
    const target = apps[0];
    const processName = target.path.split(/[\\/]/).pop()!.replace(/\.exe$/i, "").toLowerCase();
    const query = args.app.trim().toLowerCase();
    // Titles can change between the check and the action, so pin title matches to the process ID.
    const stable = query.replace(/\.exe$/, "") === processName || (processName === "explorer" && /^taskbar( \d+)?$/.test(query));
    // Actions apply to the window observed last, so remember an explicit choice.
    if (tool === "get_app_state") this.observed.set(query, args.window_id);
    const outline = pickWindow(this.windows, args.app, this.observed.get(query));
    const forwarded = { ...args, app: stable ? args.app : String(target.pid) };
    return this.perform(call, epoch, tool, forwarded, target.name, async result => {
      if (tool === "list_windows" || result.isError) return result;
      // Confirm which process OCU really used; never hand over another app's content.
      const text = result.content?.find((item: Json) => item.type === "text")?.text ?? "";
      const pid = Number(/^App=.*\(pid (\d+)\)/m.exec(text)?.[1]);
      const actual = pid ? await this.identify([pid]).catch(() => []) : [];
      if (!actual.length || !this.permitted(actual[0], config, once, true)) {
        this.log({ tool, app: actual[0]?.path ?? "unknown", outcome: "withheld" });
        throw new Refusal("The action finished, but the window now in front belongs to an app that is not approved or could not be verified, so its contents were withheld. Call get_app_state to continue.");
      }
      return result;
    }, target.path, outline);
  }

  private async perform(call: Call, epoch: number, tool: string, args: Json, label: string, finish: (result: Json) => Promise<Json>, path?: string, outline = 0): Promise<Json> {
    try {
      await this.askOverlay("begin", { app: label, agent: this.agent, window: outline }, 3000);
      await this.checkState(epoch);
      this.check(call);
      const reply = await Promise.race([this.ask("tools/call", { name: tool, arguments: args }, call), call.aborted]);
      if (reply.error) throw new Refusal(reply.error.message ?? "Open Computer Use returned an error.");
      const result = await finish(reply.result ?? {});
      await this.checkState(epoch);
      this.log({ tool, app: path, outcome: result.isError ? "error" : "done" });
      return result;
    } finally {
      this.askOverlay("end", {}, 3000).catch(() => {});
    }
  }

  private permitted(app: Identity, config: Config, once: Set<string>, quiet = false): boolean {
    const path = app.path.toLowerCase();
    const file = path.split(/[\\/]/).pop()!;
    const blocked = config.blocked.some(entry => {
      const rule = entry.toLowerCase();
      return rule === path || rule === file || `${rule}.exe` === file;
    });
    if (blocked || path.startsWith(this.options.dir.toLowerCase())) {
      if (quiet) return false;
      throw new Refusal(`${app.name} is on the user's block list. Do not work around this.`);
    }
    if (this.denied.has(path)) {
      if (quiet) return false;
      throw new Refusal(`The user denied access to ${app.name}. Do not work around this.`);
    }
    return this.allowed.has(path) || once.has(path);
  }

  // OCU's own matching decides the target, so ask it which processes a query means.
  private async resolve(app: string): Promise<Identity[]> {
    const reply = await this.ask("tools/call", { name: "list_windows", arguments: { app } });
    const text = reply.result?.content?.[0]?.text ?? reply.error?.message ?? "";
    if (reply.error || reply.result?.isError) throw new Refusal(text || "The app could not be found.");
    let windows: Json[];
    try { windows = JSON.parse(text).windows; } catch { throw new Refusal("The target app could not be verified."); }
    this.windows = windows ?? [];
    const pids = [...new Set((windows ?? []).map(window => Number(window.pid)))];
    if (!pids.length) throw new Refusal(`"${app}" has no visible window. It may be minimized; ask the user to restore it.`);
    return this.identify(pids);
  }

  private async identify(pids: number[]): Promise<Identity[]> {
    const { apps } = await this.askOverlay("identify", { pids }, 5000);
    if (!Array.isArray(apps) || apps.length !== pids.length || apps.some((app: Identity) => !app.path)) throw new Refusal("The target program could not be identified.");
    return apps;
  }

  private async approve(call: Call, app: Identity, action: string, config: Config): Promise<string> {
    const seconds = config.approvalTimeoutSeconds;
    try {
      const reply = this.askOverlay("ask", { app: app.name, path: app.path, action, agent: this.agent, seconds }, seconds * 1000 + 5000);
      reply.catch(() => {});
      return String((await Promise.race([reply, call.aborted])).decision);
    } catch (error) {
      try { this.overlay?.send({ id: this.nextId++, cmd: "dismiss" }); } catch { /* overlay is gone, and so is the popup */ }
      throw error;
    }
  }

  private async hideTitles(result: Json): Promise<Json> {
    for (const item of result.content ?? []) {
      if (item.type !== "text" || result.isError) continue;
      const lines = String(item.text).split("\n");
      const pids = [...new Set(lines.map(line => Number(/ \[running, pid=(\d+),/.exec(line)?.[1])).filter(Boolean))];
      const known = new Map<number, Identity>();
      for (const pid of pids) await this.identify([pid]).then(([app]) => known.set(pid, app), () => {});
      item.text = lines.map(line => {
        const match = /^(.*? \[running, pid=(\d+), window=)/.exec(line);
        if (!match) return line.includes("running") ? "(entry hidden)" : line;
        const app = known.get(Number(match[2]));
        return line.startsWith("Taskbar") || (app && this.allowed.has(app.path.toLowerCase())) ? line : `${match[1]}(title hidden until approved)]`;
      }).join("\n");
    }
    return result;
  }

  // state.json is shared by every running guard, so Esc in one session stops all of them. Each stop or reset
  // changes the epoch; an action that began under an older epoch must not continue.
  private async checkState(expected?: number): Promise<number> {
    let state: Json | undefined;
    for (let attempt = 0; attempt < 5 && !state; attempt++) {
      try { state = JSON.parse(readFileSync(join(this.options.stateDir, "state.json"), "utf8")); } catch { await sleep(20); }
    }
    if (typeof state?.off !== "boolean" || typeof state.epoch !== "number" || typeof state.stoppedAt !== "number") throw new Refusal("Open Computer Use Guard cannot read its stop state, so it refused the action.");
    if (this.epoch !== state.epoch) { this.allowed.clear(); this.denied.clear(); this.epoch = state.epoch; }
    if (state.off) throw new Refusal(OFF);
    if (Math.abs(Date.now() - Math.max(state.stoppedAt, this.stoppedAt)) < QUIET_MS) throw new Refusal(STOPPED);
    if (expected !== undefined && expected !== state.epoch) throw new Refusal("App approvals were reset, so this action was dropped.");
    return state.epoch;
  }

  private readConfig(): Config {
    try {
      const config = JSON.parse(readFileSync(join(this.options.dir, "config.json"), "utf8"));
      const { blocked, approvalTimeoutSeconds: seconds } = config;
      if (!Array.isArray(blocked) || blocked.some(entry => typeof entry !== "string") || !(seconds >= 1 && seconds <= 600)) throw new Error();
      return { blocked, approvalTimeoutSeconds: seconds };
    } catch { throw new Refusal("Open Computer Use Guard's config.json is missing or invalid, so it refused the action."); }
  }

  private startOverlay() {
    const child = new JsonChild(this.options.overlay, message => {
      if (message.event === "stopped") {
        // Applied here too, so a stop holds even if state.json could not be written.
        this.stoppedAt = Date.now();
        this.allowed.clear();
        for (const call of this.calls.values()) call.abort(STOPPED);
      }
      else if (message.id != null) this.settle(this.overlayWaiting, message.id, message);
    }, () => { if (this.overlay === child) this.failAll(this.overlayWaiting, "The on-screen indicator is not running, so the action was refused."); });
    this.overlay = child;
  }

  private request(peer: JsonChild, waiting: Map<number, Waiter>, id: number, message: Json, timeout?: number): Promise<Json> {
    return new Promise((resolve, reject) => {
      const timer = timeout ? setTimeout(() => { waiting.delete(id); reject(new Refusal("The on-screen indicator did not respond, so the action was refused.")); }, timeout) : undefined;
      waiting.set(id, { resolve, reject, timer });
      try { peer.send(message); } catch (error) { waiting.delete(id); clearTimeout(timer); reject(error); }
    });
  }

  private ask(method: string, params: any, call?: Call) {
    const id = this.nextId++;
    if (call) call.childId = id;
    return this.request(this.ocu, this.ocuWaiting, id, { jsonrpc: "2.0", id, method, ...(params === undefined ? {} : { params }) });
  }

  private async askOverlay(cmd: string, fields: Json, timeout: number): Promise<Json> {
    const id = this.nextId++;
    const reply = await this.request(this.overlay!, this.overlayWaiting, id, { ...fields, id, cmd }, timeout);
    if (reply.ok !== true) throw new Refusal(`The on-screen indicator reported a problem, so the action was refused: ${reply.error ?? "unknown"}`);
    return reply;
  }

  private settle(waiting: Map<number, Waiter>, id: number, message: Json) {
    const waiter = waiting.get(id);
    if (!waiter) return;
    waiting.delete(id);
    clearTimeout(waiter.timer);
    waiter.resolve(message);
  }

  private failAll(waiting: Map<number, Waiter>, reason: string) {
    for (const waiter of waiting.values()) { clearTimeout(waiter.timer); waiter.reject(new Refusal(reason)); }
    waiting.clear();
  }

  // Records what happened, never typed text, keys or window contents.
  private log(entry: Json) {
    const file = join(this.options.stateDir, "actions.log");
    try {
      try { if (statSync(file).size > 1_000_000) renameSync(file, `${file}.old`); } catch { /* first entry */ }
      mkdirSync(this.options.stateDir, { recursive: true });
      appendFileSync(file, JSON.stringify({ time: new Date().toISOString(), session: process.pid, ...entry }) + "\n");
    } catch { /* logging must not affect decisions */ }
  }
}
