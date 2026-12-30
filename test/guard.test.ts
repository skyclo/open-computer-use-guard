import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { isAbsolute, join, relative } from "node:path";
import { test, type TestContext } from "node:test";
import { agentName, describe, Guard, isSystemShortcut, pickWindow } from "../guard.ts";
import { stateDir } from "../state-dir.ts";

function setup(t: TestContext, mode: object, blocked: string[] = [], seconds = 1) {
  const dir = mkdtempSync(join(tmpdir(), "guard-"));
  const stateDir = join(dir, "state");
  mkdirSync(stateDir);
  writeFileSync(join(dir, "config.json"), JSON.stringify({ blocked, approvalTimeoutSeconds: seconds }));
  const calls = join(dir, "calls.log");
  const waiting = new Map<number, (message: any) => void>();
  const here = import.meta.dirname;
  const guard = new Guard({
    dir, stateDir,
    ocu: { command: process.execPath, args: [join(here, "fake-ocu.mjs"), calls], env: { ...process.env, OPEN_COMPUTER_USE_WINDOWS_ALLOW_APP_LAUNCH: "1" } },
    overlay: { command: process.execPath, args: [join(here, "fake-overlay.mjs"), stateDir, JSON.stringify(mode)] },
    send: message => waiting.get(message.id)?.(message),
  });
  t.after(() => guard.close());
  let id = 0;
  const request = (method: string, params: any = {}) => new Promise<any>(resolve => {
    waiting.set(++id, resolve);
    guard.receive(JSON.stringify({ jsonrpc: "2.0", id, method, params }));
  });
  const lines = (file: string) => existsSync(file) ? readFileSync(file, "utf8").trim().split("\n") : [];
  return {
    dir, guard, request,
    call: async (name: string, args: object = {}) => {
      const { result } = await request("tools/call", { name, arguments: args });
      return { error: !!result.isError, text: result.content[0].text as string };
    },
    // What reached OCU, apart from the guard's own lookups.
    acted: () => lines(calls).map(line => JSON.parse(line)).filter(([name]) => name !== "list_windows"),
    overlay: () => lines(join(dir, "state", "overlay.log")),
  };
}

test("shows the overlay before acting and asks once per session", async t => {
  const g = setup(t, { decisions: ["session"] });
  assert.equal((await g.call("get_app_state", { app: "notepad" })).error, false);
  assert.equal((await g.call("click", { app: "notepad" })).error, false);
  assert.deepEqual(g.acted(), [["get_app_state", "notepad"], ["click", "notepad"]]);
  assert.deepEqual(g.overlay().slice(0, 2), ["ask Notepad", "begin Notepad"]);
  assert.equal(g.overlay().filter(line => line.startsWith("ask")).length, 1);
});

test("'once' covers one action only", async t => {
  const g = setup(t, { decisions: ["once", "deny"] });
  assert.equal((await g.call("click", { app: "notepad" })).error, false);
  assert.equal((await g.call("click", { app: "notepad" })).error, true);
  assert.equal(g.acted().length, 1);
});

test("deny sticks, and nothing reaches OCU", async t => {
  const g = setup(t, { decisions: ["deny", "session"] });
  assert.equal((await g.call("get_app_state", { app: "discord" })).error, true);
  assert.match((await g.call("get_app_state", { app: "discord" })).text, /denied/);
  assert.deepEqual(g.acted(), []);
});

test("no answer is a refusal", async t => {
  const g = setup(t, { decisions: ["timeout"] });
  assert.match((await g.call("click", { app: "notepad" })).text, /no answer/);
  assert.deepEqual(g.acted(), []);
});

test("blocked apps are refused without asking", async t => {
  const g = setup(t, { decisions: ["session"] }, ["Discord"]);
  assert.match((await g.call("click", { app: "discord" })).text, /block list/);
  assert.deepEqual(g.overlay(), []);
});

for (const begin of ["crash", "hang", "error"]) {
  test(`refuses when the overlay fails: ${begin}`, async t => {
    const g = setup(t, { decisions: ["session"], begin });
    assert.equal((await g.call("click", { app: "notepad" })).error, true);
    assert.deepEqual(g.acted(), []);
  });
}

test("Esc cancels the running action and blocks later ones", async t => {
  const g = setup(t, { decisions: ["session"], begin: "esc" });
  const slow = await g.call("click", { app: "notepad", text: "slow" });
  assert.match(slow.text, /pressed Stop/);
  assert.match((await g.call("click", { app: "notepad" })).text, /pressed Stop/);
  assert.equal(g.acted().length, 1);
  assert.equal(g.overlay().filter(line => line.startsWith("ask")).length, 1, "no new popup right after Esc");
});

test("once the quiet period after Esc is over, the next request asks again", async t => {
  const g = setup(t, { decisions: ["session", "session"] });
  await g.call("click", { app: "notepad" });
  writeFileSync(join(g.dir, "state", "state.json"), JSON.stringify({ off: false, stoppedAt: Date.now() - 10_500, epoch: 5 }));
  await g.call("click", { app: "notepad" });
  assert.equal(g.overlay().filter(line => line.startsWith("ask")).length, 2);
});

test("turned off means refused without a popup, until turned on", async t => {
  const g = setup(t, { decisions: ["session"] });
  await g.call("click", { app: "minimized" }); // waits for the overlay to create the file
  const state = join(g.dir, "state", "state.json");
  writeFileSync(state, '{"off":true,"stoppedAt":0,"epoch":2}');
  assert.match((await g.call("click", { app: "notepad" })).text, /turned computer use off/);
  assert.match((await g.call("list_apps")).text, /turned computer use off/);
  assert.deepEqual([g.overlay(), g.acted()], [[], []]);
  writeFileSync(state, '{"off":false,"stoppedAt":0,"epoch":3}');
  assert.equal((await g.call("click", { app: "notepad" })).error, false);
});

test("approvals reset during an action drop its result", async t => {
  const g = setup(t, { decisions: ["session"] });
  const slow = g.call("click", { app: "notepad", text: "slow" });
  while (!g.acted().length) await new Promise(resolve => setTimeout(resolve, 20));
  writeFileSync(join(g.dir, "state", "state.json"), '{"off":false,"stoppedAt":0,"epoch":9}');
  assert.match((await slow).text, /approvals were reset/);
});

test("unreadable state or config refuses", async t => {
  const g = setup(t, { decisions: ["session"], noState: true });
  assert.match((await g.call("click", { app: "notepad" })).text, /stop state/);
  writeFileSync(join(g.dir, "config.json"), "{oops");
  assert.match((await g.call("click", { app: "notepad" })).text, /config\.json/);
  assert.deepEqual(g.acted(), []);
});

test("title matches are pinned to the process ID", async t => {
  const g = setup(t, { decisions: ["session"] });
  await g.call("click", { app: "some title" });
  assert.deepEqual(g.acted(), [["click", "10"]]);
});

test("content from an unapproved process is withheld", async t => {
  const g = setup(t, { decisions: ["session"] });
  await g.call("click", { app: "notepad" });
  const result = await g.call("get_app_state", { app: "notepad", window_id: 20 });
  assert.equal(result.error, true);
  assert.doesNotMatch(result.text, /SECRET/);
});

test("a dialog from a second program needs its own approval", async t => {
  const g = setup(t, { decisions: ["session", "deny"] });
  assert.match((await g.call("click", { app: "modal" })).text, /Discord/);
  assert.deepEqual(g.acted(), []);
});

test("window titles stay hidden until approved", async t => {
  const g = setup(t, { decisions: ["session"] });
  await g.call("click", { app: "notepad" });
  const { text } = await g.call("list_apps");
  assert.match(text, /Secret diary/);
  assert.doesNotMatch(text, /Sam/);
});

test("unknown tools, methods, app launching and system shortcuts are refused", async t => {
  const g = setup(t, { decisions: ["session"] });
  assert.equal((await g.call("run_anything", { app: "notepad" })).error, true);
  assert.equal((await g.call("constructor", { app: "notepad" })).error, true);
  assert.match((await g.call("press_key", { app: "notepad", key: "super+r" })).text, /system-wide/);
  assert.ok((await g.request("resources/list")).error);
  assert.deepEqual((await g.request("tools/list")).result.tools.map((tool: any) => tool.name), ["click", "list_apps"]);
  assert.equal((await g.request("initialize")).result.launch, null);
  assert.deepEqual(g.acted(), []);
  for (const key of ["Super_L", "alt+Tab", "ctrl+shift+Escape", "win+d"]) assert.ok(isSystemShortcut(key), key);
  for (const key of ["ctrl+a", "Escape", "Tab", "alt+F4"]) assert.ok(!isSystemShortcut(key), key);
});

test("minimized and missing apps are refused", async t => {
  const g = setup(t, {});
  assert.match((await g.call("click", { app: "minimized" })).text, /no visible window/);
  assert.match((await g.call("click", { app: "nope" })).text, /appNotFound/);
});

test("a cancelled request closes the popup and never acts", async t => {
  const g = setup(t, {}, [], 5);
  void g.call("click", { app: "notepad" });
  await new Promise(resolve => setTimeout(resolve, 700));
  g.guard.receive(JSON.stringify({ jsonrpc: "2.0", method: "notifications/cancelled", params: { requestId: 1 } }));
  await new Promise(resolve => setTimeout(resolve, 200));
  assert.deepEqual(g.overlay().map(line => line.trim()), ["ask Notepad", "dismiss"]);
  assert.deepEqual(g.acted(), []);
});

test("names the agent from its introduction, and describes the real call", () => {
  assert.equal(agentName({ name: "claude-code" }), "Claude");
  assert.equal(agentName({ name: "codex-mcp-client" }), "Codex");
  assert.equal(agentName({ name: "my-agent", title: "My <Agent>\n" }), "My Agent");
  for (const unnamed of [undefined, {}, { name: "t3-code" }]) assert.equal(agentName(unnamed), "");
  assert.match(describe("get_app_state", {}), /read the window and take a screenshot/);
  assert.doesNotMatch(describe("get_app_state", { include_screenshot: false }), /screenshot/);
  assert.match(describe("press_key", { key: "ctrl+a" }), /press ctrl\+a/);
  assert.match(describe("click", {}), /click/);
});

test("outlines the window OCU will act on", () => {
  const main = { window_id: 1, kind: "window", enabled: true, title: "Main" };
  const second = { window_id: 2, kind: "window", enabled: true, title: "Second" };
  const dialog = { window_id: 3, kind: "owned", enabled: true, title: "Save" };
  const taskbar = { window_id: 4, kind: "taskbar", enabled: true, title: "Taskbar" };
  const menu = { window_id: 5, kind: "popup", enabled: true, title: "" };
  assert.equal(pickWindow([menu, main, second], "x"), 1);
  assert.equal(pickWindow([main, second], "x", 2), 2);
  assert.equal(pickWindow([dialog, { ...main, enabled: false }], "x"), 3);
  assert.equal(pickWindow([taskbar, main], "taskbar"), 4);
  assert.equal(pickWindow([taskbar, main], "explorer"), 1);
  assert.equal(pickWindow([], "x"), 0);
});

test("state is kept outside the program folder", () => {
  const path = relative(join(import.meta.dirname, ".."), stateDir);
  assert.ok(isAbsolute(stateDir) && (isAbsolute(path) || path.startsWith("..")), stateDir);
});
