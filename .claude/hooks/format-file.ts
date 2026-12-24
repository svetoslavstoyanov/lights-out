// PostToolUse hook for Edit and Write: formats the file that Claude changed, and only that file.
// It uses the tools and settings of the checkout that has the file, which may be an agent's
// worktree. It never blocks and prints nothing: a file that cannot be formatted stays as it is.
import { spawnSync } from "node:child_process";
import { realpathSync } from "node:fs";
import { basename, dirname, join, relative, sep } from "node:path";
import { json } from "node:stream/consumers";
import { pathToFileURL } from "node:url";

/** The checkout that a folder belongs to, and Git's own folder, which all its worktrees share. */
function findCheckout(folder: string) {
  const { status, stdout } = spawnSync(
    "git",
    ["rev-parse", "--path-format=absolute", "--show-toplevel", "--git-common-dir"],
    { cwd: folder, encoding: "utf8" },
  );
  if (status !== 0) return undefined;
  const [root, repository] = stdout.trim().split(/\r?\n/);
  return { root, repository };
}

async function formatFile(changed: string): Promise<void> {
  const file = realpathSync.native(changed);
  const folder = dirname(file);
  const checkout = findCheckout(folder);
  if (checkout?.repository !== findCheckout(import.meta.dirname)?.repository) return;
  const { root } = checkout!;

  const ignored = spawnSync("git", ["check-ignore", "--quiet", "--", file], { cwd: folder });
  if (ignored.status !== 1) return;

  // Without the packages or the .NET SDK, these programs do not start, which is fine.
  if (file.endsWith(".cs")) {
    // Only white space, which takes one second instead of six. The rest of `dotnet format` could
    // also remove a `using` before the code that needs it is written. It leaves out files that
    // are marked as generated, such as the ones of EF.
    const options = ["whitespace", ".", "--folder", "--include", basename(file)];
    spawnSync("dotnet", ["format", ...options], { cwd: folder, stdio: "ignore" });
    return;
  }

  const { generatedPaths } = (await import(
    pathToFileURL(join(root, "scripts/generate.ts")).href
  )) as { generatedPaths: string[] };
  const path = relative(root, file).replaceAll(sep, "/");
  if (generatedPaths.some((one) => path === one || path.startsWith(`${one}/`))) return;

  // It leaves out the types it does not know and the `ignorePatterns` of vite.config.ts.
  const vp = join(root, "node_modules/vite-plus/bin/vp");
  spawnSync(process.execPath, [vp, "fmt", file], { cwd: root, stdio: "ignore" });
}

try {
  const { tool_input: input } = (await json(process.stdin)) as {
    tool_input: { file_path: string };
  };
  await formatFile(input.file_path);
} catch {
  // For example a deleted file.
}
