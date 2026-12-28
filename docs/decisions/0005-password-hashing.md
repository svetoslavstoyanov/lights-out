# 0005: Passwords are hashed with Argon2id

**Date**: 2026-12-26 | **Status**: Accepted

## Context

The database holds a hash of each password. If someone steals the database, each guess should cost them as much as possible. At the same time, 95% of logins must get an answer within 1 second when 50 players log in together (SC-002).

ASP.NET Core Identity hashes with PBKDF2 by default. Its 100,000 rounds are fewer than OWASP advises, and the advised 220,000 rounds were too slow for 50 logins in our measurement. The numbers are in [research.md](../../specs/002-accounts/research.md), section 3.

## Decision

- **Method**: Argon2id with 19 MiB of memory, 2 passes and 1 lane, through `NSec.Cryptography`, which uses libsodium. Each password has its own random salt of 16 bytes, and the hash has 32 bytes.
- **Stored text**: the usual text form of Argon2 hashes, `$argon2id$v=19$m=19456,t=2,p=1$<salt>$<hash>`. It names the method and its settings.
- **Changed settings**: a hash is always checked with the settings in its own text. If they are not today's, the right password gives `SuccessRehashNeeded`, and the login then stores a new hash.
- **Damaged text** accepts no password and causes no error. Settings of 1 GiB or more, or of 100 passes or more, count as damaged, so that they cannot use up the server's memory.
- **At most as many hashes at once as the computer has processors.** All others wait for a place.
- **Waiting holds no thread.** Endpoints call `HashAsync` and `VerifyAsync` of `Argon2idHasher`.

## Reasons

- **Argon2id with these settings** is [OWASP's first choice](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html), with its minimum values. It needs memory for each guess, which makes guessing on graphics cards expensive. PBKDF2 needs almost none.
- **NSec** wraps a well-known library and has a small API. NSec supports only 1 lane.
- **A limit on hashes** keeps the memory at about 150 MB on 8 processors, instead of almost 1 GB for 50 logins. More hashes at once than processors would not be faster.
- **Not Identity's interface `IPasswordHasher`.** It is synchronous, so each waiting login would hold a thread of the pool that serves all requests. .NET adds threads to that pool slowly, so 50 waiting logins could stop every other request. Waiting with `await` gives the thread back.
- **Not a set of threads only for hashing.** The caller of Identity's interface would still wait and hold its own thread.

## Consequences

- Of Identity, we use the tables and the form in which names and addresses are compared, but not `UserManager`. `AddIdentityCore` would add it together with Identity's own PBKDF2 hasher, so we do not call it, and code that asks for `UserManager` fails at once. A feature that needs `UserManager` must also give it our hasher. The test `IdentityHasNoHasherOfItsOwn` fails until someone has thought about this.
- One hash and one check cost the same. A login with an unknown address calls `HashAsync` and ignores the result, so that it takes as long as one with a known address.
- To raise the settings, change the two numbers in `Argon2idHasher.cs`. Old hashes keep working and are replaced at the next login. Raising memory or passes makes logins slower, so check SC-002 again. Until an account has its new hash, a wrong password for it takes the time of the old settings, but an unknown address takes the time of the new ones. That can show that the account exists, so solve this before raising them.
- To change the method, `Argon2idHasher` must still read the old text until no such hash is left.
- The places are per process. Two copies of the API on one computer would use twice the memory.
