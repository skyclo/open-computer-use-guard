// Pretends to be OCU. Records every tool call to argv[2]; app behaviour is keyed by name.
import { appendFileSync } from "node:fs";
import { createInterface } from "node:readline";
const windows = { notepad: [10], "10": [10], "some title": [10], discord: [20], shifty: [10], modal: [10, 20], minimized: [] };
const send = (id, result) => console.log(JSON.stringify({ jsonrpc: "2.0", id, result }));
const text = (value, isError = false) => ({ content: [{ type: "text", text: value }], isError });
createInterface({ input: process.stdin }).on("line", line => {
  const { id, method, params } = JSON.parse(line);
  if (id == null) return;
  if (method === "initialize") return send(id, { instructions: "x", launch: process.env.OPEN_COMPUTER_USE_WINDOWS_ALLOW_APP_LAUNCH ?? null });
  if (method === "tools/list") return send(id, { tools: [{ name: "click" }, { name: "list_apps" }, { name: "run_anything" }] });
  const { name, arguments: args } = params;
  appendFileSync(process.argv[2], JSON.stringify([name, args.app ?? null]) + "\n");
  if (name === "list_apps") return send(id, text("notepad -- notepad [running, pid=10, window=Secret diary]\ndiscord -- discord [running, pid=20, window=DM with Sam]"));
  if (name === "list_windows") {
    const pids = windows[args.app];
    return send(id, pids ? text(JSON.stringify({ windows: pids.map(pid => ({ pid, title: "t" })) })) : text(`appNotFound("${args.app}")`, true));
  }
  const pid = args.app === "10" ? 10 : args.app === "shifty" ? 20 : windows[args.app]?.[0];
  const reply = () => send(id, text(`App=x (pid ${args.window_id ?? pid})\nSECRET CONTENT`));
  args.text === "slow" ? setTimeout(reply, 400) : reply();
}).on("close", () => process.exit(0));
