# Licences

Everything in this project that other people made. A dataset, an asset or copied code is listed here before it is used, and a dependency in the pull request that adds it.

The licences were read on 2026-12-25 from the installed packages, or from the source of the exact version. No entry needs a paid licence.

The list has the direct dependencies, not the packages that these bring with them. `scripts/licences.test.ts` fails when a package, a container image of `compose.yaml` or a GitHub action is missing, or when an installed npm package has another licence than its row. For .NET packages, images and actions, read the licence again when you update them.

**Where it is used** has three values:

- **Players**: a part of it is sent to the player's browser.
- **Server**: it runs on our own computers. Nobody else gets a copy.
- **Development**: it is used only to build and test. It is not in the product.

## Datasets, assets and copied code

| What | Source | Version or commit | Licence | Used for | Where |
|---|---|---|---|---|---|
| Agent skills by Addy Osmani | https://github.com/addyosmani/agent-skills | See `.claude/addy/COMMIT` | See `.claude/addy/LICENSE` | Developer, designer, QA and reviewer workflows in `.claude/skills` | Development |
| Inter font | https://github.com/rsms/inter, from the package `@fontsource/inter` | 6.0.2 | SIL Open Font License 1.1 (OFL-1.1) | Body text and tables | Players |
| Roboto Condensed font | https://github.com/googlefonts/roboto-classic, from the package `@fontsource/roboto-condensed` | 6.0.1 | SIL Open Font License 1.1 (OFL-1.1) | Headings, labels, buttons, numbers and lap times | Players |
| Fetch client of Hey API | https://github.com/hey-api/openapi-ts, copied by `vp run generate` from the package `@hey-api/openapi-ts` | 0.99.0 | MIT | API requests, in `packages/api-client/src/generated/client` and `core` | Server |
| Lucide icons | https://github.com/lucide-icons/lucide, from the package `@lucide/svelte` | 1.96.0 | ISC; some icons come from Feather under MIT | Icons of the status page, in `packages/ui` | Players |
| Common passwords | https://github.com/danielmiessler/SecLists, `Passwords/Common-Credentials/xato-net-10-million-passwords-1000000.txt` | 2026.2 | MIT | The list of passwords that are refused, only the entries with at least 12 characters, in the API | Server |

## npm packages

| Package | Licence | Used for | Where |
|---|---|---|---|
| `svelte` | MIT | Components of the web app | Players, server |
| `@sveltejs/kit` | MIT | Pages, loading data and the web server | Players, server |
| `@inlang/paraglide-js` | MIT | Translations. It writes code that becomes part of the web app. | Players, server |
| `tailwindcss` | MIT | Styles. Its basic styles are part of our CSS, with a short notice. | Players |
| `shadcn-svelte` | MIT | Base styles for components, as part of our CSS | Players |
| `@tanstack/svelte-form` | MIT | Checks in forms while typing | Players, server |
| `@sveltejs/adapter-node` | MIT | Runs the web app with Node | Server |
| `zod` | MIT | Checks settings, API answers and forms | Players, server |
| `@inlang/plugin-message-format` | MIT | Reads the translation files during the build | Development |
| `@sveltejs/vite-plugin-svelte` | MIT | Builds Svelte components | Development |
| `@tailwindcss/vite` | MIT | Builds the CSS | Development |
| `vite-plus` | MIT | Build, unit tests, format and lint | Development |
| `vite` | MIT | The build tool inside Vite+, from the package `@voidzero-dev/vite-plus-core` | Development |
| `typescript` | Apache-2.0 | Type checks | Development |
| `svelte-check` | MIT | Type checks of Svelte files | Development |
| `@types/node` | MIT | Types of Node | Development |
| `eslint` | MIT | Rules for Svelte files | Development |
| `eslint-plugin-svelte` | MIT | Rules for Svelte files | Development |
| `typescript-eslint` | MIT | Lets ESLint read TypeScript | Development |
| `@hey-api/openapi-ts` | MIT | Writes the API client | Development |
| `@playwright/test` | Apache-2.0 | Browser tests | Development |
| `@axe-core/playwright` | MPL-2.0 | Accessibility tests | Development |
| `js-yaml` | MIT | Reads the pull request checks in a test | Development |

## .NET packages and tools

| Package | Licence | Used for | Where |
|---|---|---|---|
| `Microsoft.AspNetCore.OpenApi` | MIT | Describes the API | Server |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | MIT | Accounts | Server |
| `Microsoft.EntityFrameworkCore.Relational` | MIT | Database access | Server |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | PostgreSQL | Database access for PostgreSQL | Server |
| `NSec.Cryptography` | MIT; brings `libsodium` under ISC | Hashes passwords with Argon2id | Server |
| `FluentValidation` | Apache-2.0 | Checks the fields of requests | Server |
| `MailKit` | MIT | Sends emails | Server |
| `Microsoft.EntityFrameworkCore.Design` | MIT | Database changes, for `dotnet-ef` | Development |
| `Microsoft.Extensions.ApiDescription.Server` | MIT | Writes the OpenAPI file during the build | Development |
| `Microsoft.AspNetCore.Mvc.Testing` | MIT | API tests | Development |
| `Testcontainers.PostgreSql` | MIT | Starts PostgreSQL for the API tests | Development |
| `TngTech.ArchUnitNET` | Apache-2.0 | Checks the structure of the API in its tests | Development |
| `TngTech.ArchUnitNET.xUnitV3` | Apache-2.0 | Checks the structure of the API in its tests | Development |
| `xunit.v3` | Apache-2.0 | API tests | Development |
| `dotnet-ef` | MIT | Adds and applies database changes | Development |

## Container images

The licence is that of the main program. An image also holds a small Linux system, whose programs have their own licences. That matters only if we ever give an image to someone else.

| Image | Licence | Used for | Where |
|---|---|---|---|
| `postgres` | PostgreSQL; the files that build the image are under MIT | Database | Server |
| `axllent/mailpit` | MIT | Catches emails | Development |
| `ghcr.io/gitleaks/gitleaks` | MIT | Finds secrets in commits | Development |
| `testcontainers/ryuk` | MIT | Removes the containers of the API tests. Testcontainers starts it by itself. | Development |

## GitHub actions and agent tools

| Name | Licence | Used for | Where |
|---|---|---|---|
| `actions/checkout` | MIT | Pull request checks | Development |
| `actions/cache` | MIT | Pull request checks | Development |
| `actions/upload-artifact` | MIT | Pull request checks | Development |
| `voidzero-dev/setup-vp` | MIT | Pull request checks | Development |
| `chrome-devtools-mcp` | BSD-3-Clause | Lets agents use a browser, set in `.mcp.json` | Development |

## What the licences ask of us

| Licence | When we give a copy to others, which includes sending it to a browser |
|---|---|
| MIT, ISC, PostgreSQL, BSD-3-Clause | Keep the copyright line and the licence text with the copy. BSD also forbids using the names of its authors for advertising. |
| Apache-2.0 | Add the licence text, keep the notices, including the `NOTICE` file if there is one, and mark files that we changed. |
| MPL-2.0 | Offer the source of its files, with our changes to them, under the same licence. Our own files keep their licence. |
| OFL-1.1 | Keep the copyright line and the licence text with the fonts. Do not sell the fonts alone, and do not put them under another licence. |

**Fonts.** The web app serves both texts at `/licences/inter.txt` and `/licences/roboto-condensed.txt`. They are copies of the `LICENSE` files in the font packages, in `apps/web/static/licences/`. After an update of a font, a test fails if its copy is old. No page loads these files, so they do not count towards the download limits.

**Code.** The build removes the notices from the JavaScript and most of the CSS that it sends to players. The web app therefore serves them in one file at `/licences/third-party.txt`, which also says where the texts of the fonts are. `vp run generate` builds the web app and writes `apps/web/static/licences/third-party.txt` with `scripts/notices.ts`:

- The packages come from the build's own list of files, also those that our packages bring, such as `devalue`. Packages in our style sheets come from their `@import` lines.
- Tools that copy code into ours are named in `scripts/notices.ts`: Paraglide, Hey API, and Vite with Rolldown. Add a new one there.
- Some packages contain a few lines adapted from another project: Svelte from `is-promise`, and SvelteKit from `page.js`, both under MIT. The script finds the comments "Adapted from https://github.com/..." in their source and adds the text from `scripts/licences/<project>.txt`, a copy from that project's own repository. A project named in another way is not found.
- It fails when a package has no licence text, when the text of an adapted project is missing, or when it does not know where a piece of code comes from. `vp run verify:generated` fails when the file is outdated.
- No page loads the file, so it does not count towards the download limits.
