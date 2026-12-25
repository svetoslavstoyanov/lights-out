// Updates every generated file: vp run generate
// The same input gives the same files on every system.
import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { run, runCommand } from "./programs.ts";
import { root } from "./settings.ts";

/** Every file and folder that this command writes, for the check that finds outdated ones. */
export const generatedPaths = [
  "apps/api/openapi",
  "packages/api-client/src/generated",
  "packages/tokens/tokens.css",
  "apps/web/messages/en-XA.json",
  "apps/web/static/licences/third-party.txt",
];

/** Hey API ends some lines as the system does, which is different on Windows. */
export function useUnixLineEndings(folder: string): void {
  for (const entry of readdirSync(folder, { recursive: true, withFileTypes: true })) {
    if (!entry.isFile()) continue;
    const file = join(entry.parentPath, entry.name);
    writeFileSync(file, readFileSync(file, "utf8").replaceAll("\r\n", "\n"));
  }
}

const runNode = (file: string, cwd = root, args: string[] = []) =>
  run(process.execPath, [file, ...args], { cwd, env: process.env });

if (import.meta.main) {
  await runCommand(async () => {
    // A full build, because one without changes does not write the OpenAPI file again. The release
    // build, because Windows does not let it replace the files of an API that runs from them.
    await run(
      "dotnet",
      ["build", "src/LightsOut.Api", "--configuration", "Release", "--no-incremental"],
      { cwd: join(root, "apps/api"), env: process.env },
    );
    const client = join(root, "packages/api-client");
    await runNode("node_modules/@hey-api/openapi-ts/bin/run.js", client);
    useUnixLineEndings(join(client, "src/generated"));

    await runNode("packages/tokens/build.ts");
    await runNode("scripts/test-language.ts");

    // Last, because the licences depend on what a build with the new files contains.
    await runNode("node_modules/vite-plus/bin/vp", root, ["run", "@lights-out/web#build"]);
    await runNode("scripts/notices.ts");
  });
}
