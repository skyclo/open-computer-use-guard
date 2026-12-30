// Where the off switch and action log live: per user, outside the program folder, the same for every session.
import { homedir } from "node:os";
import { join } from "node:path";

export const stateDir = join(process.env.LOCALAPPDATA || join(homedir(), "AppData", "Local"), "OpenComputerUseGuard");
