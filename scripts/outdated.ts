// Finds generated files that are outdated or missing in Git.
import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";

/** Git may give text files other line endings on Windows, which is no difference. */
const text = (content: Buffer) => content.toString("utf8").replaceAll("\r\n", "\n");

/**
 * Generates the files in `paths` again and fails when that changes one, or when Git does not know
 * one. It compares with the files in the folder and not with the last commit, so uncommitted work
 * is no difference. Afterwards every file is as it was. Files that Git ignores do not count.
 */
export async function checkGenerated(
  folder: string,
  paths: string[],
  generate: () => Promise<void>,
): Promise<void> {
  const list = (...options: string[]) =>
    execFileSync("git", ["ls-files", "-z", ...options, "--", ...paths], {
      cwd: folder,
      encoding: "utf8",
    })
      .split("\0")
      .filter((path) => path && existsSync(join(folder, path)));
  const notInGit = () => list("--others", "--exclude-standard");
  const readAll = () =>
    new Map(
      [...list("--cached"), ...notInGit()].map((path) => [path, readFileSync(join(folder, path))]),
    );

  console.log(
    "Compares the generated files in this folder, committed or not, with newly generated ones.",
  );
  const before = readAll();
  const problems: string[] = [];
  try {
    await generate();
    const after = readAll();
    const unknown = new Set(notInGit());
    for (const path of [...new Set([...before.keys(), ...after.keys()])].toSorted()) {
      const old = before.get(path);
      const now = after.get(path);
      if (!old) problems.push(`missing: ${path}`);
      else if (!now) problems.push(`no longer generated: ${path}`);
      else if (text(old) !== text(now)) problems.push(`changed: ${path}`);
      else if (unknown.has(path)) problems.push(`not added to Git: ${path}`);
    }
  } finally {
    // A check changes nothing, and someone may have edited these files.
    for (const path of readAll().keys()) if (!before.has(path)) rmSync(join(folder, path));
    for (const [path, content] of before) {
      const file = join(folder, path);
      if (existsSync(file) && readFileSync(file).equals(content)) continue;
      mkdirSync(dirname(file), { recursive: true });
      writeFileSync(file, content);
    }
  }
  if (problems.length > 0) {
    throw new Error(
      `These generated files are outdated or not in Git. This check left them as they were.
${problems.map((problem) => `  ${problem}`).join("\n")}
Update them with this command, then commit them: vp run generate`,
    );
  }
}
