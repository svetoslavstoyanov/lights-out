# 0004: Sessions are random keys in the database

**Date**: 2026-12-27 | **Status**: Accepted

## Context

A player logs in with an email address and a password, and stays logged in for 24 hours without activity, or for 14 days with "Stay logged in". Logging out and resetting the password must end sessions at once, in every tab (FR-008, FR-013). Page scripts must not be able to read the key (FR-012).

ASP.NET Core has its own login cookie, which holds the whole login. The comparison is in [research.md](../../specs/002-accounts/research.md), section 2.

## Decision

- **Key**: 256 random bits as 43 letters, new for every login and after every change of the password. The cookie holds the key, and the table `Sessions` only its SHA-256. A key in any other form is no session.
- **Cookie**: `__Host-session` when `WEB_URL` starts with `https:`, otherwise `session`. The API accepts only the name that belongs to its `WEB_URL`. The parts are in [web.md](../../specs/002-accounts/contracts/web.md), and `SessionCookie.cs` is the only place that knows them.
- **Lookup**: an authentication handler of ASP.NET Core reads the session for every endpoint that needs one. Public endpoints do not look for it, so they are no activity and also work without the database. The one exception is `getSession`, below.
- **Activity** is written only when the last one is more than one minute old.
- **Reading without activity**: one public endpoint, `getSession`, reads the session to tell the header whether the visitor is logged in. It writes nothing, so it does not keep a session alive. The parts are in [session-check.md](../../specs/005-redesign/contracts/session-check.md).
- **End**: a session ends when its row is deleted or its time without activity has passed. The hourly cleanup deletes ended rows with the same times as the lookup.

## Reasons

- **A row in the database** can be deleted. A login that is wholly inside a cookie, as with ASP.NET Core's cookie or JSON Web Tokens, keeps working when someone has a copy of it.
- **SHA-256 without salt**, unlike a password. Nobody can guess 256 random bits, so a slow hash would only cost time on every request.
- **The text of the key is hashed**, not the bytes in it. Several texts in base64url stand for the same bytes, and only the one we gave should work.
- **The `__Host-` prefix** makes browsers refuse a cookie that another website under the same domain sets, or that comes without HTTPS. The API reads the name with its exact case, because older browsers do not check the prefix in another case.
- **At most one write a minute** keeps reading a page cheap. A session can therefore end up to one minute early.
- **A new key after a password change**, although the session goes on for the player with the same "Stay logged in" choice. The change deletes all sessions of the account and starts one for this browser. Someone who has copied the key of this browser would otherwise stay logged in after the change that should lock them out. OWASP asks for it too: [research.md](../../specs/003-profile-account-deletion/research.md) of 003, section 2.
- **No index on the last activity.** Only the cleanup would use it, and every write of an activity would have to change it. The index on the account is for deleting all sessions of a player.

## At the same moment

- Activity is one update with its condition. It never adds a row, so a session that was just deleted does not come back. A request that found the session before its deletion still gets its answer.
- Whoever needs the row of an account and its sessions locks the account first, with `AccountLock`.
- Logging out follows the same order: it locks the account with `FOR KEY SHARE`, then deletes its session and adds the record. The record names the account, so it needs this lock anyway. If it came after the session, a logout and a [deletion of the account](./0006-account-deletion.md) could wait for each other in a circle. The lock is the weakest one, so other logouts and logins do not wait for it.
- A password change first looks for the session of its browser, after locking the account. If a logout has ended it meanwhile, nothing changes and the answer is `not_logged_in`, so that the logout is not undone.
- The cleanup leaves rows that are being changed for its next run. A password reset or change deletes several sessions too, and the two could otherwise wait for each other in a circle.

## Consequences

- If the answer to a password change is lost on its way, the browser has an old key. The player logs in with the new password.
- Every private request reads the database once more. Without the database, it fails with `internal_error`.
- Someone who only reads public pages can be logged out.
- If `WEB_URL` changes between HTTP and HTTPS, all players have to log in again.
- A mobile app can send the same kind of key in a header. The handler then reads it from there too.
