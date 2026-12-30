import assert from "node:assert/strict";
import { test } from "node:test";
import { isOcu, parseJsonc, removeFromOpencode, withCodexTimeout } from "../link.ts";

test("recognises direct links under any name, and leaves others alone", () => {
  assert.ok(isOcu("desktop", { command: ["open-computer-use", "mcp"] }));
  assert.ok(isOcu("desktop", { command: "node", args: ["C:\\npm\\node_modules\\open-computer-use\\bin\\open-computer-use", "mcp"] }));
  assert.ok(isOcu("open_computer_use", { command: "node", args: ["D:\\old\\main.ts"] }));
  assert.ok(!isOcu("blender", { command: "python", args: ["blender.py"] }));
  assert.ok(!isOcu("remote", { url: "https://example.com" }));
});

test("removes old and new OpenCode entries and keeps comments and other servers", () => {
  const text = `{
  // my note, with "mcp": { inside
  "url": "https://example.com/a//b", /* { */
  "mcp": {
    "open-computer-use": {
      "type": "local",
      "command": ["open-computer-use", "mcp"],
    },
    "other": { "type": "local", "command": ["x"] },
    "servers": {
      "keep": { "command": ["y"] },
      "desktop": { "command": ["ocu", "open-computer-use"] }
    }
  },
}
`;
  const { text: after, removed } = removeFromOpencode(text);
  assert.deepEqual(removed.sort(), ["desktop", "open-computer-use"]);
  assert.deepEqual(parseJsonc(after).value.mcp, { other: { type: "local", command: ["x"] }, servers: { keep: { command: ["y"] } } });
  assert.ok(after.includes("// my note") && after.includes("/* { */"));
  assert.deepEqual(removeFromOpencode(after), { text: after, removed: [] });
});

test("handles one-line and Windows line-ending configs, and refuses broken ones", () => {
  assert.equal(removeFromOpencode('{"mcp":{"open_computer_use":{"command":["a"]},"b":{}}}').text, '{"mcp":{"b":{}}}');
  assert.equal(removeFromOpencode('{\r\n  "mcp": {\r\n    "open_computer_use": {}\r\n  }\r\n}\r\n').text, '{\r\n  "mcp": {\r\n  }\r\n}\r\n');
  assert.equal(removeFromOpencode("{}").text, "{}");
  assert.throws(() => removeFromOpencode('{"mcp": {'));
});

test("Codex waits longer than the approval popup, set once and only for the guard", () => {
  const toml = '[mcp_servers.a]\ncommand = "a"\n\n[mcp_servers.open_computer_use]\ncommand = "node"\n\n[mcp_servers.open_computer_use.env]\nA = "1"\n';
  const after = withCodexTimeout(toml);
  assert.equal(after, toml.replace("open_computer_use]\n", "open_computer_use]\ntool_timeout_sec = 120\n"));
  assert.equal(withCodexTimeout(after), after);
});
