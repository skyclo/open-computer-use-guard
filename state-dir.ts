// Where files that belong to the person live: outside the program folder, because npm replaces that on every update.
import { homedir } from "node:os";
import { join } from "node:path";

/** Off switch and action log: per user, the same for every session. */
export const stateDir = join(process.env.LOCALAPPDATA || join(homedir(), "AppData", "Local"), "OpenComputerUseGuard");
/** True for the npm package, false when run from source. */
export const packaged = import.meta.filename.endsWith(".js");
/** Block list and built overlay. From source these stay in the source folder, away from an installed copy. */
export const home = packaged ? stateDir : import.meta.dirname;
