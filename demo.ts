// Shows the real overlay without Open Computer Use. Nothing on the computer is controlled.
import { spawn } from "node:child_process";
import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";

const state = mkdtempSync(join(tmpdir(), "guard-demo-"));
const overlay = spawn(join(import.meta.dirname, "overlay", "OpenComputerUseOverlay.exe"), [state], { stdio: ["pipe", "pipe", "inherit"] });
const waiting = new Map<number, (message: any) => void>();
let id = 0, stopped = false;
createInterface({ input: overlay.stdout }).on("line", line => {
  const message = JSON.parse(line);
  if (message.event === "stopped") { stopped = true; console.log("Esc or Stop received"); }
  else waiting.get(message.id)?.(message);
});
const ask = (cmd: string, fields = {}) => new Promise<any>(resolve => {
  waiting.set(++id, resolve);
  overlay.stdin.write(JSON.stringify({ ...fields, id, cmd }) + "\n");
});
const { apps: [app] } = await ask("identify", { pids: [process.pid] });
console.log("identified:", app.path);
const { decision } = await ask("ask", { agent: "", app: "Demo App", path: app.path, action: "This is only a demo", seconds: 60 });
console.log("popup answer:", decision);
console.log("border:", JSON.stringify(await ask("begin", { agent: "", app: "Demo App" })));
for (let i = 0; i < 300 && !stopped; i++) await new Promise(resolve => setTimeout(resolve, 100));
if (!stopped) console.log("Esc was not pressed within 30 seconds");
else console.log("after stop, a new action is:", JSON.stringify(await ask("begin", { agent: "", app: "Demo App" })));
await new Promise(resolve => setTimeout(resolve, 5000));
overlay.stdin.end();
