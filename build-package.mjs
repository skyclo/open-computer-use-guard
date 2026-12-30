// Writes the npm package to dist/. Node does not run TypeScript inside node_modules, so the types are removed here.
import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import { join } from "node:path";

const root = import.meta.dirname, out = join(root, "dist");
rmSync(out, { recursive: true, force: true });
mkdirSync(out);
for (const name of ["cli", "guard", "link", "main", "state-dir"]) {
  const code = stripTypeScriptTypes(readFileSync(join(root, `${name}.ts`), "utf8"));
  writeFileSync(join(out, `${name}.js`), code.replace(/((?:from|import\() ?"\.\/[\w-]+)\.ts"/g, '$1.js"'));
}
for (const name of ["package.json", "README.md", "LICENSE", "config.json", "build.ps1", "overlay/Overlay.cs", "skill/SKILL.md"]) cpSync(join(root, name), join(out, name));
