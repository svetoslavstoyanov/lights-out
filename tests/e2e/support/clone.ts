import { execFileSync } from "node:child_process";
import { cpSync, lstatSync, mkdirSync, mkdtempSync, realpathSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { cleanEnvironment, repositoryRoot } from "./commands.ts";
import { reservePortBase } from "./ports.ts";

export interface TemporaryClone {
  /** The repository. */
  path: string;
  /** The folder around it, for anything else a test creates, such as worktrees. */
  directory: string;
  /** A free block of ten ports, from 10000 to 19990, that no other clone has. */
  portBase: number;
  /**
   * The environment for programs in the clone: none of this checkout's settings, and
   * INSTANCE_PORT_BASE set to `portBase`.
   */
  env: NodeJS.ProcessEnv;
  /** Removes `directory`. Safe to call twice. Stop programs that run inside it first. */
  remove(): void;
}

// Git sets these inside hooks. They would send the commands below to the wrong repository.
const redirects = [
  "GIT_DIR",
  "GIT_WORK_TREE",
  "GIT_INDEX_FILE",
  "GIT_COMMON_DIR",
  "GIT_OBJECT_DIRECTORY",
];

function git(directory: string, args: string[], input?: string): string {
  const env = { ...process.env };
  for (const name of redirects) delete env[name];
  return execFileSync("git", args, {
    cwd: directory,
    env,
    input,
    stdio: "pipe",
    encoding: "utf8",
    maxBuffer: 64 * 1024 * 1024,
  });
}

function paths(output: string): string[] {
  return output.split("\0").filter(Boolean);
}

/** The status of a file or link, or nothing when there is no such file. */
function file(path: string) {
  try {
    const status = lstatSync(path);
    return status.isDirectory() ? undefined : status;
  } catch (error) {
    const { code } = error as NodeJS.ErrnoException;
    if (code === "ENOENT" || code === "ENOTDIR") return undefined;
    throw error;
  }
}

function copyUncommittedChanges(source: string, clone: string): void {
  const changed = paths(git(source, ["diff", "--name-only", "--no-renames", "-z", "HEAD"]));
  const added = paths(git(source, ["ls-files", "--others", "--exclude-standard", "-z"]));
  const all = [...changed, ...added];

  // Remove everything first: a file may have become a folder, or a folder a file.
  for (const path of all) {
    if (file(join(clone, path))) rmSync(join(clone, path));
  }
  const present = all.filter((path) => file(join(source, path)));
  for (const path of present) {
    rmSync(join(clone, path), { recursive: true, force: true });
    mkdirSync(dirname(join(clone, path)), { recursive: true });
    cpSync(join(source, path), join(clone, path), { verbatimSymlinks: true });
  }

  git(clone, ["add", "--all"]);
  // A tracked file can match an ignore rule, and `add --all` would skip it when it is new.
  if (present.length > 0) {
    const list = present.join("\0");
    git(
      clone,
      ["--literal-pathspecs", "add", "--force", "--pathspec-from-file=-", "--pathspec-file-nul"],
      list,
    );
  }
  if (git(clone, ["status", "--porcelain"])) {
    git(clone, [
      "-c",
      "commit.gpgsign=false",
      "commit",
      "--quiet",
      "--no-verify",
      "--message",
      "test: uncommitted changes",
    ]);
  }
}

/**
 * Clones a repository (by default this one) into a new temporary folder. Uncommitted changes and
 * new files that are not ignored are committed in the clone, so its worktrees have them too.
 * Ignored files, such as `.env` and installed packages, are not copied.
 */
export function makeTemporaryClone(source: string = repositoryRoot): TemporaryClone {
  // The real path, because the temporary folder of macOS is behind a link.
  const directory = realpathSync(mkdtempSync(join(tmpdir(), "lights-out-clone-")));
  const path = join(directory, "repo");
  const remove = () => rmSync(directory, { recursive: true, force: true, maxRetries: 5 });

  let ports: ReturnType<typeof reservePortBase>;
  try {
    git(directory, ["clone", "--quiet", "--no-hardlinks", resolve(source), path]);
    git(path, ["remote", "remove", "origin"]);
    git(path, ["config", "user.name", "Lights Out tests"]);
    git(path, ["config", "user.email", "tests@localhost"]);
    copyUncommittedChanges(resolve(source), path);
    ports = reservePortBase();
  } catch (error) {
    remove();
    throw error;
  }

  return {
    path,
    directory,
    portBase: ports.base,
    env: cleanEnvironment({ INSTANCE_PORT_BASE: String(ports.base) }),
    remove() {
      remove();
      ports.release();
    },
  };
}
