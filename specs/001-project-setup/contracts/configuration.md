# Contract: Configuration

## Files

| File | In git | Copied to worktrees | Holds |
|---|---|---|---|
| `.env.example` | Yes | Through git | Every shared setting with a safe local value |
| `.env` | No | Yes | Local settings; setup creates it from the example if missing |
| `.env.local` | No | Yes | Personal secrets, optional |
| `.instance.env` | No | **No** | Ports and names of this checkout, written by setup |

Values are used in this order, first match wins:

1. Real environment variables, such as those set by CI
2. `.instance.env`
3. `.env.local`
4. `.env`

The project's scripts read the files and pass the values to each program. Setup never overwrites an existing file.

## Shared settings

| Setting | Used by | Meaning |
|---|---|---|
| `PRODUCT_NAME` | web, API | Product name |
| `PRODUCT_DOMAIN` | web, API | Domain; `localhost` in the example, because the real one is not confirmed |
| `SUPPORT_EMAIL` | web, API | Support address |
| `POSTGRES_USER`, `POSTGRES_PASSWORD` | API, Compose | Local database login, not a real secret |
| `ENABLE_TEST_LANGUAGE` | web | Allows `en-XA`; false in the example, true on the main browser test server and false on the second one |

These are optional, so an older `.env` keeps working. A limit is a whole number of at least 1.

| Setting | Used by | Default | Meaning |
|---|---|---|---|
| `LIMIT_LOGINS` | API | 30 | Login attempts from one connection in 15 minutes, together with confirmations and with the current password that a player enters to change the password or delete the account |
| `LIMIT_SIGN_UPS` | API | 10 | Sign-ups from one connection in one hour |
| `LIMIT_EMAIL_REQUESTS` | API | 10 | Requests for a confirmation or reset email from one connection in one hour |
| `LIMIT_RESET_EMAILS_PER_ADDRESS` | API | 3 | Emails to one address in one hour after password reset requests, also "Finish signing up" |
| `LIMIT_OTHER_EMAILS_PER_ADDRESS` | API | 3 | Emails to one address in one hour after sign-ups, and the same number again after requests for a new confirmation link. The notice of a changed password has no limit. |
| `LIMIT_NAME_CHANGES` | API | 10 | Tries to change the display name of one account in one hour |
| `TRUSTED_NETWORK` | API | None | A network, besides this computer, that may tell the API the visitor's address, such as `172.16.0.0/12` |

The browser tests always use the default limits.

## Settings for each checkout

| Setting | Main checkout or clone | Worktree, or `INSTANCE_PORT_BASE` is set |
|---|---|---|
| `INSTANCE_NAME` | `lights-out-` and 8 characters made from the path | The same rule |
| `WEB_PORT` | 5173 | base + 0 |
| `API_PORT` | 5080 | base + 1 |
| `POSTGRES_PORT` | 54320 | base + 2 |
| `SMTP_PORT` | 10250 | base + 3 |
| `MAIL_WEB_PORT` | 8025 | base + 4 |
| `TEST_WEB_PORT` | 5174 | base + 5 |
| `TEST_API_PORT` | 5081 | base + 6 |
| `TEST_POSTGRES_PORT` | 54321 | base + 7 |
| `TEST_OFFLINE_WEB_PORT` | 5175 | base + 8 |
| `POSTGRES_DB` | `lights_out_` and the same 8 characters | The same rule |

- Names always come from the path. Two copies, including two plain clones, therefore never share containers or data, even when one of them is stopped.
- A folder copied after setup, for example with `cp -r`, has the same `.instance.env` and so shares the containers and data of the original: delete `.instance.env` in the copy, then run setup.
- `base` is a multiple of 10 from 20000 to 29990. `INSTANCE_PORT_BASE` in the real environment chooses it during setup instead, for example for a second clone or a test, and may be from 10000 to 29990.
- If one of the main checkout's ports is in use during setup, setup chooses a block for it, as for a worktree.
- Setup skips a block that another worktree has or that is in use.
- `INSTANCE_NAME` is the Compose project name, so containers, networks and data are separate. Browser tests use the same name with `-test` added.
- The Mailpit of the browser tests has no setting for its ports. Docker chooses them at each start, and the tests get the address of its page as `TEST_MAIL_URL`.
- The web servers of the browser tests take the visitor's address from the header `X-Forwarded-For`, so that each test can use its own.
- The web app, the API and the local services listen only on `127.0.0.1`.
- The 8 characters are lower case letters or digits.

## Values made from the settings

The project's scripts make `API_INTERNAL_URL`, `SMTP_URL`, `WEB_URL`, the database connection string `ConnectionStrings__Database` and `APP_VERSION`. The version comes from the root `package.json`. The API does not start without the last four.

`SMTP_URL` starts with `smtp://` or `smtps://` and may have a user name and password, URL-encoded. With `smtp://` and a user name, the API sends nothing unless the server offers encryption with STARTTLS, so production should use `smtps://` or a server with STARTTLS.

`WEB_URL` is the address that players use, without a path or a slash at its end: `http://localhost:<WEB_PORT>` in development, and `http://127.0.0.1:<port>` for each web server of the browser tests, which also gets it as `ORIGIN`. The API uses it for email links and to decide whether the cookie is secure. The web app uses it for the header that requires HTTPS.

`PRODUCT_NAME`, `SUPPORT_EMAIL` and `APP_VERSION` are public in the web app: every browser receives them. All other settings stay on the server. None is fixed in the build, so the same build runs in every environment.

## When something is wrong

Setup checks tools and versions. Start also checks that Docker runs, the settings and the ports.

- Node 26, pnpm 12 and the .NET 10 SDK are needed, in any release of those versions. For git, Vite+ and Docker, only their presence is checked.
- `ENABLE_TEST_LANGUAGE` is `true` or `false`, `SUPPORT_EMAIL` is an email address, ports are whole numbers, and `TRUSTED_NETWORK` is a network with the length of its prefix. An optional setting that is there must have a value.
- A port held by this checkout's own services does not count as in use.
- A port is in use when another program has it on `127.0.0.1` or on `::1`, because a browser may look up `localhost` as either. A computer without IPv6 checks only `127.0.0.1`.
- PostgreSQL keeps the login it was first started with. `db:reset` therefore replaces the whole storage of this checkout's development database, so it also works after the login in `.env` has changed.
- Ctrl+C at any moment, also during these checks, stops without reporting a problem. Another program that is running, such as the .NET build, may still print its own last lines.
- No setting's value is printed, also when it contains characters that Compose treats specially, such as `$`.

If something is wrong, nothing starts, the exit code is not 0, and the message says what to do:

| Problem | The message contains |
|---|---|
| Missing tool, or wrong version | Its name and the version needed |
| Docker is not running | That Docker must be started |
| Missing or invalid setting | Its name and the file to change, never its value |
| Port in use | The port, the setting's name and `.instance.env` |
| The database does not accept the login | `POSTGRES_USER`, `POSTGRES_PASSWORD` and `.env`, never a value; that the old login can be put back, or `vp run db:reset` makes a new database and deletes the data |
| Setup has not been run | The setup command |
