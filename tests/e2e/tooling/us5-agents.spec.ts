import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { repositoryRoot } from "../support/commands.ts";

// The commands that the instructions name, the tools that each AI agent may use, and that the
// tools' configuration holds no secret. The tests read the structure of these files, such as tables
// and front matter, so that their wording can change.

// The YAML parser that the API client's generator already brings. It has no types of its own.
const yaml = createRequire(import.meta.url)("js-yaml") as { load(text: string): unknown };

const instructions = "CLAUDE.md";
const exists = (path: string) => existsSync(join(repositoryRoot, path));

function read(path: string): string {
  expect(exists(path), `${path} exists`).toBe(true);
  return readFileSync(join(repositoryRoot, path), "utf8").replaceAll("\r\n", "\n");
}

/** The text between backticks, outside code blocks, whose fences would shift every pair. */
const codeSpans = (text: string) =>
  [...text.replace(/^\s*```[\s\S]*?^\s*```/gm, "").matchAll(/`([^`\n]+)`/g)].map(
    (match) => match[1],
  );

const programs = /^(vp|node|bash|pnpm|npm|npx|dotnet|git|docker)\s/;

/**
 * The commands of the table whose first columns are "Task" and "Command". A row may give its later
 * commands without `vp run`, as in "`vp run verify:web`, `verify:api`".
 */
function commandTable(path: string): string[] {
  const lines = read(path).split("\n");
  const header = lines.findIndex((line) => /^\|\s*Task\s*\|\s*Command\s*\|/.test(line));
  expect(header, `a table with the columns "Task" and "Command" in ${path}`).not.toBe(-1);

  const commands: string[] = [];
  // The line after the header only draws the table.
  for (let index = header + 2; lines[index]?.startsWith("|"); index++) {
    const [, , cell = ""] = lines[index].split(/(?<!\\)\|/).map((part) => part.trim());
    let script = false;
    for (const span of codeSpans(cell)) {
      const command = span.trim().split(/\s+/).join(" ");
      if (programs.test(command)) {
        script ||= command.startsWith("vp run ");
        commands.push(command);
      } else commands.push(script ? `vp run ${command}` : command);
    }
  }
  return commands;
}

const scripts: Record<string, string> = JSON.parse(
  readFileSync(join(repositoryRoot, "package.json"), "utf8"),
).scripts;

/** Commands of Vite+ that need no entry in package.json. */
const builtIn = ["check", "fmt", "lint", "test", "install", "build", "dev", "run"];

/** The files that a command line runs with Node or Bash. */
const scriptFiles = (command: string) =>
  [...command.matchAll(/(?:^|&&|;)\s*(?:node|bash)\s+(?:-\S+\s+)*([^\s;&|<>]+)/g)].map(
    (match) => match[1],
  );

/** Why a command cannot work, or nothing. */
function missing(command: string): string[] {
  const [program, first, second] = command.split(" ");
  if (program === "vp" && first === "run") {
    if (!scripts[second]) return [`package.json has no script "${second}"`];
    return scriptFiles(scripts[second])
      .filter((file) => !exists(file))
      .map((file) => `the script "${second}" runs ${file}, which does not exist`);
  }
  if (program === "vp") {
    return builtIn.includes(first) ? [] : [`Vite+ has no command "${first}"`];
  }
  const files = scriptFiles(command);
  if (files.length === 0) return ["this test cannot tell whether it exists"];
  return files.filter((file) => !exists(file)).map((file) => `${file} does not exist`);
}

test("US5-AS1 every command in the table of CLAUDE.md exists", () => {
  const commands = commandTable(instructions);
  expect(commands.length, `commands in the table of ${instructions}`).toBeGreaterThan(0);

  const problems = commands.flatMap((command) =>
    missing(command).map((problem) => `${command}: ${problem}`),
  );
  expect(problems).toEqual([]);
});

const agentNames = () =>
  readdirSync(join(repositoryRoot, ".claude/agents"))
    .filter((file) => file.endsWith(".md"))
    .map((file) => file.slice(0, -".md".length));

/** The tools in an agent's front matter: a YAML list, or one line with commas. */
function toolsOf(name: string): string[] {
  const path = `.claude/agents/${name}.md`;
  const [, header] = read(path).match(/^---\n([\s\S]*?)\n---\n/) ?? [];
  expect(header, `front matter of ${path}`).toBeDefined();
  const { tools = "" } = yaml.load(header) as { tools?: unknown };
  return (Array.isArray(tools) ? tools : String(tools).split(","))
    .map((tool) => String(tool).trim())
    .filter(Boolean);
}

// The list that was approved for each agent. The reviewer has no tool that edits files.
const developerTools = [
  "Read",
  "Edit",
  "Write",
  "Bash",
  "TaskStop",
  "WebSearch",
  "WebFetch",
  "Skill",
  "ToolSearch",
  "mcp__chrome-devtools__*",
];
const approvedTools: Record<string, string[]> = {
  developer: developerTools,
  designer: [...developerTools, "mcp__penpot__*"],
  qa: [...developerTools, "mcp__penpot__*"],
  "code-reviewer": ["Read", "Grep", "Glob", "Bash"],
};

test("US5-AS2 FR-019 each agent has a list of only the tools it needs", () => {
  const names = agentNames();
  // An agent that is gone would not be checked at all.
  expect(names, "agents").toEqual(expect.arrayContaining(Object.keys(approvedTools)));

  const problems = names.flatMap((name) => {
    const given = toolsOf(name);
    // Without a list, an agent gets every tool.
    if (given.length === 0) return [`${name}: has no list of tools`];
    const approved = approvedTools[name] ?? [];
    return [
      ...given.filter((tool) => !approved.includes(tool)).map((tool) => `${name}: has ${tool}`),
      ...approved.filter((tool) => !given.includes(tool)).map((tool) => `${name}: lacks ${tool}`),
    ];
  });
  expect(problems, "differences from the approved lists of tools").toEqual([]);
});

interface Server {
  command?: string;
  args?: string[];
  url?: string;
  env?: Record<string, string>;
  headers?: Record<string, string>;
}

test("US5-AS3 FR-020 .mcp.json holds no secret", () => {
  const text = read(".mcp.json");
  let servers: Record<string, Server>;
  try {
    servers = (JSON.parse(text) as { mcpServers: Record<string, Server> }).mcpServers;
  } catch {
    // The parser's own message quotes the file, which may hold a secret.
    throw new Error(".mcp.json is not valid JSON");
  }
  expect(Object.keys(servers).length, "servers in .mcp.json").toBeGreaterThan(0);

  // Places where a secret could be written. Never the values, which a failure would print.
  const problems = Object.entries(servers).flatMap(([name, { args = [], url, env, headers }]) => {
    const values = Object.entries({ ...env, ...headers });
    const address = url ? new URL(url) : undefined;
    return [
      ...values
        .filter(([, value]) => !/^(Bearer |Basic |Token )?\$\{\w+\}$/.test(value))
        .map(([key]) => `${name}: ${key} is not read from the environment`),
      ...(args.some((one) => /token|secret|passw|api[-_]?key|bearer/i.test(one))
        ? [`${name}: an argument looks like a secret`]
        : []),
      ...(address && (address.username || address.password || address.search)
        ? [`${name}: the address has a login or a query`]
        : []),
    ];
  });
  expect(problems).toEqual([]);
});
