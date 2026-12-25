import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { repositoryRoot } from "../support/commands.ts";

// What AI agents read before they work: the instructions, the agents, the tools and the tasks. The
// tests read the structure of these files, such as tables, front matter and task lines, so that
// their wording can change.
//
// None of these tests needs the clone, so they use Playwright's own `test`. That also places them
// for `--shard` (see us3-workflow.spec.ts): before the files that use the clone. With these quick
// tests there, the second of the three parts ends inside us3-problems.spec.ts, and the third takes
// the rest of that slow file.

// The YAML parser that the API client's generator already brings. It has no types of its own.
const yaml = createRequire(import.meta.url)("js-yaml") as { load(text: string): unknown };

const instructions = "CLAUDE.md";
const contract = "specs/001-project-setup/contracts/commands.md";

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

/** The files that a text points to, as code or as a link. */
const pointers = (text: string) => [
  ...codeSpans(text),
  ...[...text.matchAll(/\]\(([^)\s]+)\)/g)].map((match) => match[1].replace(/#.*$/, "")),
];

interface Row {
  task: string;
  /** Every command of the row, with its program. */
  commands: string[];
}

const programs = /^(vp|node|bash|pnpm|npm|npx|dotnet|git|docker)\s/;

/**
 * The rows of the table whose first columns are "Task" and "Command". A row may give its later
 * commands without `vp run`, as in "`vp run verify:web`, `verify:api`".
 */
function commandTable(path: string): Row[] {
  const lines = read(path).split("\n");
  const header = lines.findIndex((line) => /^\|\s*Task\s*\|\s*Command\s*\|/.test(line));
  expect(header, `a table with the columns "Task" and "Command" in ${path}`).not.toBe(-1);

  const rows: Row[] = [];
  // The line after the header only draws the table.
  for (let index = header + 2; lines[index]?.startsWith("|"); index++) {
    const [, task = "", cell = ""] = lines[index].split(/(?<!\\)\|/).map((part) => part.trim());
    let script = false;
    const commands = codeSpans(cell).map((span) => {
      const command = span.trim().split(/\s+/).join(" ");
      if (programs.test(command)) {
        script ||= command.startsWith("vp run ");
        return command;
      }
      return script ? `vp run ${command}` : command;
    });
    rows.push({ task, commands });
  }
  return rows;
}

/** A command without the names of its placeholders, so that `<file>` and `<path>` are the same. */
const shape = (command: string) => command.replace(/<[^>]*>/g, "<>");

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

test("US5-AS1 FR-018 CLAUDE.md points to the constitution and the roadmap", () => {
  const found = pointers(read(instructions));

  for (const file of [".specify/memory/constitution.md", "docs/roadmap.md"]) {
    expect(found, `${instructions} points to ${file}`).toContain(file);
    expect(exists(file), `${file} exists`).toBe(true);
  }
});

test("US5-AS1 every command in the table of CLAUDE.md exists", () => {
  const commands = commandTable(instructions).flatMap((row) => row.commands);
  expect(commands.length, `commands in the table of ${instructions}`).toBeGreaterThan(0);

  const problems = commands.flatMap((command) =>
    missing(command).map((problem) => `${command}: ${problem}`),
  );
  expect(problems).toEqual([]);
});

test("US5-AS1 FR-004 the table of CLAUDE.md has a command for every task", () => {
  const rows = commandTable(instructions);
  const needed = commandTable(contract).flatMap((row) => row.commands);
  // Fewer would mean that the contract was read wrongly, and then nothing would be checked.
  expect(needed.length, `commands in ${contract}`).toBeGreaterThan(10);

  const given = new Set(rows.flatMap((row) => row.commands).map(shape));
  expect
    .soft(
      needed.filter((command) => !given.has(shape(command))),
      `commands of ${contract} that the table of ${instructions} does not have`,
    )
    .toEqual([]);
  expect
    .soft(
      rows.filter((row) => row.commands.length === 0).map((row) => row.task),
      `tasks in the table of ${instructions} without a command`,
    )
    .toEqual([]);
});

interface Agent {
  header: { name?: string; tools?: unknown };
  body: string;
}

function agent(name: string): Agent {
  const path = `.claude/agents/${name}.md`;
  const [, header, body] = read(path).match(/^---\n([\s\S]*?)\n---\n([\s\S]*)$/) ?? [];
  expect(header, `front matter of ${path}`).toBeDefined();
  return { header: yaml.load(header) as Agent["header"], body };
}

/** The tools of an agent's list, which may be a YAML list or one line with commas. */
const toolList = (tools: unknown) =>
  (Array.isArray(tools) ? tools : String(tools).split(","))
    .map((tool) => String(tool).trim())
    .filter(Boolean);

// Anything else could change files, itself or through another agent. Bash is needed to run the
// checks; that the reviewer only reads with it is a rule in its text.
const readingTools = ["Read", "Grep", "Glob", "Bash", "WebFetch", "WebSearch", "Skill"];

test("US5-AS2 FR-019 the code reviewer has no tool that edits files", () => {
  const { header } = agent("code-reviewer");
  expect(header.name).toBe("code-reviewer");

  // Without a list, an agent gets every tool.
  expect(header.tools, "the list of the reviewer's tools").toBeTruthy();
  const tools = toolList(header.tools);
  expect(tools.length, "tools of the reviewer").toBeGreaterThan(0);
  expect(
    tools.filter((tool) => !readingTools.includes(tool.replace(/\(.*$/, ""))),
    "tools that may change files",
  ).toEqual([]);
});

// The list that was approved for each agent.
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
  const names = readdirSync(join(repositoryRoot, ".claude/agents"))
    .filter((file) => file.endsWith(".md"))
    .map((file) => file.slice(0, -".md".length));
  // An agent that is gone would not be checked at all.
  expect(names, "agents").toEqual(expect.arrayContaining(Object.keys(approvedTools)));

  const problems = names.flatMap((name) => {
    const { tools } = agent(name).header;
    // Without a list, an agent gets every tool.
    if (!tools) return [`${name}: has no list of tools`];
    const given = toolList(tools);
    const approved = approvedTools[name] ?? [];
    return [
      ...given.filter((tool) => !approved.includes(tool)).map((tool) => `${name}: has ${tool}`),
      ...approved.filter((tool) => !given.includes(tool)).map((tool) => `${name}: lacks ${tool}`),
    ];
  });
  expect(problems, "differences from the approved lists of tools").toEqual([]);
});

test("US5-AS2 the code reviewer checks against the constitution and the spec", () => {
  const found = pointers(agent("code-reviewer").body);

  expect(found).toContain(".specify/memory/constitution.md");
  expect(found).toContain("spec.md");
});

interface Server {
  type?: string;
  command?: string;
  args?: string[];
  url?: string;
}

function mcpServers(): Record<string, Server> {
  const text = read(".mcp.json");
  let parsed: { mcpServers?: Record<string, Server> };
  try {
    parsed = JSON.parse(text);
  } catch {
    // The parser's own message quotes the file, which may hold a secret.
    throw new Error(".mcp.json is not valid JSON");
  }
  expect(Object.keys(parsed.mcpServers ?? {}).length, "servers in .mcp.json").toBeGreaterThan(0);
  return parsed.mcpServers!;
}

test("US5-AS3 FR-020 the browser and Penpot tools are configured in .mcp.json", () => {
  const servers = mcpServers();
  const browser = servers["chrome-devtools"];
  const design = servers.penpot;

  expect(Boolean(browser?.command), "the server chrome-devtools has a command").toBe(true);
  expect(
    (browser.args ?? []).some((argument) => argument.startsWith("chrome-devtools-mcp")),
    "the server chrome-devtools runs chrome-devtools-mcp",
  ).toBe(true);
  expect(["http", "sse"].includes(design?.type ?? ""), "the server penpot is remote").toBe(true);
  expect((design.url ?? "").startsWith("https://"), "the server penpot has an https address").toBe(
    true,
  );
});

const secretName =
  /token|secret|passw|passphrase|api[-_]?key|^key$|authorization|cookie|credential/i;
/** A value that is read from the environment when the server starts, without a default. */
const reference = /^(?:(?:Bearer|Basic|Token) )?\$\{\w+\}$/i;
const knownSecret =
  /gh[pousr]_\w{20,}|github_pat_\w{20,}|sk-[\w-]{20,}|AKIA[0-9A-Z]{16}|eyJ[\w-]{10,}\.[\w-]{10,}\.|(?:Bearer|Basic) (?!\$\{)[\w.~+/=-]{8,}/i;

/** Whether a text holds an address with a login, or with a secret after the `?`. */
function secretAddress(text: string): boolean {
  return [...text.matchAll(/https?:\/\/[^\s"']+/g)].some(([address]) => {
    const url = URL.parse(address);
    if (!url) return false;
    if (url.username || url.password) return true;
    return [...url.searchParams].some(
      ([name, value]) =>
        value !== "" && !reference.test(value) && (secretName.test(name) || value.length >= 20),
    );
  });
}

/** The places in .mcp.json that hold a secret. Never the values, which a failure would print. */
function secrets(value: unknown, path: string, name = ""): string[] {
  if (typeof value === "string") {
    const [, flag, given] = value.match(/^--?([\w-]+)[=:]\s*(.+)$/) ?? [];
    const found =
      (secretName.test(name) && value !== "" && !reference.test(value)) ||
      (flag !== undefined && secretName.test(flag) && !reference.test(given)) ||
      knownSecret.test(value) ||
      secretAddress(value);
    return found ? [path] : [];
  }
  if (Array.isArray(value)) {
    return value.flatMap((item, index) => {
      // The value of an option may be the next argument.
      const before = String(value[index - 1] ?? "");
      const option = /^--?[\w-]+$/.test(before) ? before.replace(/^-+/, "") : "";
      return secrets(item, `${path}[${index}]`, option);
    });
  }
  if (value && typeof value === "object") {
    return Object.entries(value).flatMap(([key, item]) => secrets(item, `${path}.${key}`, key));
  }
  return [];
}

test("US5-AS3 FR-020 .mcp.json holds no secret", () => {
  expect(secrets(mcpServers(), "mcpServers"), "places in .mcp.json with a secret").toEqual([]);
});

test("US5-AS3 GitHub is reached through gh, with each person's own login", () => {
  const servers = Object.entries(mcpServers());
  const own = servers
    .filter(([name, server]) => /github/i.test(JSON.stringify([name, server])))
    .map(([name]) => name);

  expect(own, "servers in .mcp.json for GitHub").toEqual([]);
  expect(codeSpans(read("README.md")), "README.md names gh among the tools").toContain("gh");
});

const owners = ["QA", "DESIGN", "DEV"];

interface Task {
  id: string;
  /** The tags between the number and the text that name an agent. */
  owners: string[];
  phase: string;
  section: string;
}

/** The tasks of a task list, in the order of the file. */
function tasks(path: string): Task[] {
  const found: Task[] = [];
  let phase = "";
  let section = "";
  // Comments hold explanations, not tasks.
  for (const line of read(path)
    .replace(/<!--[\s\S]*?-->/g, "")
    .split("\n")) {
    const heading = line.match(/^(##|###) (.*)$/);
    if (heading) {
      if (heading[1] === "##") [phase, section] = [heading[2], ""];
      else section = heading[2];
      continue;
    }
    const box = line.match(/^\s*[-*] \[[ xX]\]\s+(.*)$/);
    if (!box) continue;
    const [, id = `"${box[1].slice(0, 40)}"`] = box[1].match(/^(T(?:\d+|X+))\b/) ?? [];
    const [tags = ""] = box[1].replace(/^T(?:\d+|X+)\s*/, "").match(/^(?:\[[^\]]*\]\s*)*/) ?? [];
    const named = [...tags.matchAll(/\[([^\]]*)\]/g)]
      .map((match) => match[1])
      .filter((tag) => owners.includes(tag));
    found.push({ id, owners: named, phase, section });
  }
  return found;
}

/** Every feature's task list, and the template that new ones are made from. */
function taskLists(): string[] {
  const lists = readdirSync(join(repositoryRoot, "specs"))
    .map((feature) => `specs/${feature}/tasks.md`)
    .filter(exists);
  expect(lists.length, "task lists in specs/").toBeGreaterThan(0);
  return [...lists, ".specify/templates/overrides/tasks-template.md"];
}

test("US5-AS4 every task names exactly one owner", () => {
  const problems = taskLists().flatMap((path) => {
    const list = tasks(path);
    expect(list.length, `tasks in ${path}`).toBeGreaterThan(0);
    return list
      .filter((task) => task.owners.length !== 1)
      .map((task) => `${path}: ${task.id} has ${task.owners.length} owners`);
  });
  expect(problems).toEqual([]);
});

const isAcceptanceTest = (task: Task) => /^Acceptance tests\b/i.test(task.section);

// Positions in the file count, not numbers: a task added later has a higher number.
test("US5-AS4 in every story, the acceptance tests come before the build tasks", () => {
  const problems = taskLists().flatMap((path) => {
    const list = tasks(path);
    const stories = [...new Set(list.map((task) => task.phase))].filter((phase) =>
      /^Phase [^:]+: User Story \d+/.test(phase),
    );
    expect(stories.length, `story phases in ${path}`).toBeGreaterThan(0);

    return stories.flatMap((phase) => {
      const story = list.filter((task) => task.phase === phase);
      const last = story.findLastIndex(isAcceptanceTest);
      if (last === -1) return [`${path}: "${phase}" has no acceptance tests`];

      const wrongOwner = story
        .filter((task) => isAcceptanceTest(task) && !task.owners.includes("QA"))
        .map((task) => `${path}: ${task.id} is an acceptance test that QA does not own`);
      // Build tasks, and every task of the developer, wherever it stands.
      const early = story
        .slice(0, last)
        .filter((task) => /^Build\b/i.test(task.section) || task.owners.includes("DEV"))
        .map((task) => `${path}: ${task.id} comes before the acceptance tests of its story`);
      return [...wrongOwner, ...early];
    });
  });
  expect(problems).toEqual([]);
});

test("FR-020 the source commit and licence of the skills are recorded", () => {
  expect(read(".claude/addy/COMMIT").trim(), "a full commit hash").toMatch(/^[0-9a-f]{40}$/);
  const licence = read(".claude/addy/LICENSE");
  expect(licence).toMatch(/Copyright/);
  expect(licence).toMatch(/Permission is hereby granted|Licensed under|License/);

  const row = read("docs/licences.md")
    .split("\n")
    .find((line) => line.startsWith("|") && line.includes("github.com/addyosmani/agent-skills"));
  expect(row, "a row for the skills in docs/licences.md").toBeDefined();
  expect(codeSpans(row!)).toEqual(
    expect.arrayContaining([".claude/addy/COMMIT", ".claude/addy/LICENSE"]),
  );
});
