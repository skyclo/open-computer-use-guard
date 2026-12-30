// Pretends to be the overlay. argv[2]: state dir, argv[3]: JSON behaviour.
import { appendFileSync, existsSync, writeFileSync } from "node:fs";
import { createInterface } from "node:readline";
const [, , dir, raw] = process.argv;
const mode = JSON.parse(raw);
const apps = { 10: { pid: 10, path: "C:\\Windows\\notepad.exe", name: "Notepad" }, 20: { pid: 20, path: "C:\\Apps\\discord.exe", name: "Discord" } };
const state = `${dir}/state.json`;
if (!existsSync(state) && !mode.noState) writeFileSync(state, '{"off":false,"stoppedAt":0,"epoch":0}');
const send = message => console.log(JSON.stringify(message));
const decisions = [...(mode.decisions ?? [])];
createInterface({ input: process.stdin }).on("line", line => {
  const { id, cmd, ...rest } = JSON.parse(line);
  if (cmd !== "ping" && cmd !== "identify") appendFileSync(`${dir}/overlay.log`, `${cmd} ${rest.app ?? ""}\n`);
  if (cmd === "identify") return send({ id, ok: true, apps: rest.pids.map(pid => apps[pid] ?? { pid }) });
  if (cmd === "ask") { const decision = decisions.shift(); return decision && send({ id, ok: true, decision }); }
  if (cmd === "begin") {
    if (mode.begin === "crash") process.exit(1);
    if (mode.begin === "hang") return;
    if (mode.begin === "error") return send({ id, ok: false, error: "not visible" });
    if (mode.begin === "esc") setTimeout(() => { writeFileSync(state, JSON.stringify({ off: false, stoppedAt: Date.now(), epoch: 1 })); send({ event: "stopped" }); }, 100);
  }
  send({ id, ok: true });
}).on("close", () => process.exit(0));
