// Full chain with real OCU, limited to a Notepad window this script opens. Needs a person to answer popups and press Esc.
import { spawn } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { stateDir } from "./state-dir.ts";

const sleep = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));
const notepad = spawn("notepad.exe", { stdio: "ignore" });
await sleep(1500);
const app = String(notepad.pid);
const guard = spawn(process.execPath, [join(import.meta.dirname, "main.ts")], {
  stdio: ["pipe", "pipe", "inherit"], env: { ...process.env, OPEN_COMPUTER_USE_ALLOW_GLOBAL_POINTER_FALLBACKS: "1" },
});
const waiting = new Map<number, (message: any) => void>();
createInterface({ input: guard.stdout }).on("line", line => { const m = JSON.parse(line); waiting.get(m.id)?.(m); });
let id = 0;
const request = (method: string, params: any) => new Promise<any>(resolve => {
  waiting.set(++id, resolve);
  guard.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n");
});
const call = async (name: string, args: object) => {
  const start = Date.now();
  const { result, error } = await request("tools/call", { name, arguments: args });
  const text: string = result?.content?.find((c: any) => c.type === "text")?.text ?? JSON.stringify(error);
  return { failed: !!error || !!result?.isError, text, image: !!result?.content?.some((c: any) => c.type === "image"), ms: Date.now() - start };
};
let failures = 0;
const check = (name: string, ok: boolean, r: any) => {
  if (!ok) failures++;
  console.log(`${ok ? "PASS" : "FAIL"} ${name} (${r.ms} ms)${ok ? "" : "\n  " + r.text.slice(0, 500)}`);
};
try {
  await request("initialize", { protocolVersion: "2025-03-26", capabilities: {}, clientInfo: { name: "claude-code", version: "1" } });
  guard.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n');
  let r = await call("get_app_state", { app });
  if (process.argv.includes("deny")) {
    check("denied: no content or screenshot came back", r.failed && !r.image && /did not allow/.test(r.text) && !/no answer/.test(r.text), r);
    r = await call("type_text", { app, text: "must not appear" });
    check("asking again is refused without a popup", r.failed && r.ms < 1500 && /denied access/.test(r.text), r);
  } else {
  check("approve and read Notepad", !r.failed && r.image, r);
  if (!r.failed && process.argv.includes("window")) {
    // Only reads, so a person can move, cover, minimize, maximize and close the outlined window meanwhile.
    console.log("notepad pid", app);
    const end = Date.now() + 90_000;
    while (notepad.exitCode === null && Date.now() < end && !/pressed Stop/.test(r.text)) { r = await call("get_app_state", { app }); await sleep(500); }
    console.log(notepad.exitCode !== null ? "Notepad was closed" : /pressed Stop/.test(r.text) ? "Esc pressed" : "time ran out");
    await sleep(1500);
  } else if (!r.failed) {
    // OCU types only into the control with keyboard focus, so click the text area first.
    r = await call("click", { app, x: 300, y: 300, click_method: "global" });
    check("real mouse click through the overlay", !r.failed, r);
    r = await call("type_text", { app, text: "first line" });
    check("type", !r.failed && r.text.includes("first line"), r);
    r = await call("press_key", { app, key: "ctrl+a", key_method: "global" });
    check("Ctrl+A accepted", !r.failed, r);
    r = await call("type_text", { app, text: "replaced" });
    check("Ctrl+A really selected the text", !r.failed && r.text.includes("replaced") && !r.text.includes("first line"), r);
    if (!process.argv.includes("esc")) {
    r = await call("press_key", { app, key: "super+r", key_method: "global" });
    check("Win+R refused", r.failed && /system-wide/.test(r.text), r);
    r = await call("list_apps", {});
    check("other window titles hidden", !r.failed && r.text.includes("title hidden"), r);
    r = await call("get_app_state", { app: "explorer" });
    const log = readFileSync(join(stateDir, "actions.log"), "utf8").trim().split("\n").map(line => JSON.parse(line));
    const decision = log.findLast(entry => entry.decision && /explorer/i.test(entry.app))?.decision;
    console.log("answer recorded for File Explorer:", decision);
    check("denied app stays closed", decision === "deny" && r.failed && !r.image && /did not allow/.test(r.text), r);
    }
    console.log("waiting for Esc");
    let reads = 0;
    const end = Date.now() + 30_000;
    do { r = await call("get_app_state", { app }); reads++; if (!r.failed) await sleep(700); } while (!r.failed && Date.now() < end);
    check(`Esc stopped it after ${reads} reads`, /pressed Stop/.test(r.text), r);
    r = await call("type_text", { app, text: "must not appear" });
    check("later action refused", r.failed && /pressed Stop/.test(r.text), r);
    console.log("quiet period, then one more popup");
    await sleep(10_500);
    r = await call("get_app_state", { app });
    check("asks again after the quiet period", r.ms > 700 && !/pressed Stop/.test(r.text), r);
  }
  }
} finally {
  guard.stdin.end();
  notepad.kill(); // only the window opened above
  await sleep(2000);
  console.log(failures ? `${failures} FAILED` : "ALL PASSED");
  process.exit(failures ? 1 : 0);
}
