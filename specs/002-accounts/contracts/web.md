# Contract: Pages, Cookie and Headers

## Pages

| Address | Shows | After success |
|---|---|---|
| `/sign-up` | Email, password, display name, age, terms and privacy policy | `/sign-up/sent` |
| `/sign-up/sent` | That an email is on its way, the same for every address | |
| `/confirm-email?token=…` | The password field and a button, or why the link does not work with a way to get a new one | `/log-in?done=confirmed` |
| `/confirm-email/new` | Email, to ask for a new confirmation link | The same page with a message |
| `/log-in` | Email, password and "Stay logged in" | The address in `next`, or `/account` without one |
| `/account` | Display name, email and "Log out". Private. | Log out leads to `/` |
| `/forgot-password` | Email, to ask for a reset link | The same page with a message |
| `/reset-password?token=…` | The new password, or why the link does not work with a way to get a new one | `/log-in?done=reset` |
| `/terms`, `/privacy` | The drafts, with their version | |

- Every form is sent by `POST`, so that a password or another secret never ends up in an address, also when a form is sent before the page's scripts have loaded.
- A failed form keeps everything except passwords. If the terms or privacy policy have changed meanwhile, it also clears their check mark, because the visitor has not accepted the new version.
- `/account` without a valid session leads to `/log-in?next=/account`.
- `next` is used only when it is an address of this website. Any other `next` leads to `/`. Without `next`, or with an empty one, the player goes to `/account`, also right after confirming.
- An address of this website in `next` starts with one `/` and is only a path, with or without a query. A full address with `https:` leads to `/`, even one of our own.
- `next` and `done` stay in the address of `/log-in` after a failed try.
- When the API cannot be reached, `/account` shows the error page of 001, with or without a session.
- The header has a link to `/account` on every page. It is the same for everyone, because the layout must work without the server. A visitor who is not logged in arrives at the login page.
- Logging out when the session has already ended, for example in a second tab, also removes the cookie and leads to `/`, without an error.
- The footer gets links to `/terms` and `/privacy`.
- Pages with forms, tokens or account data are sent with `Cache-Control: no-store`. So is every answer to a sent form.

## Session cookie

| Part | Over HTTPS | Local, without HTTPS |
|---|---|---|
| Name | `__Host-session` | `session` |
| `Secure` | Yes | No |
| `HttpOnly`, `SameSite=Lax`, `Path=/` | Yes | Yes |
| Lifetime | Until the browser closes, or 400 days with "Stay logged in" | The same |

- 400 days is only how long the browser keeps the cookie. The server ends the session after 14 days without activity, or after 24 hours without "Stay logged in".
- The API sets the cookie. The web server passes it on to the browser, and sends only this cookie back to the API.
- The key never appears in a page, an address, a log or a JSON answer.

## Headers of every page

| Header | Value |
|---|---|
| `Content-Security-Policy` | See below |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `same-origin` |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=(), hid=(), midi=(), display-capture=()` |
| `Strict-Transport-Security` | `max-age=31536000`, only when `WEB_URL` starts with `https:` |

| Policy part | Value |
|---|---|
| `default-src`, `connect-src`, `font-src`, `form-action`, `style-src` | `'self'` |
| `script-src` | `'self'` and a new nonce for each page |
| `style-src-attr` | `'unsafe-inline'` |
| `img-src` | `'self' data:` |
| `object-src`, `base-uri`, `frame-ancestors` | `'none'` |

- An answer without a policy of SvelteKit, such as its plain error page or a redirect of our own code, gets `default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`.
- Not covered are files that the Node server sends directly, and the few answers that SvelteKit gives outside our code. See [research.md](../research.md), section 12.
- A later feature that needs a device, such as a game controller, allows it in its own plan. The game controller is not blocked now.

## Emails

Plain text, in the language of the account. The sender is the product name with `SUPPORT_EMAIL`, so answers reach support. Each one shows the product name, domain and support address.

| Email | When | Link |
|---|---|---|
| Confirm your email address | Sign-up, or a new link was asked for | `/confirm-email`, 24 hours |
| You already have an account | Sign-up with a confirmed address | `/log-in` and `/forgot-password` |
| Reset your password | A reset was asked for, for a confirmed account | `/reset-password`, 1 hour |
| Finish signing up | A reset was asked for, for an unconfirmed account | `/sign-up` |
| Your password was changed | After a reset | `/forgot-password` |
