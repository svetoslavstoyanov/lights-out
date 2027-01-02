# Contract: the login check

## API: `GET /api/v1/sessions/current`

Operation `getSession`, tag Sessions, public (`[AllowAnonymous]`).

- **200** `{ "loggedIn": boolean }`, the field is required, with `Cache-Control: no-store`.
- A missing, malformed, unknown or ended session is `false`, never 401. The database is asked only for a key of the right form.
- It MUST NOT write the session, send `Set-Cookie`, count towards any limit or add a security record.
- Without the database, a request with a key answers the usual `internal_error`.

The generated client and `openapi/v1.json` are remade with `vp run generate`.

## Web: `GET /session`

- **200** `{ "loggedIn": boolean }` with `Cache-Control: no-store`.
- Without the session cookie, it answers `false` without asking the API.
- With it, it asks the API through `createRequestClient`, with a timeout of 3000 ms, and sets no cookie.
- When the API does not answer with 200, it answers **503** with no content that the browser uses.

## Browser: `lib/session-link.svelte.ts`

- State `null`, `true` or `false`. It changes only in the browser, never while the server renders.
- `check()` runs after every navigation, including the first, on `pageshow` with `persisted`, and after `refreshPage` has loaded the data again, which is no navigation. Nothing waits for it.
- Any failure, also an answer that is not `{ loggedIn: boolean }`, gives `null`. It never throws and never opens an error page.
- `set(value)` is for a form whose redirect proves the state: login `true`, logout and deletion `false`. It is set before the next page appears. `createActionForm` gets an option for it.
- Only the answer to the latest check counts, and `set` makes all earlier checks old.

## Header

- One area at the end of the header, as wide and high as the longer of both links, also when it is empty. A hidden link is not reachable by keyboard or screen reader.
- "Account" leads to `/account`, "Log in" (`log_in_title`) to `/log-in`. Neither is preloaded.
- The header is on every page, also error pages and the log-in page.
