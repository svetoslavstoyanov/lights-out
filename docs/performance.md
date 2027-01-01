# Performance

The goal is 60 frames per second on a mid-range laptop. The limits below were approved on 2026-12-24.

A pull request that breaks a limit is not merged. A limit may be changed only on purpose, with the reason written in this file.

## Reference laptop

| Part | Value |
|---|---|
| Model | Lenovo ThinkPad T490s |
| Processor | Intel Core i7-8665U |
| Graphics | Intel UHD Graphics 620 |
| Memory | 32 GB |
| Screen | 1920x1080 |
| Browser | Current stable Chrome |
| Power | Plugged in |

## Limits

1 KB is 1000 bytes. The numbers in the first column lead to the explanations below.

| # | What | Limit | Checked from feature | Checked by |
|---|---|---|---|---|
| 1 | JavaScript of a menu or data page, compressed | 150 KB | 001 | Automatically, on every pull request |
| 1 | Everything that a menu or data page downloads, compressed | 500 KB | 001 | Automatically, on every pull request |
| 2 | Browser memory on a menu or data page | 100 MB | 001 | QA, on the reference laptop |
| 3 | All checks of a pull request | Under 10 minutes | 001 | A person, on GitHub |
| 4 | First download before driving, compressed | 40 MB | 009 | Automatically, on every pull request |
| 2 | Browser memory while driving | 1 GB | 009 | On the reference laptop |
| 5 | Time for one frame while driving, for 95 of 100 frames | 16.7 ms | 009 | On the reference laptop |

The checks for driving do not exist yet. The drivable car (feature 009) adds them.

## How each limit is measured

**1. Page download.** `vp run verify:web` builds the web app and then runs `scripts/page-size.ts`, which fails when a page is over a limit and names its largest files. To see the sizes alone:

```bash
vp run @lights-out/web#build
node scripts/page-size.ts
```

It counts a first visit: scripts, styles, images and the fonts for basic Latin letters, in the size that the server sends. It cannot see everything. The HTML with its data, files in `apps/web/static`, scripts that load later and the headers of each file are missing. The start of the script lists the details.

**2. Memory.** Use the production build in Chrome on the reference laptop:

1. Open the page in a new tab and wait until it has loaded.
2. Open Chrome's own Task Manager with Shift+Esc, or in the Chrome menu under "More tools".
3. Read "Memory footprint" in the row of the tab. This is not the column "JavaScript memory", which is only a part of it.

| Date | Page | Memory footprint |
|---|---|---|
| 2026-12-25 | `/` | 36 MB |
| 2026-12-25 | `/status` | 45 MB |

**3. Pull request checks.** On GitHub, open the "checks" run of the pull request and read its total duration. Nothing fails at 10 minutes. The time limits of the jobs in `.github/workflows/checks.yml` are longer, and only stop a job that hangs.

Feature 002 and 003 did not meet the limit. Feature 004 was made to meet it again:

| Date | Pull request | Total | Slowest jobs |
|---|---|---|---|
| 2026-12-28 | 002, last run | 19 minutes | `tooling (2)` 19, `tooling (3)` 16, `browser` 10 |
| 2026-12-28 | 003, after its first user story | More than 20 minutes | `tooling (2)` 20, `tooling (3)` 17 (stopped by its limit), `browser` 13 |
| 2026-12-29 | 003, with all three user stories | 26 minutes | `tooling (2)` 26, `tooling (1)` 24, `browser` 14 |
| 2027-01-01 | 004, after its first user story | 6 minutes without `tooling`, 22 with it | `browser (2)` 6, `browser (1)` 6, `api` 4 |
| 2027-01-01 | 004, with all three user stories | 3 minutes without `tooling`, 10 with it | `browser (2)` 3, `api` 3, `browser (1)` 3 |

It was decided on 2026-12-28 to raise only the time limits of the jobs in 003, and to make the checks faster afterwards as separate work. Two things took most of the time: the browser tests ran in one job with two at a time, and `tooling` ran all checks once more in a fresh clone.

Feature 004 changed both. The browser tests run in two jobs, `browser (1)` and `browser (2)`. The steps of the `tooling` jobs run only when a file that their tests cover changed, or the pull request goes into `main` ([the list](../specs/004-technical-cleanup/contracts/checks.md)). The pull request of 004 changes covered files itself, so its `tooling` jobs run and are left out of the measurement (SC-001 of 004). The next pull request with only product code confirms it.

**4. First download before driving.** The drivable car (feature 009) decides how to measure it.

**5. Frame time.** 16.7 ms for each frame is 60 frames per second. The computers that run the pull request checks have no comparable graphics card, so this is measured on the reference laptop.
