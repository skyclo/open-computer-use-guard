#!/usr/bin/env node
// The open-computer-use-guard command.
import { execFileSync } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { home, packaged } from "./state-dir.ts";

const here = import.meta.dirname, [command, ...rest] = process.argv.slice(2);
const help = `Usage: open-computer-use-guard <command>

  setup [codex] [claude] [opencode]    build the overlay and link these clients, or every one you have
  remove [codex] [claude] [opencode]   unlink these clients, or all of them
  check                                test that the guard starts
  mcp                                  run the MCP server; clients do this themselves`;

if (command === "mcp") await import("./main.ts");
else if (command === "setup" || command === "remove" || command === "check") {
  const { link } = await import("./link.ts");
  try {
    if (command === "setup") {
      if (process.platform !== "win32") throw new Error("only Windows is supported so far.");
      mkdirSync(join(home, "overlay"), { recursive: true });
      if (!existsSync(join(home, "config.json"))) copyFileSync(join(here, "config.json"), join(home, "config.json"));
      execFileSync("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", join(here, "build.ps1"), "-Out", join(home, "overlay", "OpenComputerUseOverlay.exe")], { stdio: "inherit" });
      console.log("Overlay built.");
    }
    // From source, a bare "setup" links nothing, so that working on the guard does not change anyone's real clients.
    const onlyCheck = command === "check" || (command === "setup" && !packaged && !rest.length);
    await link([...(command === "remove" ? ["--remove"] : onlyCheck ? ["--check"] : []), ...rest]);
    if (command === "setup") console.log(`\nFor T3 Code or another MCP client, add this command:\n"${process.execPath}" "${join(here, packaged ? "main.js" : "main.ts")}"`);
  } catch (error: any) { console.error(`Failed: ${error.message}`); process.exitCode = 1; }
} else if (command === "--version" || command === "-v") console.log(JSON.parse(readFileSync(join(here, "package.json"), "utf8")).version);
else { console.log(help); if (command && command !== "--help" && command !== "-h") process.exitCode = 1; }
