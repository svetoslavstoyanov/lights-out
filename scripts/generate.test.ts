import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";
import { useUnixLineEndings } from "./generate.ts";

it("gives every file in a folder the same line endings on every system", () => {
  const folder = mkdtempSync(join(tmpdir(), "lights-out-generate-"));
  try {
    mkdirSync(join(folder, "core"));
    writeFileSync(join(folder, "a.ts"), "one\r\ntwo\n");
    writeFileSync(join(folder, "core/b.ts"), "three\r\n");

    useUnixLineEndings(folder);

    expect(readFileSync(join(folder, "a.ts"), "utf8")).toBe("one\ntwo\n");
    expect(readFileSync(join(folder, "core/b.ts"), "utf8")).toBe("three\n");
  } finally {
    rmSync(folder, { recursive: true });
  }
});
