import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { checkGenerated } from "./outdated.ts";

const paths = ["client", "tokens.css"];
let folder: string;

const git = (...args: string[]) => execFileSync("git", args, { cwd: folder, stdio: "pipe" });
const read = (path: string) => readFileSync(join(folder, path), "utf8");
function write(path: string, text: string): void {
  mkdirSync(dirname(join(folder, path)), { recursive: true });
  writeFileSync(join(folder, path), text);
}

/** Like the real generator, it empties the folder of the client first. */
async function generate(): Promise<void> {
  rmSync(join(folder, "client"), { recursive: true, force: true });
  write("client/types.ts", "types\n");
  write("client/core/auth.ts", "auth\n");
  write("tokens.css", "tokens\n");
}

async function generateThenFail(): Promise<void> {
  await generate();
  throw new Error("The build failed");
}

const check = (generator = generate) => checkGenerated(folder, paths, generator);
const problem = (generator = generate) =>
  check(generator).then(
    () => "",
    (error: Error) => error.message,
  );

beforeEach(async () => {
  vi.spyOn(console, "log").mockImplementation(() => {});
  folder = mkdtempSync(join(tmpdir(), "lights-out-outdated-"));
  git("init", "--quiet");
  git("config", "core.autocrlf", "false");
  write(".gitignore", "*.log\n");
  write("model.cs", "model\n");
  await generate();
  git("add", "--all");
});
afterEach(() => {
  vi.restoreAllMocks();
  rmSync(folder, { recursive: true, force: true });
});

it("accepts files that the generator makes again", async () => {
  await check();
});

it("names every file that differs and the command, but no other file", async () => {
  write("client/types.ts", "old types\n");
  rmSync(join(folder, "client/core/auth.ts"));
  write("client/old.ts", "no longer generated\n");
  git("add", "--all");

  const message = await problem();

  expect(message).toContain("changed: client/types.ts");
  expect(message).toContain("missing: client/core/auth.ts");
  expect(message).toContain("no longer generated: client/old.ts");
  expect(message).toContain("vp run generate");
  expect(message).not.toContain("tokens.css");
});

it("puts every file back as it was, also when the generator fails", async () => {
  const putBack = () => {
    expect(read("client/types.ts")).toBe("my types\r\n");
    expect(read("client/old.ts")).toBe("mine\n");
    expect(existsSync(join(folder, "client/core/auth.ts"))).toBe(false);
  };
  write("client/types.ts", "my types\r\n");
  write("client/old.ts", "mine\n");
  rmSync(join(folder, "client/core/auth.ts"));

  await problem();
  putBack();

  expect(await problem(generateThenFail)).toContain("The build failed");
  putBack();
});

it("accepts uncommitted work, also in generated files that fit it", async () => {
  git("-c", "user.name=a", "-c", "user.email=a@localhost", "commit", "--quiet", "-m", "one");
  write("model.cs", "new model\n");
  write("notes.txt", "a new file\n");
  write("tokens.css", "new tokens\n");

  await check(async () => {
    await generate();
    write("tokens.css", "new tokens\n");
  });
});

it("refuses a generated file that Git does not know", async () => {
  git("rm", "--cached", "--quiet", "client/types.ts");

  const message = await problem();

  expect(message).toContain("not added to Git: client/types.ts");
  expect(message).toContain("vp run generate");
});

it("leaves out files that Git ignores, and does not touch them", async () => {
  write("tokens.log", "old\n");
  await checkGenerated(folder, [...paths, "tokens.log"], async () => {
    await generate();
    write("tokens.log", "new\n");
  });
  expect(read("tokens.log")).toBe("new\n");
});

it("accepts the line endings that Git gives a file on Windows", async () => {
  write("client/types.ts", "types\r\n");
  await check();
});
