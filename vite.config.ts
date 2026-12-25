import { defineConfig } from "vite-plus";

// Imports that no file may use. scripts/boundaries.test.ts has an example of each.
const boundaries = [
  {
    regex: "^@lights-out/[^/]+/[^/]+/",
    message:
      'Use one of the public exports in the package.json of that package, such as "@lights-out/ui/status". If it is missing there, export it.',
  },
  {
    regex: "^@lights-out/(web|e2e|workspace)(/|$)",
    message:
      "Apps, scripts and tests may not be imported. Move the code that is shared to a package.",
  },
];

export default defineConfig({
  fmt: {
    svelte: true,
    // Documents and agent files are written by hand, lock files by NuGet.
    // The OpenAPI file, the API client and the test language are written by `vp run generate`.
    ignorePatterns: [
      "**/*.md",
      "**/packages.lock.json",
      "apps/api/openapi/**",
      "apps/web/messages/en-XA.json",
      "packages/api-client/src/generated/**",
      ".claude/**",
      ".specify/**",
      "specs/**",
    ],
  },
  lint: {
    ignorePatterns: [".claude/**", ".specify/**", "packages/api-client/src/generated/**"],
    categories: { correctness: "error", suspicious: "error" },
    // Types are checked by svelte-check and tsc with TypeScript 6.
    options: { typeAware: false, typeCheck: false, denyWarnings: true },
    rules: {
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            ...boundaries,
            {
              // Every "..", because a pattern cannot tell whether the path leaves the package.
              regex: "(^|/)\\.\\.(/|$)",
              message:
                'Use "#lib/..." for a file of the same package, and the public exports of another package, such as "@lights-out/ui/status". Apps, scripts and tests may not be imported.',
            },
          ],
        },
      ],
    },
    overrides: [
      {
        // The browser tests share helpers through "../support". These rules replace the ones above.
        files: ["tests/e2e/**"],
        rules: {
          "no-restricted-imports": [
            "error",
            {
              patterns: [
                ...boundaries,
                {
                  regex: "(^|/)\\.\\./(apps|packages|scripts)(/|$)",
                  message:
                    "Test the product from outside: import only files of tests/e2e, or the public exports of a package.",
                },
              ],
            },
          ],
        },
      },
    ],
  },
  test: {
    projects: [
      "apps/web",
      "packages/*",
      // The option --hookTimeout of the command would not reach the tests.
      { test: { name: "scripts", include: ["scripts/**/*.test.ts"], hookTimeout: 30_000 } },
    ],
  },
});
