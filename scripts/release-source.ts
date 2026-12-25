// Fails when a pull request into `main` comes from any branch except this repository's `develop`,
// because GitHub's own rules cannot limit that: node scripts/release-source.ts
// It runs only on GitHub, which names the file that describes the pull request. Everything runs
// without a check whether this file is the main program: Node before 24.2 would answer no, and
// then every pull request would pass.
import { readFileSync } from "node:fs";

// Without an event, or without a pull request in it, this ends with an error.
const { base, head } = JSON.parse(readFileSync(process.env.GITHUB_EVENT_PATH!, "utf8"))
  .pull_request as {
  base: { ref: string; repo: { full_name: string } };
  // Nothing when the fork was deleted.
  head: { ref: string; repo: { full_name: string } | null };
};

const isDevelop = head.ref === "develop" && head.repo?.full_name === base.repo.full_name;
if (base.ref === "main" && !isDevelop) {
  console.error("Only the branch develop of this repository can be merged into main.");
  process.exitCode = 1;
}
