// Empties .tmp, the folder for temporary files of this checkout, and nothing else: vp run clean
import { lstatSync, readdirSync, rmSync } from "node:fs";
import { join } from "node:path";
import { runCommand } from "./programs.ts";
import { root } from "./settings.ts";

await runCommand(async () => {
  // A path would make it possible to delete something else.
  if (process.argv.length > 2) {
    throw new Error("Nothing was deleted. This command takes no arguments: vp run clean");
  }
  const folder = join(root, ".tmp");
  // The status of a link itself and not of its target. A junction of Windows is a link too.
  const status = lstatSync(folder, { throwIfNoEntry: false });
  if (!status) return console.log("There is no .tmp to empty.");
  if (!status.isDirectory()) {
    throw new Error("Nothing was deleted, because .tmp is a link or a file and not a folder.");
  }
  const names = readdirSync(folder);
  // Removes a link without following it.
  for (const name of names) rmSync(join(folder, name), { recursive: true, force: true });
  console.log(`Emptied .tmp. Deleted from it: ${names.length}.`);
});
