# Research: Redesign

## 1. Fonts

- **Decision**: Roboto Condensed and Inter from Fontsource, [`@fontsource/roboto-condensed`](https://fontsource.org/fonts/roboto-condensed) 6.0.1 and [`@fontsource/inter`](https://fontsource.org/fonts/inter) 6.0.2, OFL-1.1. Import only the files `latin-<weight>.css` and `latin-ext-<weight>.css`, for four faces only: Inter 400 and 700; Roboto Condensed 600 and 800 italic. [How to install](https://fontsource.org/docs/getting-started/install).
- **Reason**: the human's choice on 2027-01-02, after seeing story 1 with the Barlow fonts of the boards. The boards stay as they are. The human asked for few faces.
- **Versions**: pnpm installs nothing that is younger than one day, so Inter is not the newest 6.0.3.
- **Checked in the packages on 2027-01-02**: WOFF2 is used. Roboto Condensed is 22.8 and 24.4 KB a face (latin) and 14.1 and 15.0 KB (latin-ext); Inter is 23.2 and 24.0 KB (latin) and 32.0 and 33.1 KB (latin-ext).
- **Why not all subsets**: the ranges of latin-ext and Vietnamese include the space, so `page-size.ts` counts them although a browser hardly needs them. Latin-ext stays for email addresses with other letters.
- **Other weights on the boards**: body 500 uses 400; body 600 and 800 use 700. Condensed 700 upright uses 600, and 700 italic uses 800 italic. No face is made up by the browser.
- **Size**: four faces are 94 KB of latin, 189 KB as the size script counts them. Measured with `page-size.ts` on 2027-01-02: each page grew by 41 KB, to 247 to 291 KB in total. Scripts did not change.
- **Licences**: the notices script already finds packages through `@import`, and serves `/licences/inter.txt` and `/licences/roboto-condensed.txt`. No change to the script.
- **Numbers**: `numbers.css` only repairs the "4" of Exo 2 and is removed. `font-number` becomes the heading font with `tabular-nums`, always upright. Checked in the files on 2027-01-02: all four faces have tabular figures (`tnum`). The ten digits have equal widths in Inter and in Roboto Condensed 600. In Roboto Condensed 800 italic, "6" and "8" are 10 of 2048 units wider than the others, so numbers do not use that face.
- **Rejected**: Barlow (the human's choice); Google's font service (FR-008); our own `@font-face` rules (the notices script would not see the package).

## 2. Dark only

- **Decision**: one set of colours, `color-scheme: dark` in `:root` and the [meta tag](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/meta/name/color-scheme), which also avoids a white first paint. Fields that the browser fills in get our colours through [`:autofill`](https://developer.mozilla.org/en-US/docs/Web/CSS/:autofill).
- **Plain error page**: when not even the layout can be rendered, SvelteKit shows its own page, which follows the mode of the device (seen in `default-error.html` of the installed 3.7.0). Our own [`src/error.html`](https://svelte.dev/docs/kit/errors) replaces it, with our dark colours written in its style element and a font of the device. It loads nothing, because its policy allows only inline styles. The fixed text stays, an exception from the plan of 001.
- **Rejected**: keeping the names `light` and `dark` with equal values (dead values).
- **Printing**: no print style. Browsers that leave out backgrounds adjust light text themselves ([`print-color-adjust`](https://developer.mozilla.org/en-US/docs/Web/CSS/print-color-adjust)). QA looks at a print preview of the terms once.

## 3. Shapes

- **Decision**: slanted buttons, stripes and lights are CSS or inline SVG with `aria-hidden`. The button stays a rectangle and a pseudo-element draws the slant, so the focus outline is a rectangle as on the board, and nothing is clipped. Each shape keeps a border, transparent where not seen, for [forced colours](https://developer.mozilla.org/en-US/docs/Web/CSS/@media/forced-colors).
- **Rejected**: `clip-path` (cuts off the outline and borders); pictures.

## 4. Links

- **Decision**: links inside a sentence or an error stay underlined. A link that stands alone is underlined on hover, as on the boards ([WCAG 1.4.1](https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html) is about links within text). A link inside an error has the colour of normal text, unlike the error's own text.

## 5. Width of the two parts

- **Decision**: two parts from Tailwind's [`lg`](https://tailwindcss.com/docs/responsive-design) (1024 px), one column below. Smaller header rules stay at `sm`.
- **Rejected**: `md`, where the form part would be under 400 px.

## 6. Login check

- **Decision**: a web address `GET /session` ([`+server.ts`](https://svelte.dev/docs/kit/routing#server)) that asks a new API action. The layout calls it from [`afterNavigate`](https://svelte.dev/docs/kit/$app-navigation#afterNavigate), which also runs for the first page (`enter`, seen in the installed 3.7.0 source), and on [`pageshow`](https://developer.mozilla.org/en-US/docs/Web/API/Window/pageshow_event) from the back/forward cache.
- **Rejected**:
  - `+layout.server.ts`: the error page of a lost connection uses the layout and must not need the server. Pages would also wait.
  - The browser calling the API itself: the session cookie and visitor address already go through the web server.
  - A second cookie that scripts can read: it says nothing once the session has ended (FR-011).
  - The action `getAccount`: it counts as activity (FR-013).
- **No activity**: the API reads the session row and never writes it. ADR 0004 otherwise stays.
- **Late answers**: every check has a number, and only the latest may set the state.

## 7. Open checklist points

[checklists/ux.md](checklists/ux.md) is for the reviewer and stays unmarked. Where the plan had to choose:

| Items | Choice |
|---|---|
| CHK001, 005 | FR-014 already says it: old link allowed, except after logging in, out or deleting |
| CHK002, 019 | The header keeps room for the wider label. The link is not announced |
| CHK003 | Without JavaScript the header has neither link; the app does not promise to work without it |
| CHK004 | Each navigation and each return from the back/forward cache. A form that stays on its page is none |
| CHK006 | On the next page |
| CHK007, 008 | A state without its own board follows the component boards |
| CHK009 | Log in, sign up, sent, confirm email, new link, forgot and reset password |
| CHK010 | Section 5 |
| CHK013 | Section 4 |
| CHK014 | The icon is centred in its circle and level with the first line, as on the boards |
| CHK016, 020 | axe, plus QA by hand: keyboard, 320 px, 200% text, fonts blocked, forced colours |
| CHK021 | Plan, Risks |
