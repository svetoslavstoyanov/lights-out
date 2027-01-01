# Research: Accounts

**Date**: 2026-12-25 | **Plan**: [plan.md](./plan.md)

Versions were read from npm, NuGet and GitHub on this date. **To prove** marks a point that rests on reasoning or on source code instead of documentation. The task that builds it proves it with a test.

## 1. Accounts library

- **Decision**: The tables of ASP.NET Core Identity through `IdentityUserContext`, and its `UpperInvariantLookupNormalizer`, from `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.16. Identity's `UserName` holds the display name. Unique database indexes protect both the display name and the email address.
- **Rationale**: The constitution names Identity. It brings storage and case-insensitive names and addresses. Its `UserName` is already unique in the database. The rules for the fields are on our request models.
- **Not used**: Identity's sign-in, lockout and email tokens, for the reasons in 2, 4 and 5, and its `UserManager`, whose work is done by our own code. So `AddIdentityCore` is not called either, see [decision 0005](../../docs/decisions/0005-password-hashing.md). Roles come with 003.
- **Alternatives considered**: Identity's ready-made API endpoints (`MapIdentityApi`) have their own addresses, answers and texts, which do not fit our error format or the spec.
- **Sources**: [Configure Identity](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0), [Identity model](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/customize-identity-model?view=aspnetcore-10.0)

## 2. Sessions

- **Decision**: A login creates a random 256-bit key. The cookie holds the key, and the database holds only its SHA-256 hash with the time of the last activity. A small ASP.NET Core authentication handler looks it up on every request that needs a login.
- **Rationale**:
  - Logging out or resetting a password deletes rows, so the sessions end at once, in every tab.
  - The server decides when a session ends. The cookie never needs to be renewed, so pages do not have to pass new cookies on.
  - A copy of the database does not contain usable keys.
  - A mobile app can later send the same kind of key in a header.
- **Alternatives considered**:
  - ASP.NET Core's cookie sign-in keeps the whole login inside the cookie, so logging out does not stop a copied cookie. Storing it on the server needs its own store class and saved encryption keys. Its sliding expiry renews only after half the time has passed, so a session could end after 7 days without activity instead of 14.
  - JSON Web Tokens have the same problem with logging out.
- **Detail**: Activity is written at most once a minute. A session can therefore end up to one minute early.
- **Sources**: [Session management, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html), [Authentication handlers](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/?view=aspnetcore-10.0)

## 3. Password hashing

- **Decision**: Argon2id with 19 MiB of memory, 2 passes and 1 lane, through `NSec.Cryptography` 26.4.0 (MIT, uses libsodium). Identity's hasher is not used. At most as many hashes run at once as the computer has processors.
- **Rationale**: This is OWASP's first choice with its minimum settings, and the only option measured here that is both strong enough and fast enough for SC-002. The limit on parallel work keeps memory low: about 150 MB instead of almost 1 GB for 50 logins.
- **Measured** on the reference laptop, 50 hashes started at the same moment:

| Method | One hash | 95% done after |
|---|---|---|
| PBKDF2-SHA512, 100,000 rounds (Identity's default) | 56 ms | 980 ms |
| PBKDF2-SHA512, 220,000 rounds (OWASP's advice) | 128 ms | 1,945 ms |
| Argon2id, 19 MiB, 2 passes, 8 at a time | 13 ms | 310 ms |

- **Alternatives considered**: Identity's default needs no package, but is weaker than OWASP advises and leaves no time for the rest of the login. The advised number of rounds breaks SC-002.
- **Detail**: The stored text names the method and its settings, so they can be raised later. A login then replaces the old hash.
- **Sources**: [Password storage, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html), [NSec.Cryptography](https://www.nuget.org/packages/NSec.Cryptography/26.4.0)

## 4. Locking login

- **Decision**: Our own table with one row for each email address that had a failed login, also for addresses without an account. The key is a hash of the address. An attempt is counted **before** the password is checked, and the row is removed after a successful login or a reset.
- **Rationale**: Identity can only lock accounts that exist, which would reveal them (FR-011). Counting first stops someone from sending many guesses at the same moment. A login for an unknown address hashes the password and ignores the result, so it takes about as long (decision 0005).
- **Alternatives considered**: Counting in memory is simpler, but every restart would unlock everything.
- **Sources**: [Authentication, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)

## 5. Email links

- **Decision**: A random 256-bit token in the link and its SHA-256 hash in our own table. A link is used with one database update that succeeds only once.
- **Rationale**: The spec needs links that work once, of which only the newest works, and a page that says why a link failed. Identity's tokens keep no record, so they cannot tell a used link from an expired or replaced one.
- **Sources**: [Forgot password, OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html)

## 6. Sending email

- **Decision**: `MailKit` 5.2.0 (MIT) sends plain text emails. Requests put a job into a queue in memory, and a background service looks up the account, makes the link and sends the email. It tries three times within about a minute.
- **Details**:
  - Emails are sent one at a time, in order. One try takes at most 10 seconds. An email that failed waits 10 and then 20 seconds beside the queue, so that one address with a problem does not hold up the others.
  - Each try starts from the beginning and looks up the account again, because it may have changed.
  - When the mail server refuses an email for good (an SMTP answer from 500 on), there is no other try.
  - The queue holds at most 10,000 jobs, so that a flood cannot fill the memory. When it is full, a request gets the usual answer, and the log has a line about the lost email.
- **Rationale**: Microsoft advises against its own `SmtpClient` and names MailKit. A request only adds a job, so its answer takes the same time with and without an account. Plain text works in every email program and needs no separate design.
- **Limit**: A restart loses emails that wait in the queue. The spec accepts this, because the player can ask again. A normal stop first sends what is waiting, within the time that .NET allows.
- **Alternatives considered**: A queue in the database survives a restart, but would store working links. HTML emails can follow later without changing the API.
- **Sources**: [SmtpClient](https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient?view=net-10.0), [Hosted services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0)

## 7. Email texts

- **Decision**: The texts are in `apps/web/messages/`, with keys that start with `email_`. The API's build includes those files.
- **Rationale**: One place for all translations, so a new language needs no code change (principle VII). The web app's build leaves out texts that no page uses.
- **To prove**: The test that builds the web app shows that no `email_` text reaches the browser.

## 8. Limits for each connection

- **Decision**: One small counter of our own with sliding windows, which asks `TimeProvider` for the time. It has one group each for login attempts, sign-ups and email requests. The two limits of emails to one address, for resets and for all others, use the same counter inside the email code. All counters are in memory, and entries whose window has passed are removed.
- **Rationale**: One API process is planned, so shared counters are not needed. After a restart the counters start again, which is acceptable because the login lock is in the database.
- **Changed on 2026-12-26**: The plan was to use .NET's own sliding window limiter. In .NET 10 its options accept no clock, so no test could check what happens after 15 minutes or an hour. A counter that keeps the time of each request also knows exactly when the next one is allowed, for `retryAfter`. ASP.NET Core's rate limiting middleware may still call it, if that is simpler than an endpoint filter.
- **Changed on 2026-12-29**: Old entries were removed only by the next request that reached the same counter. On a quiet server, an address could stay in memory for days, although the privacy policy says about an hour. A background service now also removes them every minute, so an entry stays for its window and at most about a minute more. One place, `Limits`, makes all limits, so that the service cannot miss one. A timer in each window was the alternative, but it needs its own clean stop, and an error in it would end the API.
- **Details**:
  - A refused request gets status 429. The middleware's default is 503.
  - A refused request does not count, so the wait does not get longer.
  - A request with fields that break a rule of the request model does not count, so that typing mistakes do not lock anyone out. A request that gets past these rules counts, also when the display name is `taken`.
  - An email that could not be sent after all tries keeps its place in the limit for its address. Asking for a new confirmation email for a confirmed account leads to no email, so it takes no place. For this reason, sign-ups have a counter of their own (plan.md, "Limits of emails to one address"). The two limits of emails above became three on 2026-12-26.
  - An IPv6 connection counts by its first 64 bits, because one home usually has that whole range.
  - .NET 10 calls the setting for trusted networks `KnownIPNetworks`. The documentation page still shows the old name, which is marked as obsolete.
- **Sources**: [Rate limiting](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0), [Proxies](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

## 9. The visitor's address

- **Decision**: The web server passes the visitor's IP address to the API in `X-Forwarded-For`. The API accepts that header only from trusted addresses, by default only from the same computer. If the header has several addresses, only the last one counts, because the trusted server added it.
- **Rationale**: All requests reach the API through the web server, so without this every player would share one limit.
- **Later**: The first deployment has to set `ADDRESS_HEADER` and `XFF_DEPTH` for its proxy, and the API's trusted network. Otherwise all players share one limit, or visitors can fake their address.
- **Sources**: [adapter-node](https://svelte.dev/docs/kit/adapter-node)

## 10. Forms

- **Decision**: SvelteKit form actions, sent by `POST`, so that a secret is never in an address, also when a form is sent before the scripts have loaded. TanStack Form 1.33.6 (MIT) adds checks while typing, with the generated Zod rules.
- **Rationale**: With form actions, the web server talks to the API and the session key never reaches page scripts (FR-012). SvelteKit recommends remote functions for new work, but they are still experimental. The constitution names TanStack for forms.
- **Proved with `/sign-up` on 2026-12-27**: They work well together, so the fallback is not needed. TanStack's guide for Svelte says nothing about form actions, server errors or use without JavaScript, so most of this comes from its source, version 1.33.6. An update of the package needs a look at `action-form.test.ts` and the browser tests. `createActionForm` in `apps/web/src/lib/action-form.svelte.ts` hides all of it from the pages:
  - **Sending**: SvelteKit's `enhance` waits for our function, which lets TanStack check all fields and cancels if one is wrong. TanStack sends nothing itself. `canSubmitWhenInvalid` is on, because otherwise the first try checks nothing when one field already has an error.
  - **When a field is checked**: TanStack's own logic drops the errors of the server in all fields as soon as one field changes, or when a field is left without a change. The option `validationLogic` replaces it with the rules of plan.md.
  - **Errors of the server**: They go into `onServer` of each field with `setFieldMeta`. This also works while the server makes the page.
  - **Text typed before the scripts have loaded**: TanStack's fields for Svelte notice changes only after the page has started, and emptied the inputs. Our helper reads TanStack's store itself.
  - **Spreading into a component**: `{...form.controls.email}` is always the same object with getters. With a new object for each change, Svelte resets the component's own values that nobody bound, and the password field forgot its input and stayed readable while sending.
  - **The mouse**: An error that appears when a field is left moves the button while the mouse is pressed, and the click is lost. The check waits until the mouse is released.
  - **Zod and the security policy**: Zod tries to create code when a rule for an object is made. The browser blocks and reports this, so `@lights-out/api-client/rules` turns it off (`jitless`).
  - **Lost connection to the web server**: SvelteKit would show the error page. The form shows a message instead and keeps everything, also the password.
  - **A form that stays on its page after a success**, such as `/confirm-email/new`: SvelteKit moves the focus to the start of the page. The form gives it back and announces `doneText`. If something else takes the place of the form, the focus moves to the `h1`.
  - **Size**: `/sign-up` has 90 KB of JavaScript with its plain look. The limit is 150 KB, and `/status` has 53 KB.
- **Alternatives considered**: Plain forms with only the server's checks are simpler and would meet the spec. That needs an exception to the constitution, so it is the fallback if the first form shows problems.
- **Sources**: [Form actions](https://svelte.dev/docs/kit/form-actions), [Remote functions](https://svelte.dev/docs/kit/remote-functions), [TanStack Form validation](https://tanstack.com/form/latest/docs/framework/svelte/guides/validation)

## 11. Requests from other websites

- **Decision**: SvelteKit's own origin check protects the forms. The session cookie is `HttpOnly` and `SameSite=Lax`, and over HTTPS also `Secure` with the name prefix `__Host-`. The API accepts only JSON bodies.
- **Detail**: SvelteKit skips the origin check during development, so its test runs against the production build.
- **Sources**: [SvelteKit configuration](https://svelte.dev/docs/kit/configuration), [Set-Cookie](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Set-Cookie)

## 12. Browser protection

- **Decision**: SvelteKit creates the content security policy with a new random value (nonce) for each page. `hooks.server.ts` adds the other headers to every answer that passes through it, and a strict policy to those that have none. The values are in [contracts/web.md](./contracts/web.md).
- **Details**:
  - **Referrer**: `same-origin`. OWASP suggests `no-referrer` for reset pages, but browsers then send `Origin: null` with a form, and SvelteKit would refuse our own forms. `same-origin` also sends nothing to other websites.
  - **Styles**: Style attributes are allowed, because `app.html` and SvelteKit itself use them. Scripts have no such exception.
  - **The plain error page**: SvelteKit makes it without a policy, so the hook adds one.
  - **Not covered**: Files that the Node server sends directly, such as scripts, fonts and licence texts, do not pass through the hook. They are not pages. The first deployment can add headers to them in its proxy.
  - **Also not covered**: SvelteKit gives some answers before the hook runs, such as the empty redirect for an address with a slash at the end, and the short plain text for a form sent from another website or an unknown file under `/_app`. They are not pages either, and have nothing to run or to click. Redirects of our own code do pass through the hook.
  - **An error in the hook itself**: SvelteKit then makes its plain error page after the hook, without our headers. Errors in pages and in their data are caught before that, so their error pages are protected.
  - **`bluetooth`**: Chromium on Linux writes a warning that it does not know this name. It blocks nothing, and browsers that know the name follow it.
- **Sources**: [SvelteKit configuration](https://svelte.dev/docs/kit/configuration), [Hooks](https://svelte.dev/docs/kit/hooks), [Referrer-Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Referrer-Policy), [Permissions-Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Permissions-Policy)

## 13. Common passwords

- **Decision**: The entries with at least 12 characters from `xato-net-10-million-passwords-1000000.txt` in SecLists 2026.2 (MIT). That is about 46,000 of 1,000,000. The API's build includes the file, and upper and lower case are ignored.
- **Rationale**: Shorter passwords are refused anyway. The file works offline and sends nothing to anyone.
- **Alternatives considered**: The list of the British NCSC has only 1,212 entries that are long enough. The Have I Been Pwned service knows far more passwords, but login would depend on another website.
- **Sources**: [SecLists](https://github.com/danielmiessler/SecLists/tree/2026.2/Passwords/Common-Credentials)

## 14. Email in browser tests

- **Decision**: The test copy of the app starts its own Mailpit. Docker chooses its two ports, and the start script asks Docker for them.
- **Rationale**: Each checkout has a block of ten ports and only one is free. Larger blocks would change the ports of every existing checkout.
- **Proved on 2026-12-26** with Docker Compose 5.8.1 and the unchanged `compose.yaml`:
  - With `SMTP_PORT=0` and `MAIL_WEB_PORT=0`, Mailpit starts, and Docker gives each port a free number on `127.0.0.1`. An email sent to the first one appears on the page at the second one.
  - `docker compose port mailpit 1025` and `docker compose port mailpit 8025` say the addresses, but only while Mailpit runs.
  - Stopping and starting it gives new ports and an empty mailbox. The start script therefore asks at each start.
