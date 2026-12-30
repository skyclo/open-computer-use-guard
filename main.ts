import { execFileSync } from "node:child_process";
import { existsSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { Guard } from "./guard.ts";
import { stateDir } from "./state-dir.ts";

const dir = import.meta.dirname;
if (process.platform !== "win32") {
  console.error("Open Computer Use Guard: the Linux overlay has not been built yet.");
  process.exit(1);
}
// Some clients start servers with only a few environment variables, so APPDATA may be missing.
let launcher = join(process.env.APPDATA || join(homedir(), "AppData", "Roaming"), "npm", "node_modules", "open-computer-use", "bin", "open-computer-use");
if (!existsSync(launcher)) {
  launcher = join(execFileSync("npm root -g", { shell: true, encoding: "utf8" }).trim(), "open-computer-use", "bin", "open-computer-use");
}
const guard = new Guard({
  dir,
  stateDir,
  ocu: { command: process.execPath, args: [launcher, "mcp"] },
  overlay: { command: join(dir, "overlay", "OpenComputerUseOverlay.exe"), args: [stateDir] },
  send: message => process.stdout.write(JSON.stringify(message) + "\n"),
  onOcuExit: () => setTimeout(() => process.exit(1), 200),
});
createInterface({ input: process.stdin }).on("line", line => guard.receive(line)).on("close", () => {
  guard.close();
  setTimeout(() => process.exit(0), 1500).unref();
});
