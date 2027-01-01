# Dropped test cases

For FR-011. Places are as in [security-coverage.md](security-coverage.md).

## In short

Most removed cases are still covered by another test. These groups are not, and a later spec may bring them back:

- **Two requests at the same moment**: rare pairs, such as a deletion with a reset, or the cleanup with a change.
- **Emails that fail or wait**: older links after a failed email, and places in the limits for later tries.
- **Details of links and the login lock**: what a used link says after its time, and new attempts after a lock on the confirmation page.
- **Pages**: accessibility, small screens and the test language in states such as locked, sending or expired; whole journeys with only the keyboard; fonts and icons.
- **Forms sent before the scripts of the page have loaded.**
- **Commands**: messages for a missing tool or a stopped Docker, changed logins, and special cases of the hooks.

No rule of [security-coverage.md](security-coverage.md) is among them.

## How to read the lists

The parts are in the order of the work. "The same test with JavaScript" in T004 is the test of that time: if T024 removed or merged it, T024 says what covers the case now.

## T004: runs without JavaScript (FR-003)

All are browser tests in `tests/e2e/browser/`. Without JavaScript, the web server renders the page, checks the fields and redirects. The app no longer promises this.

### account-deletion-accessibility.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| SC-004 a player deletes the account with only the keyboard | 003 SC-004 | the same test with JavaScript |

### account-deletion.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US1-AS1 the account page ends with a link to delete the account | 003 US1-AS1 | the same test with JavaScript |
| US1-AS1 the page says what is removed and kept and that it cannot be undone, and asks for the password | 003 US1-AS1 | the same test with JavaScript |
| US1-AS1 without a session, the page asks to log in and leads back | 003 US1-AS1 | the same test with JavaScript |
| US1-AS2 US1-AS4 the right password deletes the account, ends every session and no old session works | 003 US1-AS2 US1-AS4 | the same test with JavaScript |
| US1-AS2 the final email names the product and the support address, and has no link and no display name | 003 US1-AS2 | the same test with JavaScript |
| US1-AS3 a wrong password deletes nothing and is shown at its field | 003 US1-AS3 | the same test with JavaScript |
| US1-AS3 an empty or too long password deletes nothing and is shown at its field | 003 US1-AS3 | the same test with JavaScript |
| US1-AS3 wrong passwords start the lock, the player stays logged in, and a reset ends it | 003 US1-AS3 | the same test with JavaScript |
| US1-AS3 a lock that someone else caused refuses the deletion | 003 US1-AS3 | the same test with JavaScript |
| US1-AS3 over the limit of password entries from one connection, the page says when to try again | 003 US1-AS3 | the same test with JavaScript |
| US1-AS4 the old password and the old email links of a deleted account do not work | 003 US1-AS4 | the same test with JavaScript |
| US1-AS5 the email address and display name of a deleted account work for a new sign-up | 003 US1-AS5 | the same test with JavaScript |
| US1-AS2 a second tab cannot delete again and is asked to log in | 003 US1-AS2 | the same test with JavaScript |
| US1-AS2 logged out in another tab while the form was open, nothing is deleted | 003 US1-AS2 | the same test with JavaScript |
| US1-AS2 a session that was ended elsewhere while the form was open deletes nothing | 003 US1-AS2 | the same test with JavaScript |
| US1-AS2 a deletion that fails part way deletes nothing, sends nothing and can be tried again | 003 US1-AS2 | the same test with JavaScript |
| US1-AS2 /account-deleted needs no session and is the same for everyone | 003 US1-AS2 | the same test with JavaScript |

### display-name.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US3-AS1 a free name is saved and shown everywhere in place of the old one | 003 US3-AS1 | the same test with JavaScript |
| US3-AS2 US3-AS3 a taken, reserved or invalid name is refused at the field and stays typed, and without a session nothing changes | 003 US3-AS2 US3-AS3 | the same test with JavaScript |

### password-change.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US2-AS1 the change keeps this browser logged in without 'Stay logged in', ends all other sessions and tells the player by email | 003 US2-AS1 | with JavaScript only with 'Stay logged in'; both lifetimes: `A/PasswordChangeTests.cs: US2AS1TheSessionGoesOnWithANewKey` |
| US2-AS2 US2-AS3 a wrong current password or a new one that breaks the rules is shown at its field and changes nothing | 003 US2-AS2 US2-AS3 | the same test with JavaScript; the server's rules: `A/PasswordChangeTests.cs: US2AS3AFieldThatBreaksTheRulesIsRefused` |

### us1-sign-up.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US1-AS1 the sign-up page has its texts and fields | 002 US1-AS1 | the same test with JavaScript |
| US1-AS1 valid details lead to 'Check your email', and a confirmation email is sent | 002 US1-AS1 | the same test with JavaScript |
| US1-AS1 reloading and going back send nothing twice and show no password | 002 US1-AS1 | the same test with JavaScript |
| US1-AS2 the link and the password confirm the account, and lead to log in | 002 US1-AS2 | the same test with JavaScript |
| US1-AS2 the log-in page says nothing about confirming when the visitor just opens it | 002 US1-AS2 | the same test with JavaScript |
| US1-AS3 an address with a confirmed account gets the same page, and its owner an email | 002 US1-AS3 | the same test with JavaScript |
| US1-AS4 a used link says so and offers to log in or to get a new one | 002 US1-AS4 | the same test with JavaScript |
| US1-AS4 a link that is used while its page is open says so after sending | 002 US1-AS4 | the same test with JavaScript |
| US1-AS4 an expired link says so, and a new one can be asked for | 002 US1-AS4 | the same test with JavaScript |
| US1-AS4 an incomplete, missing or too long link offers a new one or a new sign-up | 002 US1-AS4 | the same test with JavaScript |
| US1-AS4 asking for a new link sends one, and the older link says that it was replaced | 002 US1-AS4 | the same test with JavaScript |
| US1-AS4 asking for a new link says the same for every address | 002 US1-AS4 | the same test with JavaScript |
| US1-AS5 a wrong address for a new link is shown at its field and stays | 002 US1-AS5 | the same test with JavaScript; web server: `W/routes/confirm-email/new/page.server.test.ts: finds a wrong address without the API: %j` |
| US1-AS5 wrong details are shown at their fields, and what was typed stays | 002 US1-AS5 | the same test with JavaScript; web server's checks: `W/routes/sign-up/page.server.test.ts: finds wrong details without the API, and keeps what was typed` |
| US1-AS5 an empty form asks for every field | 002 US1-AS5 | the same test with JavaScript |
| US1-AS5 an address without a dot after the @ is refused by both forms | 002 US1-AS5 | the same test with JavaScript; the rule of the web app: `W/lib/forms.test.ts: shows every rule that a field breaks, each once` |
| US1-AS5 a taken display name is shown at its field, and only the password is lost | 002 US1-AS5 | the same test with JavaScript |
| US1-AS5 a password that is too common is shown at the password | 002 US1-AS5 | the same test with JavaScript |
| US1-AS5 terms that changed meanwhile must be accepted again | 002 US1-AS5 | the same test with JavaScript |
| US1-AS5 when the service cannot be reached, what was typed stays | 002 US1-AS5 | the same test with JavaScript |
| US1-AS6 signing up again replaces the details and the link | 002 US1-AS6 | the same test with JavaScript |
| US1-AS6 signing up again with the same details works | 002 US1-AS6 | the same test with JavaScript |
| US1-AS7 a wrong password explains what to do, and the link still works | 002 US1-AS7 | the same test with JavaScript |
| US1-AS7 after 5 wrong passwords the right one is refused too | 002 US1-AS7 | the same test with JavaScript |
| FR-016 the terms and privacy policy can be read without an account | 002 FR-016 | the same test with JavaScript |
| FR-016 the links of the sign-up form open a new tab, and what was typed stays | 002 FR-016 | the same test with JavaScript |

### us2-log-in.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US2-AS1 the login page has its fields, texts and link | 002 US2-AS1 | the same test with JavaScript |
| US2-AS1 the right details without a return address lead to the account page | 002 US2-AS1 | the same test with JavaScript |
| US1-AS2 US2-AS1 a player can log in right after confirming, and gets to the account page | 002 US1-AS2 US2-AS1 | the same test with JavaScript |
| US2-AS1 the email address counts in capital letters and with spaces around it | 002 US2-AS1 | the same test with JavaScript |
| US2-AS1 the player goes back to the page in the return address, with its query | 002 US2-AS1 | the same test with JavaScript |
| US2-AS2 US2-AS3 wrong details and an unconfirmed account get the same message, link and title | 002 US2-AS2 US2-AS3 | the same test with JavaScript |
| US2-AS3 the message of a failed login leads to a new confirmation link | 002 US2-AS3 | the same test with JavaScript |
| US2-AS2 missing and wrong fields are shown at their fields, and the address stays | 002 US2-AS2 | the same test with JavaScript; web server's checks: `W/routes/log-in/page.server.test.ts: finds missing and wrong fields without the API` |
| US2-AS2 a short password with other letters is sent and is only wrong | 002 US2-AS2 | the same test with JavaScript |
| US2-AS1 a failed try keeps the return address, and the right password then follows it | 002 US2-AS1 | the same test with JavaScript |
| US2-AS2 a failed try keeps `done` in the address and takes its message away | 002 US2-AS2 | the same test with JavaScript |
| US2-AS6 the account page sends a visitor to log in and then shows it | 002 US2-AS6 | the same test with JavaScript |
| US2-AS6 after confirming, only that message shows, also on the way to the account | 002 US2-AS6 | the same test with JavaScript |
| FR-014 FR-015 the account page shows the player's own name and address, and nothing else | 002 FR-014 FR-015 | the same test with JavaScript |
| US2-AS1 a player who is logged in gets the same login form | 002 US2-AS1 | the same test with JavaScript |
| US2-AS4 with 'Stay logged in' a reopened browser is still logged in | 002 US2-AS4 | the same test with JavaScript |
| US2-AS8 FR-008 without 'Stay logged in' a reopened browser has to log in again | 002 US2-AS8 FR-008 | the same test with JavaScript |
| US2-AS5 logging out leads to the home page and ends the session on the server | 002 US2-AS5 | the same test with JavaScript |
| US2-AS5 after logging out, a second tab has to log in again | 002 US2-AS5 | the same test with JavaScript |
| US2-AS5 logging out again in a second tab leads to the home page without an error | 002 US2-AS5 | the same test with JavaScript |
| US2-AS5 logging out with the cookie of an ended session removes the cookie | 002 US2-AS5 | the same test with JavaScript |
| US2-AS5 the back button after logging out does not show the account again | 002 US2-AS5 | the same test with JavaScript |
| US2-AS8 an open page whose session has ended asks to log in at the next click | 002 US2-AS8 | the same test with JavaScript |
| US2-AS6 the header link 'Account' leads a visitor to log in and a player to the account | 002 US2-AS6 | the same test with JavaScript |
| US2-AS7 after 5 failed logins the right password is refused too, for every address | 002 US2-AS7 | the same test with JavaScript |
| FR-010 after 30 logins from one connection, the page says when to try again | 002 FR-010 | the same test with JavaScript |
| US2-AS1 when the service cannot be reached, the page opens and keeps what was typed | 002 US2-AS1 | the same test with JavaScript |
| US2-AS6 when the service cannot be reached, the account page shows the error page | 002 US2-AS6 | the same test with JavaScript |
| US2-AS6 after a failed login, 'Account' in the header takes the error away | 002 US2-AS6 | the same test with JavaScript |
| US2-AS1 US2-AS5 after logging out and going back, the player can log in again | 002 US2-AS1 US2-AS5 | the same test with JavaScript |
| FR-014 a second player in the same browser never sees the first player's account | 002 FR-014 | the same test with JavaScript |

### us3-reset.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| US3-AS1 the page to ask for a reset has its field and texts | 002 US3-AS1 | the same test with JavaScript |
| US3-AS1 after sending, the page says what happens and keeps the address | 002 US3-AS1 | the same test with JavaScript |
| US3-AS1 US3-AS4 SC-004 a confirmed, an unconfirmed, a locked and an unknown address get the same page | 002 US3-AS1 US3-AS4 SC-004 | the same test with JavaScript |
| US3-AS4 only a confirmed account gets a reset link, and an unconfirmed one stays as it was | 002 US3-AS4 | the same test with JavaScript |
| US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email | 002 US3-AS2 US3-AS3 | the same test with JavaScript |
| US3-AS2 after a reset, neither the Account link nor the back button shows the account | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a reset logs the player out everywhere, also in a second browser | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 the locked message leads to the reset, which ends the lock | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 the page of a reset link has its field, hint and texts, and opening it uses nothing | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a refused new password is named at the field, and the link still works | 002 US3-AS2 | the same test with JavaScript; the server's rules: `A/PasswordResetTests.cs: US3AS2ARefusedPasswordDoesNotUseUpTheLink` |
| US3-AS2 a used link says so and cannot set another password | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 only the newest link works, and an old one is replaced | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 an expired link says so | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 an unknown, missing or too long token, or one for another purpose, is an unknown link | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a link that is used while the page is open shows why after sending | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a link that is replaced while the page is open shows why after sending | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a link that expires while the page is open shows why after sending | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a link that the API no longer knows shows why after sending | 002 US3-AS2 | the same test with JavaScript |
| US3-AS1 a missing or wrong address is shown at its field | 002 US3-AS1 | the same test with JavaScript; web server: `W/routes/forgot-password/page.server.test.ts: finds a wrong address without the API: %j` |
| US3-AS1 after 10 requests from one connection, the page says when to try again | 002 US3-AS1 | the same test with JavaScript; status 429: `A/PasswordResetTests.cs: FR010OneConnectionHasOneLimitForEmailRequests` |
| US3-AS1 after 3 reset emails to one address, the page stays the same and the newest link works | 002 US3-AS1 | the same test with JavaScript |
| US3-AS1 when the service cannot be reached, the address stays | 002 US3-AS1 | the same test with JavaScript |
| US3-AS2 when the service cannot be reached, a reset link opens the error page | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 when the service fails while saving, the form stays without the password | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 a player who is logged in sees the same pages | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 the login page always has the link to a reset, above the line to sign up | 002 US3-AS2 | the same test with JavaScript |
| US3-AS2 only one message of arrival shows, and `done` wins over `next` | 002 US3-AS2 | the same test with JavaScript |

### us2-log-in.spec.ts, return addresses

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| 18 return addresses of another website lead to the home page | 002 edge case | the same test with JavaScript; `W/lib/server/return-address.test.ts: leads to the home page instead of %j` |
| 6 tricky paths stay on this website | 002 edge case | the same test with JavaScript; `W/lib/server/return-address.test.ts: accepts the path %j` |

### protection.spec.ts

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| the redirect after signing up has every protection header | 002 FR-019 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-019 the redirect after signing up has every protection header` |
| the redirects of logging in and out have every protection header | 002 FR-019 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-019 the redirects of the account page, of logging in and of logging out have every protection header` |
| the redirect after a reset has every protection header | 002 FR-019 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-019 the redirect after a password reset has every protection header` |
| the redirect after a deletion has every protection header | 003 FR-013 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-013 the redirect after a deletion has every protection header` |
| the redirect after a password change has every protection header | 003 FR-013 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-013 the redirect after a password change has every protection header` |
| the redirect after a name change has every protection header | 003 FR-013 | a test with JavaScript that sends the page's form and reads the redirect: `E/browser/protection.spec.ts: FR-013 the redirect after a name change has every protection header` |

### Other cases

| Case, without JavaScript | From | Still covered by |
|---|---|---|
| there is no button to show a password, which would do nothing (us1-accessibility) | 002 FR-017 | nothing |
| wrong current passwords count towards the login lock, the player stays logged in, and a reset ends it (password-change) | 003 US2-AS2 FR-002 | `A/PasswordChangeTests.cs: US2AS2FR002FiveWrongPasswordsLock`<br>`A/PasswordResetTests.cs: US3AS2AResetEndsTheLock` |
| the last step of the name limit test: over the limit, the page says when to try again (display-name) | 003 FR-011 | the same test with JavaScript, in the same test |

## Counts

138 test runs removed, and one step of a test. 6 tests with JavaScript replace the 6 redirect tests.

## T023: API acceptance tests

`nothing` means that no API acceptance test proves the case (tests of other levels were not searched, except those in "Stays"). Places are as in security-coverage.md.

### AccountDeletionTests.cs

| Case | From | Still covered by |
|---|---|---|
| US1-AS2 FR-014 the final email is sent when every email limit of the address is used up, which still applies to a new sign-up | 003 US1-AS2 FR-014 | `A/AccountDeletionTests.cs: US1AS2FR007TheFinalEmail` |
| US1-AS5 FR-014 the final email takes no place in the email limit of the address | 003 US1-AS5 FR-014 | nothing |
| US1-AS2 FR-014 the deletion counts when the mail server fails at first, and the final email follows | 003 US1-AS2 FR-014 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` |
| US1-AS2 FR-007 the deletion counts when the final email cannot be sent, which is then given up | 003 US1-AS2 FR-007 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` |
| FR-002 wrong passwords at login and at deletion count together | 003 FR-002 | `US2AS2FR002FailuresCountTogether` in `A/PasswordChangeTests.cs` |
| FR-002 a password reset ends the lock, and the account can then be deleted | 003 FR-002 | `A/PasswordResetTests.cs: US3AS2AResetEndsTheLock` |
| FR-002 the 31st password entry from one connection in 15 minutes is refused, also before the lock | 003 FR-002 | `A/AccountDeletionTests.cs: FR002DeletionsAndLoginsShareTheLimitOfAConnection`, `A/LoginLockTests.cs: FR010The31stAttemptFromOneConnectionIsRefused` |
| FR-002 entries that the limit of a connection refuses do not count towards the lock | 003 FR-002 | `A/AccountDeletionTests.cs: FR002DeletionsAndLoginsShareTheLimitOfAConnection` |
| US1-AS1 a deletion without a password, or with too long a one, is refused at its field | 003 US1-AS1 | `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock` |
| FR-002 an entry with a wrong field takes no place in a limit and is no failed attempt | 003 FR-002 | `A/LimitOrderTests.cs: OnlyAProperRequestTakesAPlace` |
| FR-002 the fields are checked before the limit of the connection and before the lock | 003 FR-002 | `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock` |
| FR-001 a body that is not JSON, as another website could send it, deletes nothing | 003 FR-001 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession` |
| US1-AS4 after a deletion the old password logs in like an address that was never used | 003 US1-AS4 | `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session` |
| US1-AS4 a second deletion, from this session or another, asks for a login and does nothing | 003 US1-AS4 | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds`, `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted` |
| US1-AS2 of two deletions at the same moment one deletes, and one email is sent | 003 US1-AS2 | nothing |
| US1-AS2 a password reset at the same moment leaves either no account or the account with its new password | 003 US1-AS2 | nothing |
| US1-AS2 a password change at the same moment leaves either no account or the account with its new password | 003 US1-AS2 | nothing |
| US1-AS2 FR-007 a deletion that fails part way changes nothing and sends nothing | 003 US1-AS2 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| US1-AS5 FR-008 a name held through the address of a deleted account is free at once | 003 US1-AS5 FR-008 | nothing |
| the deletion over HTTP removes the cookie `session` (a row) | 003 US1-AS2 | the same test, over HTTPS |
| wrong passwords that no account may have (short, not ASCII, a tab, spaces, 128 characters) delete nothing (rows) | 003 US1-AS3 | the same test, with the cases that stay |
| a deletion with a made-up key or a session idle too long is refused (rows) | 003 SC-003 | `A/SessionTests.cs: FR014OnlyTheRightKeyCounts`, `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |
| the address alone or the name alone can be used again (rows; both together stay) | 003 US1-AS5 FR-008 | the same test, with the cases that stay |

### ConfirmEmailTests.cs

| Case | From | Still covered by |
|---|---|---|
| the link of the confirmation email leads to the web app | 002 US1-AS2 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| a password that no account may have is a wrong password on the confirmation page and counts | 002 US1-AS7 | nothing |
| the right password after 4 wrong ones confirms and forgets the attempts | 002 US1-AS7 | nothing |
| FR-010 entering the password to confirm counts towards the 30 attempts of one connection | 002 FR-010 | `A/LoginLockTests.cs: FR010LoginsAndConfirmationsCountTogether` |
| the lock of confirmation ends after 15 minutes, and refused attempts do not make it longer (proved at login only) | 002 US1-AS7 | `A/LoginLockTests.cs: US2AS7TheLockEndsAfter15Minutes` |
| after the lock there are 5 new attempts at confirmation | 002 US1-AS7 | nothing |
| only 5 wrong passwords within 15 minutes lock (proved at login only) | 002 US1-AS7 | `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock` |
| signing up again or a new link does not open the lock | 002 US1-AS7 | `A/ConfirmEmailTests.cs: US1AS7After5WrongPasswordsTheRightOneIsRefusedToo` |
| a used confirmation link says that it is used | 002 US1-AS4 | `A/ConfirmEmailTests.cs: US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce` |
| a new sign-up replaces older links at once, also when its email cannot be sent | 002 US1-AS4 | nothing |
| a confirmation link works until 24 hours have passed | 002 US1-AS4 | `A/ConfirmEmailTests.cs: US1AS4ALinkExpiresAfter24Hours` |
| after a link expired a new one can be asked for and has its own 24 hours | 002 US1-AS4 | nothing |
| a used link still says used after its 24 hours | 002 US1-AS4 | nothing |
| a replaced link still says replaced after its 24 hours | 002 US1-AS4 | nothing |
| a confirmation link is no reset link | 002 US1-AS4 | `A/PasswordResetTests.cs: US3AS2ALinkWorksOnlyForItsOwnPurpose` |
| a confirmation with a missing or too long field is refused | 002 US1-AS2 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| a link check with a missing or wrong field is refused | 002 US1-AS4 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes`, `A/EndpointTests.cs: AnUndocumentedPurposeIsABadRequest` |
| asking for a new link without a proper address is refused (a missing address is proved, a malformed one is not) | 002 US1-AS4 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| an older confirmation link keeps working when the newer email cannot be sent | 002 US1-AS4 | nothing |
| the email of a later try has the link that works | 002 US1-AS4 | nothing |
| after the first email could not be sent it can be asked for again | 002 US1-AS4 | `A/SignUpTests.cs: US1AS1ABrokenEmailServerDoesNotChangeTheAnswer` |
| the 7 days start again with a new sign-up (not proved for the account, only for its name) but not with a new link | 002 US1-AS4 | `A/ConfirmEmailTests.cs: US1AS4AnUnconfirmedAccountIsDeleted7DaysAfterSignUp` |
| an older confirmation link says replaced, and an expired one expired, also when the other rule applies too (second rows) | 002 US1-AS4 | the same test, with the cases that stay |
| a made-up or shortened confirmation link is unknown (rows; a changed token stays) | 002 US1-AS4 | the same test, with the cases that stay |

### DisplayNameTests.cs

| Case | From | Still covered by |
|---|---|---|
| US3-AS1 a name at the limits of the rules is accepted and shown as typed | 003 US3-AS1 | `A/SignUpTests.cs: US1AS5AnAllowedNameIsAccepted` |
| US3-AS1 only other upper and lower case of the own name is accepted, and the name stays taken for others | 003 US3-AS1 | nothing |
| US3-AS1 the current name, unchanged, is accepted and neither saved nor recorded | 003 US3-AS1 | `A/DisplayNameTests.cs: FR011RefusedChangesCount`, `A/DisplayNameTests.cs: FR010AChangeIsRecorded` |
| US3-AS1 the name can be changed while the login lock of the address is active | 003 US3-AS1 | nothing |
| US3-AS2 a name reserved through another address is taken, in any case | 003 US3-AS2 | `A/DisplayNameTests.cs: US3AS2TheNameOfAnotherAccountIsTaken` |
| US3-AS4 FR-004 after a change the old name is free at once, for a sign-up and for another player | 003 US3-AS4 FR-004 | `A/DisplayNameTests.cs: US3AS1AFreeNameIsShownInPlaceOfTheOldOne` |
| US3-AS1 the new name is taken for a sign-up at once | 003 US3-AS1 | `A/DisplayNameTests.cs: US3AS1AFreeNameIsShownInPlaceOfTheOldOne` |
| US3-AS2 of a name change and a sign-up for one name at the same moment only one succeeds | 003 US3-AS2 | nothing |
| US3-AS1 a name change at the same moment as the deletion does not stop it or leave anything behind | 003 US3-AS1 | nothing |
| FR-011 retryAfter is the time until the next allowed change, and changes over the limit do not count | 003 FR-011 | `A/DisplayNameTests.cs: FR011TheLimit` |
| FR-011 requests without a valid session take no place in the limit of the account | 003 FR-011 | `A/DisplayNameTests.cs: FR011TheLimitIsPerAccount` |
| SC-003 after the account is deleted, a change from another session asks for a login and leaves nothing behind | 003 SC-003 | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds`, `A/DisplayNameTests.cs: SC003WithoutASessionNothingIsChanged` |
| FR-001 a body that is not JSON, as another website could send it, changes nothing | 003 FR-001 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession` |
| US3-AS1 a change that fails part way changes nothing | 003 US3-AS1 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| the name of a confirmed account, and in the same case, is taken (rows) | 003 US3-AS2 | `A/SignUpTests.cs: US1AS5TheNameOfAnotherAccountIsTaken`, `A/DisplayNameTests.cs: US3AS2OnlyOnePlayerGetsANameAtTheSameMoment` |
| the reserved own name can be taken in the same case (a row) | 003 US3-AS4 | the same test, with the cases that stay |
| the limit of name changes can be set above 10 (a row) | 003 FR-011 | the same test, with the cases that stay |
| invalid names: null, spaces only, a space inside, abc_ variants, a dot, a tab (rows of the change) | 003 US3-AS3 | `A/SignUpTests.cs: US1AS5ARefusedNameGetsItsCode` |
| a change with a made-up key or a session idle too long is refused (cases) | 003 SC-003 | `A/SessionTests.cs: FR014OnlyTheRightKeyCounts`, `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |

### EndpointTests.cs

| Case | From | Still covered by |
|---|---|---|
| 004 FR-007 the answer does not depend on the Accept header | 004 FR-007 | nothing |
| 004 FR-007 fields are found in upper and lower case, in UTF-16 and beside unknown ones, and the last of two counts | 004 FR-007 | nothing |
| 004 FR-007 an address is found with a slash at its end and in upper case, and the log has its one form | 004 FR-007 | nothing |

### ErrorTests.cs

| Case | From | Still covered by |
|---|---|---|
| the test endpoint accepts a valid request (a test of the test) | 001 US4-AS3 | nothing |
| a wrong method is not allowed | 001 US4-AS3 | `A/EndpointTests.cs: AnotherMethodIsRefused` |
| an unreadable body is a bad request | 001 US4-AS3 | `A/EndpointTests.cs: ABodyThatCannotBeReadIsABadRequest` |
| a body of the wrong content type is unsupported | 001 US4-AS3 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession` |
| invalid fields are listed with their codes | 001 US4-AS3 | `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| fields inside others and in lists have the names of the request (no endpoint has such fields) | 001 US4-AS3 | nothing |
| a value of the wrong JSON type is a bad request | 001 US4-AS3 | `A/EndpointTests.cs: AValueOfAnotherTypeIsABadRequest` |
| title and detail that an endpoint sets are not sent (the whole answers of the real endpoints are proved, not one that sets them) | 001 US4-AS3 | `A/EndpointTests.cs: EachEndpointAnswersWithItsWholeAnswer` |
| an unknown address outside /api/v1 is not found, and the same in Development (rows) | 001 US4-AS3 | the same test, with the cases that stay |
| a rule without a code, statuses of an endpoint and the trace ID in Development (rows) | 001 US4-AS3 | the same test, with the cases that stay |
| a rule without a code sends `invalid`, on an endpoint of Minimal APIs, which the API no longer has | 001 US4-AS3 | `U/Common/Validation/ValidationFilterTests.cs: InvalidFieldsAreListedWithTheirCodesInTheirOrder` |

### LimitTests.cs

| Case | From | Still covered by |
|---|---|---|
| FR-010 one connection at its limit does not affect another | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection` |
| FR-010 sign-ups and email requests are counted separately | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection` |
| FR-010 the window slides, so twice the limit never passes around its edge | 002 FR-010 | `A/LimitTests.cs: RetryAfterIsTheTimeUntilTheNextAllowedRequest` |
| FR-010 after a whole window the full limit is allowed again | 002 FR-010 | `A/LimitTests.cs: RetryAfterIsTheTimeUntilTheNextAllowedRequest` |
| FR-010 a refused sign-up creates no account and sends no email | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection` |
| FR-010 a web server in TRUSTED_NETWORK tells the visitor's address | 002 FR-010 | `A/LimitTests.cs: ACallerFromAnotherComputerCannotFakeItsAddress` |
| FR-010 without TRUSTED_NETWORK only this computer tells the visitor's address | 002 FR-010 | `A/LimitTests.cs: ACallerFromAnotherComputerCannotFakeItsAddress` |
| FR-010 IPv4 addresses written as IPv6 are separate connections | 002 FR-010 | `A/LimitTests.cs: AnIpv6ConnectionCountsByItsFirst64Bits` |
| FR-010 requests for a new link never use up the sign-ups of an address | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| FR-010 sign-ups never use up the requests for a new link of an address | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| FR-010 the limit of emails to one address can be changed, for sign-ups and for new links | 002 FR-010 | nothing |
| FR-010 the window of an address slides | 002 FR-010 | nothing |
| FR-010 upper and lower case do not give an address a second limit | 002 FR-010 | `A/LimitTests.cs: TheFourthLinkEmailToOneAddressIsNotSent`, `A/LimitTests.cs: ASignUpOverTheLimitOfAnAddressChangesNothing` |
| FR-010 requests for an address without an account do not use up its limit | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| FR-010 requests that lead to no email for a confirmed account do not count | 002 FR-010 | nothing |
| FR-020 each connection and each limit gets its own limitReached record | 002 FR-020 | `A/LimitTests.cs: AConnectionLimitIsRecordedOnceForEachWindow` |
| FR-020 the limits of sign-ups and of new links of one address are recorded each | 002 FR-020 | `A/LimitTests.cs: AnAddressLimitIsRecordedOnceForEachWindow` |
| a connection limit can be set above the default (rows with 12) | 002 FR-010 | the same test, with the cases that stay |
| retryAfter, requests at the same moment, a faked address and IPv6 for requests for a new link (rows; proved for sign-ups) | 002 FR-010 | the same test, with the cases that stay |

### LoginLockTests.cs

| Case | From | Still covered by |
|---|---|---|
| US2-AS3 FR-011 the right password of an unconfirmed account counts towards the lock | 002 US2-AS3 FR-011 | `A/LoginLockTests.cs: US2AS3US2AS7SC004EveryAddressGetsTheSameAnswersBeforeAndDuringTheLock` |
| US2-AS3 a password that no account may have is wrong details and counts | 002 US2-AS3 | nothing |
| FR-002 a login with a missing or too long field is refused | 002 FR-002 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| US2-AS7 each failure counts for 15 minutes of its own | 002 US2-AS7 | nothing |
| FR-010 attempts that the limit of a connection refuses do not count towards the lock | 002 FR-010 | `A/LoginLockTests.cs: FR010The31stAttemptFromOneConnectionIsRefused` |
| the other mixes of wrong passwords at confirmation and login (rows) | 002 US2-AS7 | the same test, with the cases that stay |
| the lock ends after 15 minutes for an address without an account (a row) | 002 US2-AS7 | the same test, with the cases that stay |
| failed logins and the lock of an unconfirmed address are recorded (a row) | 002 FR-020 | the same test, with the cases that stay |

### PasswordChangeTests.cs

| Case | From | Still covered by |
|---|---|---|
| US2-AS1 the same password as the current one is accepted, with all that a change does | 003 US2-AS1 | nothing |
| US2-AS1 FR-002 the right current password clears the failed logins of the address | 003 US2-AS1 FR-002 | `A/PasswordChangeTests.cs: US2AS1AllOtherSessionsEndAndOnlyTheNewPasswordWorks` |
| US2-AS1 FR-014 the notice is sent when every email limit of the address is used up | 003 US2-AS1 FR-014 | `A/PasswordChangeTests.cs: US2AS1FR005TheNotice` |
| US2-AS1 FR-014 the notice takes no place in the email limit of the address | 003 US2-AS1 FR-014 | nothing |
| US2-AS1 the change counts when the mail server fails at first, and the notice follows | 003 US2-AS1 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` (proved for the final email) |
| US2-AS1 FR-005 the change counts when the notice can never be sent, and no log line has the address, name or a password | 003 US2-AS1 FR-005 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` (tries and no address in logs, proved for the final email) |
| FR-002 a password reset ends the lock, and the password can then be changed | 003 FR-002 | `A/PasswordResetTests.cs: US3AS2AResetEndsTheLock` |
| FR-002 entries that the limit of a connection refuses do not count towards the lock | 003 FR-002 | `A/PasswordChangeTests.cs: FR002ChangesAndLoginsShareTheLimitOfAConnection` |
| US2-AS3 a new password at the limits of the rules is accepted and logs in as typed | 003 US2-AS3 | `A/SignUpTests.cs: US1AS5AnAllowedPasswordIsAccepted` |
| FR-002 the fields are checked before the limit of the connection and the lock, and a wrong field takes no place | 003 FR-002 | `A/PasswordChangeTests.cs: US2AS2FR002FiveWrongPasswordsLock`, `A/PasswordChangeTests.cs: US2AS3AFieldThatBreaksTheRulesIsRefused` |
| FR-001 a body that is not JSON, as another website could send it, changes nothing | 003 FR-001 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession` |
| SC-003 after the account is deleted, a change from another session asks for a login and leaves nothing behind | 003 SC-003 | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds`, `A/PasswordChangeTests.cs: SC003WithoutASessionNothingIsChanged` |
| US2-AS1 a change that fails part way changes nothing and sends nothing | 003 US2-AS1 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| a change keeps the Stay logged in choice over HTTP with it on (a row) | 003 US2-AS1 | the same test, with the cases that stay |
| 5 failures at login alone lock the change (a row) | 003 US2-AS2 FR-002 | `US2AS2FR002FailuresCountTogether` in `A/PasswordChangeTests.cs`, `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock` |
| further wrong current passwords (a tab, 128 characters) and field cases (current null or empty, new null or spaces, a tab, PasswordPassword) | 003 US2-AS2 US2-AS3 | `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode`, `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| a change with a made-up key or a session idle too long is refused (cases) | 003 SC-003 | `A/SessionTests.cs: FR014OnlyTheRightKeyCounts`, `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |

### PasswordResetTests.cs

| Case | From | Still covered by |
|---|---|---|
| US3-AS1 the address of a reset request may differ in upper and lower case and have spaces around it | 002 US3-AS1 | `A/PasswordResetTests.cs: US3AS1AConfirmedAccountGetsAResetLink` |
| US3-AS1 a reset request without a proper address is refused | 002 US3-AS1 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| US3-AS2 a new password through the link replaces the old one | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2AllSessionsOfTheAccountEnd` |
| US3-AS2 FR-002 any password of 12 to 128 printable characters can be the new one | 002 US3-AS2 FR-002 | `A/SignUpTests.cs: US1AS5AnAllowedPasswordIsAccepted` |
| US3-AS2 FR-013 no login with the old password at the moment of a reset keeps a session | 002 US3-AS2 FR-013 | `U/Features/Sessions/LogInTests.cs: TheOldPasswordStartsNoSessionAfterAChange` |
| US3-AS2 FR-009 a reset forgets the failed logins before it | 002 US3-AS2 FR-009 | `A/PasswordResetTests.cs: US3AS2AResetEndsTheLock` |
| US3-AS2 a reset with a missing or too long field is refused | 002 US3-AS2 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| US3-AS2 the new password is checked before the link | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2AnUnknownLinkSaysSo` |
| US3-AS2 FR-013 of two resets with one link at the same moment only one succeeds | 002 US3-AS2 FR-013 | `A/PasswordResetTests.cs: US3AS2AUsedLinkSaysThatItIsUsed` |
| US3-AS2 FR-013 a reset link works until 1 hour has passed | 002 US3-AS2 FR-013 | `A/PasswordResetTests.cs: US3AS2ALinkExpiresAfterAnHour` |
| US3-AS2 an older reset link keeps working when the newer email cannot be sent | 002 US3-AS2 | nothing |
| US3-AS2 FR-010 a later try of a reset email takes no second place in the limit of the address | 002 US3-AS2 FR-010 | nothing |
| US3-AS3 a reset with a link that does not work sends no notice | 002 US3-AS3 | `A/PasswordResetTests.cs: US3AS2ARefusedPasswordDoesNotUseUpTheLink` |
| US3-AS3 FR-010 the notice is sent also when every limit of the address is reached | 002 US3-AS3 FR-010 | `A/PasswordResetTests.cs: US3AS3TheNoticeFollowsAReset` |
| US3-AS3 FR-010 the notice is sent after every reset and does not count towards a limit | 002 US3-AS3 FR-010 | nothing |
| FR-010 the limit of reset emails to one address can be changed | 002 FR-010 | `A/PasswordResetTests.cs: FR020TheLimitOfResetEmailsIsRecordedOnce` |
| FR-010 sign-ups and requests for a new link never use up the reset emails of an address | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| FR-010 reset requests never use up the sign-ups or the new links of an address | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| FR-010 reset requests for an address without an account do not use up its limit | 002 FR-010 | `A/LimitTests.cs: EachKindOfEmailToOneAddressHasItsOwnLimit` |
| new passwords with a tab, PasswordPassword or spaces only are refused at a reset (rows) | 002 US3-AS2 FR-002 | `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode` |
| a used link says used, and a replaced one replaced, also after its time (second rows) | 002 US3-AS2 FR-013 | the same test, with the cases that stay |
| a made-up or shortened reset link is unknown (rows; a changed token stays) | 002 US3-AS2 | the same test, with the cases that stay |
| the limit of reset emails to one address can be set (a row of the 3 an hour test) | 002 FR-010 | `A/PasswordResetTests.cs: FR020TheLimitOfResetEmailsIsRecordedOnce` |

### SessionTests.cs

| Case | From | Still covered by |
|---|---|---|
| US1AS2 after confirming through the link the player can log in, and not before | 002 US1-AS2 | `A/SessionTests.cs: US2AS1TheRightDetailsLogIn`, `A/SessionTests.cs: US2AS3AnUnconfirmedAccountCannotLogIn` |
| US2-AS1 the email address counts without regard to case and to spaces around it | 002 US2-AS1 | `A/SessionTests.cs: US2AS1TheRightDetailsLogIn` |
| US2-AS2 a login with a missing or wrong field is refused and starts no session | 002 US2-AS2 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| US2-AS4 FR-008 with Stay logged in the player is still logged in after reopening the browser days later | 002 US2-AS4 FR-008 | `A/SessionTests.cs: US2AS4TheCookieHasItsParts` |
| US2-AS8 FR-008 a session still works just before its time without activity has passed | 002 US2-AS8 FR-008 | `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |
| FR-008 the last activity is written only when it is more than one minute old | 002 FR-008 | nothing |
| US2-AS5 another browser of the same player stays logged in | 002 US2-AS5 | `A/SessionTests.cs: US2AS5LoggingOutEndsTheSession` |
| wrong details: the password in other case or with a space added, too short or not ASCII (rows) | 002 US2-AS2 | the same test, with the cases that stay |
| the cookie over HTTP with Stay logged in, and over HTTPS without (rows) | 002 US2-AS4 FR-012 | the same test, with the cases that stay |

### SignUpTests.cs

| Case | From | Still covered by |
|---|---|---|
| US1AS1 the account is stored unconfirmed, with the display name, language and accepted versions | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| US1AS1 a language that the app does not have becomes en | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| US1AS1 spaces around the email address are removed | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| US1AS3 a confirmed address in other upper and lower case is the same account | 002 US1-AS3 | `A/SignUpTests.cs: US1AS3AConfirmedAccountDoesNotChangeAndItsOwnerIsTold` |
| US1AS6 signing up again replaces the password, name and terms acceptance of an unconfirmed account | 002 US1-AS6 | `A/SignUpTests.cs: US1AS6OlderLinksStopWorking` |
| US1AS6 a new sign-up replaces the older link even when its own email cannot be sent | 002 US1-AS6 | nothing |
| US1AS6 an unconfirmed address in other upper and lower case is the same account | 002 US1-AS6 | nothing |
| US1AS6 the name that a new sign-up gave up is free again | 002 US1-AS6 | nothing |
| FR-020 replacing an unconfirmed account is recorded as a sign-up, a confirmed address is not | 002 FR-020 | `A/LimitTests.cs: ASignUpIsRecorded` |
| US1AS6 signing up again with the same address and name is accepted, also in other case | 002 US1-AS6 | `A/SignUpTests.cs: FR011ANameIsHeldAndFreedTheSameWayForEveryAddress` |
| US1AS5 an unconfirmed address cannot take the name of another account | 002 US1-AS5 | `A/SignUpTests.cs: SC004ATakenNameGetsTheSameAnswerForEveryAddress` |
| US1AS5 the name of a confirmed account is taken, also with its own address | 002 US1-AS5 | nothing |
| US1AS5 of the people who take one name at the same moment only one succeeds | 002 US1-AS5 | `A/SignUpTests.cs: FR011OnlyOneGetsANameAtTheSameMoment` |
| US1AS5 every wrong field is reported at once | 002 US1-AS5 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| US1AS5 a common password and old versions are reported together with the other wrong fields | 002 US1-AS5 | `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| US1AS5 taken is checked after all other rules, so another wrong field comes without it | 002 US1-AS5 | `A/SignUpTests.cs: US1AS5TheNameOfAnotherAccountIsTaken` |
| FR-010 sign-ups that break a rule of a field do not count towards the connection limit | 002 FR-010 | `A/LimitOrderTests.cs: OnlyAProperRequestTakesAPlace` |
| US1AS5 FR-002 a password of 129 characters is too long | 002 US1-AS5 FR-002 | `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode` |
| US1AS5 an email address of 254 characters is accepted | 002 US1-AS5 | nothing |
| US1AS5 an email address of 255 characters is too long | 002 US1-AS5 | `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| FR012 the version of the privacy policy of 002 is outdated now | 002 FR-012 | `A/SignUpTests.cs: US1AS5AcceptanceIsChecked` |
| US1AS5 a field that is left out is required | 002 US1-AS5 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| a confirmed account name, and a name in the same case, is taken (rows) | 002 US1-AS5 | `A/SignUpTests.cs: SC004ATakenNameGetsTheSameAnswerForEveryAddress` |
| only one of 8 confirmed addresses gets a name at the same moment (a row) | 002 US1-AS5 FR-011 | the same test, with the cases that stay |
| an email server that refuses neither delays nor changes the answer of a sign-up (a row) | 002 US1-AS1 | the same test, with the cases that stay |
| a name held only once is free after 7 days, and is taken just before (half of the 7 days test) | 002 US1-AS3 FR-011 FR-005 | the same test, with the cases that stay |
| accepted passwords of only digits or only capitals, and accepted names qzj and a-b_c (rows) | 002 US1-AS5 FR-002 FR-003 | the same test, with the cases that stay |
| further refused passwords, names, addresses and acceptance values (rows; one per rule and code stays) | 002 US1-AS5 FR-002 FR-003 FR-006 | the same test, with the cases that stay |

### StatusTests.cs

| Case | From | Still covered by |
|---|---|---|
| a database stopped before the first check is reported as unavailable, in under 3 seconds (the time limit is proved only for one that stops later) | 001 US2-AS2 | `A/StatusTests.cs: AnswerHasNoConnectionDetailsOrFailureText` |
| a database silent from the first check is reported as unavailable, in under 3 seconds (the time limit is proved only for one that falls silent later) | 001 US2-AS2 | `A/StatusTests.cs: AnswerHasNoConnectionDetailsOrFailureText` |
| the status answer must not be stored | 001 US2-AS1 | `A/StatusTests.cs: AnswerHasNoConnectionDetailsOrFailureText` |

### Support/SupportTests.cs

| Case | From | Still covered by |
|---|---|---|
| a host answers with its own migrated database (a test of the test support) | no product rule | nothing |
| settings of one host win over environment variables (a test of the test support) | no product rule | nothing |
| the clock of a host moves by days and sets off its timers (a test of the test support) | no product rule | nothing |
| each client has its own connection address behind the web server (a test of the test support) | no product rule | nothing |
| emails of a host arrive with their links (a test of the test support) | no product rule | nothing |
| a broken mail server of a host gets no email (a test of the test support) | no product rule | nothing |
| a confirmed player is logged in (a test of the test support) | no product rule | nothing |
| a player is logged in with two sessions (a test of the test support) | no product rule | nothing |
| a player is logged in with stay logged in (a test of the test support) | no product rule | nothing |

## T024: browser tests trimmed (FR-008 to FR-010)

Rows group cases that differ only in a variant.

### account-deletion-accessibility.spec.ts

| Case | From | Still covered by |
|---|---|---|
| SC-004 account deletion: no accessibility errors in light and dark mode, and every state fits 320 pixels | 003 SC-004 | the form and its empty-field errors: `E/browser/pages.spec.ts: SC-004 the deletion page`; the states wrong password, too long, failed, sending, locked, over the limit: nothing |
| FR-013 account deletion: every text is in the test language, also at 320 pixels | 003 FR-013 | `E/browser/pages.spec.ts: SC-004 the deletion page`, `E/browser/pages.spec.ts: SC-004 the page after a deletion`; the other states: nothing |
| FR-013 the texts of account deletion and its email are in the translation files | 003 FR-013 | page texts: the tests of `pages.spec.ts`; the email: `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsInTheLanguageOfTheAccount` |
| FR-013 the final email is in the language of the account, not of the page that asked | 003 FR-013 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsInTheLanguageOfTheAccount` |
| SC-004 the keyboard reaches every control of the deletion page in order, with a visible focus | 003 SC-004 | `E/browser/pages.spec.ts: SC-004 the deletion page` |
| SC-004 the keyboard reaches every control of the page after a deletion, with a visible focus | 003 SC-004 | `E/browser/pages.spec.ts: SC-004 the page after a deletion` |
| SC-004 on the account page, the delete link follows Log out, with a visible focus | 003 SC-004 | `E/browser/pages.spec.ts: SC-005 the account page` |
| SC-004 a player deletes the account with only the keyboard | 003 SC-004 | the order of Tab only: `E/browser/pages.spec.ts: SC-004 the deletion page`; the whole journey: nothing |
| SC-004 after a wrong field, focus moves to the password field, which is marked invalid | 003 SC-004 | `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus`; the invalid mark: `E/browser/pages.spec.ts: SC-004 the deletion page` |
| SC-004 when the deletion fails, the focus stays and the message is announced | 003 SC-004 | `W/lib/action-form.test.ts: announces a message that no field explains` |
| SC-004 the lock and the limit keep the focus and are announced | 003 SC-004 | `W/lib/action-form.test.ts: announces a message that no field explains`; the focus: nothing |
| SC-004 while deleting, the password is hidden again and the focus stays | 003 SC-004 | nothing |
| SC-004 the button that deletes differs in more than colour, by its text, icon and border | 003 SC-004 | nothing |
| FR-012 the privacy policy has a new version, the terms keep theirs, and the web app and the API agree | 003 FR-012 | web and API agree: every browser test that signs up; the new version and the unchanged terms: nothing |

### account-deletion.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US1-AS1 the account page ends with a link to delete the account | 003 US1-AS1 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| US1-AS1 the page says what is removed and kept and that it cannot be undone, and asks for the password (the items of both lists, the links and field attributes) | 003 US1-AS1 | the warning and both headings: `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session`; the items of the lists: nothing |
| US1-AS1 without a session, the page asks to log in and leads back | 003 US1-AS1 | `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted`, `W/lib/server/account.test.ts: leads from %s without a valid session to %s` |
| US1-AS2 the final email names the product and the support address, and has no link and no display name (the exact text) | 003 US1-AS2 | `A/AccountDeletionTests.cs: US1AS2FR007TheFinalEmail`; no link, name or password: `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session` |
| US1-AS3 an empty or too long password deletes nothing and is shown at its field | 003 US1-AS3 | `W/routes/account/delete/page.server.test.ts` (its field checks); the empty field: `E/browser/pages.spec.ts: SC-004 the deletion page` |
| US1-AS3 wrong passwords start the lock, the player stays logged in, and a reset ends it | 003 US1-AS3 | `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock` |
| US1-AS3 a lock that someone else caused refuses the deletion | 003 US1-AS3 | `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock`; one lock for logins and deletions from the login side: nothing named |
| US1-AS3 over the limit of password entries from one connection, the page says when to try again | 003 US1-AS3 | `A/AccountDeletionTests.cs: FR002DeletionsAndLoginsShareTheLimitOfAConnection` |
| US1-AS4 the old password and the old email links of a deleted account do not work | 003 US1-AS4 | `A/AccountDeletionTests.cs: US1AS4OldEmailLinksDoNotWork`; the old password: `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session` |
| US1-AS5 the email address and display name of a deleted account work for a new sign-up | 003 US1-AS5 | `A/AccountDeletionTests.cs: US1AS5FR008TheAddressAndTheNameAreFree` |
| US1-AS2 a second tab cannot delete again and is asked to log in | 003 US1-AS2 | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds`, `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted` |
| US1-AS2 logged out in another tab while the form was open, nothing is deleted | 003 US1-AS2 | `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted` |
| US1-AS2 a session that was ended elsewhere while the form was open deletes nothing | 003 US1-AS2 | `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted` |
| US1-AS2 a deletion that fails part way deletes nothing, sends nothing and can be tried again | 003 US1-AS2 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| US1-AS2 /account-deleted needs no session and is the same for everyone | 003 US1-AS2 | needs no session: `E/browser/pages.spec.ts: SC-004 the page after a deletion`; the same for a logged-in player: nothing |
| US1-AS2 while deleting, the form is not sent twice | 003 US1-AS2 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` |
| US1-AS2 when the connection is lost, the page says to try again and the account still works | 003 US1-AS2 | `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j` |
| US1-AS2 when the API cannot be reached, the page says to try again and the account still works | 003 US1-AS2 | `W/routes/account/delete/page.server.test.ts` (the failed deletion) |
| US1-AS2 when only the answer is lost, a second try leads to the login page | 003 US1-AS2 | nothing |

### display-name.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US3-AS1 US3-AS4: the place of the link, another browser and a new login, only the case changed, no change, another person takes the old name, no request on hover | 003 US3-AS1 US3-AS4 | `A/DisplayNameTests.cs: US3AS1AFreeNameIsShownInPlaceOfTheOldOne` (other sessions, a new login, the old name is free), `A/DisplayNameTests.cs: FR010AChangeIsRecorded` (the unchanged name); only the case of the own name changed, the place of the link and the hover: nothing |
| US3-AS2 US3-AS3: the fields of the form, invalid names, a reserved name, the API not reached, a session that ended | 003 US3-AS2 US3-AS3 | `A/DisplayNameTests.cs: US3AS3AnInvalidNameIsRefusedAtItsField`, `A/DisplayNameTests.cs: US3AS2TheNameOfAnotherAccountIsTaken`, `A/DisplayNameTests.cs: SC003WithoutASessionNothingIsChanged` |
| FR-011 after 10 submitted names in an hour, also refused ones, the page says when to try again and keeps the typed name | 003 FR-011 | `A/DisplayNameTests.cs: FR011TheLimit`, `A/DisplayNameTests.cs: FR011RefusedChangesCount` |
| US3-AS1 while saving, the form is not sent twice; after a lost answer, trying again works | 003 US3-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else`; after a lost answer: nothing |
| SC-004 display name: no accessibility errors in light and dark mode, and every state fits 320 pixels | 003 SC-004 | the form and its empty-field error: `E/browser/pages.spec.ts: SC-004 the display name page`; taken, failed, sending, saved, over the limit, and a name of 20 characters shown whole at 320 px: nothing |
| FR-013 display name: every text is in the test language, also at 320 pixels | 003 FR-013 | `E/browser/pages.spec.ts: SC-004 the display name page`; the other states: nothing |
| FR-013 the texts of the display name change are in the translation files | 003 FR-013 | `E/browser/pages.spec.ts: SC-004 the display name page` |
| SC-004 a player changes the display name with only the keyboard, in order, with the focus where it helps | 003 SC-004 | the order of Tab: `E/browser/pages.spec.ts: SC-004 the display name page`; focus after a refusal: `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus` |
| FR-012 the privacy policy says that a name change is recorded without names and limited for each account | 003 FR-012 | merged into `E/browser/account-deletion.spec.ts: FR-012 the privacy policy says what a deletion removes, what is kept and for how long` |

### password-change-accessibility.spec.ts

| Case | From | Still covered by |
|---|---|---|
| SC-004 password change: no accessibility errors in light and dark mode, and every state fits 320 pixels | 003 SC-004 | the form and its empty-field errors: `E/browser/pages.spec.ts: SC-004 the password page`; the other states: nothing |
| FR-013 password change: every text is in the test language, also at 320 pixels | 003 FR-013 | `E/browser/pages.spec.ts: SC-004 the password page`; the other states: nothing |
| FR-013 the texts of the password change and its email are in the translation files | 003 FR-013 | `E/browser/pages.spec.ts: SC-004 the password page`, `A/PasswordChangeTests.cs: US2AS1FR013TheNoticeIsInTheLanguageOfTheAccount` |
| SC-004 a player changes the password with only the keyboard, in order, with the focus where it helps | 003 SC-004 | the order of Tab: `E/browser/pages.spec.ts: SC-004 the password page`; focus after a refusal: `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus` |
| FR-012 the privacy policy says what a password change does to sessions, records and limits | 003 FR-012 | merged into `E/browser/account-deletion.spec.ts: FR-012 the privacy policy says what a deletion removes, what is kept and for how long` |

### password-change.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US2-AS1: the place of the link, the open form of the other browser, a copy of the old cookie, the old password, the reset link, the exact text of the notice | 003 US2-AS1 | `A/PasswordChangeTests.cs: US2AS1AllOtherSessionsEndAndOnlyTheNewPasswordWorks`, `A/PasswordChangeTests.cs: US2AS1FR005AnUnusedResetLinkStopsWorking`, `A/PasswordChangeTests.cs: US2AS1FR005TheNotice`; the place of the link: nothing |
| US2-AS3 a new password that breaks the rules is shown at its field and changes nothing (and the fields of the form, and the address for password managers) | 003 US2-AS3 | `A/PasswordChangeTests.cs: US2AS3AFieldThatBreaksTheRulesIsRefused`, `W/routes/account/password/page.server.test.ts` (its field checks), `W/routes/account/password/page.test.ts: tells a password manager the address of the account, without showing or sending it` |
| US2-AS1 while saving, the form is not sent twice; when no answer comes, the page says what to try | 003 US2-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else`, `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j`; after a lost answer: nothing |

### protection.spec.ts

| Case | From | Still covered by |
|---|---|---|
| FR-019 has every protection header: /log-in?done=confirmed, /log-in?next=/account, /log-in?done=reset | 002 FR-019 | the same page: `E/browser/protection.spec.ts: FR-019 /log-in has every protection header` |
| FR-019 has every protection header: /account, /account/delete, /account/password, /account/display-name without a session | 002 FR-019, 003 FR-013 | `E/browser/protection.spec.ts: FR-019 /log-in has every protection header` (the page they end on); the pages with a session: `E/browser/protection.spec.ts: FR-019 FR-013 the pages of a player and of a link have every protection header and block nothing` |
| FR-019 a script added to does not run: the 7 addresses above | 002 FR-019 | `E/browser/protection.spec.ts: FR-019 a script added to /log-in does not run`; on the account pages themselves: nothing, as before |
| SC-007 has no blocked content, for 20 addresses and the page of an unexpected error | 002 SC-007 | merged into `FR-019 ${path} has every protection header` and `FR-019 the page of an unexpected error has every protection header` |
| 6 tests of one page with a link or a session: confirmation form, account, deletion, password, name, reset form | 002 FR-019 SC-007, 003 FR-013 | merged into `E/browser/protection.spec.ts: FR-019 FR-013 the pages of a player and of a link have every protection header and block nothing` |
| 6 journeys with JavaScript that block nothing: sign-up and confirm, log in and out, reset, deletion, password change, name change | 002 SC-007, 003 FR-013 | merged into `E/browser/protection.spec.ts: SC-007 the whole life of an account with JavaScript blocks nothing` |

### support-accounts.spec.ts, support-connection.spec.ts, support-mail.spec.ts

| Case | From | Still covered by |
|---|---|---|
| 3 examples of a logged-in player | 002 (examples of test support) | every browser test that uses the helpers |
| 3 tests of the connection address of a test | 002 (test support) | nothing; a broken address shows as a reached limit |
| every test file of pages takes its connection address from the support | 002 (test support) | nothing |
| the emails to one address are read with their links, the newest first | 002 (test support) | every browser test that reads emails |

### us1-accessibility.spec.ts

| Case | From | Still covered by |
|---|---|---|
| SC-005 and FR-017 of the sign-up states: sent, name taken, too common, terms changed | 002 SC-005 FR-017 | empty and with errors: `E/browser/pages.spec.ts: SC-005 the sign-up page`; sent: `E/browser/pages.spec.ts: SC-005 the page after signing up`; name taken, too common, terms changed: nothing |
| SC-005 and FR-017 of confirming: wrong password, locked, confirmed, used link | 002 SC-005 FR-017 | `E/browser/pages.spec.ts: SC-005 the confirmation page, with a link that works and one that does not` (the form, empty field); the other states: nothing |
| SC-005 and FR-017 of links that fail: unknown, replaced, expired | 002 SC-005 FR-017 | the link without a token: `E/browser/pages.spec.ts: SC-005 the confirmation page, with a link that works and one that does not`; replaced and expired: nothing |
| SC-005 and FR-017 of asking for a new link: sent | 002 SC-005 FR-017 | the form and its error: `E/browser/pages.spec.ts: SC-005 the page to ask for a new confirmation link`; sent: nothing |
| SC-005 and FR-017 of terms and privacy | 002 SC-005 FR-017 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account` |
| FR-017 FR-018 the emails of a sign-up are in the language of the visitor | 002 FR-017 FR-018 | `E/browser/emails-language.spec.ts: FR-017 FR-018 a sign-up email is in the language of the visitor, a reset email in that of the account` (the confirmation email); the email to the owner of a confirmed address: nothing |
| SC-005 the keyboard reaches every control of the sign-up page in order, with a visible focus | 002 SC-005 | `E/browser/pages.spec.ts: SC-005 the sign-up page` |
| SC-005 a visitor signs up, asks for a new link and confirms with only the keyboard | 002 SC-005 | the order of Tab only: the tests of these pages in `pages.spec.ts`; the journey: nothing |
| SC-005 the keyboard follows the links of a link that fails | 002 SC-005 | `E/browser/pages.spec.ts: SC-005 the confirmation page, with a link that works and one that does not` |
| 4 tests of focus after a failed check or refusal, and announcements (sign-up, confirm, new link, service not reached) | 002 SC-005 | `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus`, `W/lib/action-form.test.ts: announces a message that no field explains` |
| SC-005 a wrong password and the lock keep the focus and are announced; SC-005 a link that fails only after sending moves focus to its heading | 002 SC-005 | `W/lib/action-form.test.ts: moves the focus to the heading when something else takes the place of the form`; the lock: nothing |
| FR-017 a password can be shown and hidden again in both forms | 002 FR-017 | nothing in the browser beyond one press: `E/browser/protection.spec.ts: SC-007 the whole life of an account with JavaScript blocks nothing` |
| FR-017 while signing up, confirming, asking for a new link: not sent twice, nothing can be changed (3 tests) | 002 FR-017 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` |
| FR-017 while sending, the sign-up page has no accessibility errors | 002 SC-005 | nothing |

### us1-keeping.spec.ts

| Case | From | Still covered by |
|---|---|---|
| 3 tests: what was typed before the scripts had loaded is kept and sent | 002 US1-AS5 | that nothing goes into the address: `W/routes/forms.test.ts: FR-004 every form sends by POST`; kept and sent: nothing |
| 3 tests: a lost connection keeps what was typed | 002 US1-AS5 | `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j` |
| FR-010 after 10 sign-ups from one connection, the page says when to try again and keeps the rest | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection` |
| FR-010 after 10 requests for a new link from one connection, the page says when to try again | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection`, `W/routes/confirm-email/new/page.server.test.ts` (answer 429) |
| FR-010 after 30 password attempts from one connection, confirming says when to try again | 002 FR-010 | `A/LoginLockTests.cs: FR010LoginsAndConfirmationsCountTogether` |

### us1-sign-up.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US1-AS1 the sign-up page has its texts and fields (hints, field attributes, no-store) | 002 US1-AS1 | no-store: `E/browser/pages.spec.ts: SC-005 the sign-up page`; hints and attributes: nothing |
| US1-AS1 valid details lead to Check your email (the list of advice, the exact text of the email) | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail`; the advice of the page: nothing |
| US1-AS1 reloading and going back send nothing twice and show no password | 002 US1-AS1 | `W/routes/sign-up/page.server.test.ts: finds wrong details without the API, and keeps what was typed` (no password in the answer); sent once after reload: nothing |
| US1-AS2 the log-in page says nothing about confirming when the visitor just opens it | 002 US1-AS2 | `W/routes/log-in/page.server.test.ts: knows after %j whether the visitor has just confirmed` |
| US1-AS3 an address with a confirmed account gets the same page, and its owner an email | 002 US1-AS3 | `A/SignUpTests.cs: SC004EveryAddressGetsTheSameAnswer`, `A/SignUpTests.cs: US1AS3AConfirmedAccountDoesNotChangeAndItsOwnerIsTold` |
| US1-AS4: 6 tests of used, expired, incomplete and replaced links, and of asking for a new one | 002 US1-AS4 | `A/ConfirmEmailTests.cs: US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce` (a used link), `A/ConfirmEmailTests.cs: US1AS4ALinkExpiresAfter24Hours`, `A/ConfirmEmailTests.cs: US1AS4AnUnknownLinkSaysSo`, `A/ConfirmEmailTests.cs: US1AS4ALinkThatANewerOneReplacedSaysSo`, `W/routes/confirm-email/page.test.ts: says the same about a link that is %s, before and after sending` |
| US1-AS4 asking for a new link says the same for every address | 002 US1-AS4 | `A/ConfirmEmailTests.cs: US1AS4SC004AskingForALinkAnswersTheSameForEveryAddress` |
| US1-AS4 a link that fails while the service cannot be reached shows the error page | 002 US1-AS4 | `W/routes/confirm-email/page.server.test.ts` (API not reached) |
| US1-AS5: 6 tests of wrong and missing fields, and an address without a dot | 002 US1-AS5 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired`, `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes`, `W/lib/forms.test.ts: shows every rule that a field breaks, each once`; errors at empty fields: `E/browser/pages.spec.ts: SC-005 the sign-up page` |
| US1-AS5 a password that is too common is shown at the password | 002 US1-AS5 | `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode` |
| US1-AS5 terms that changed meanwhile must be accepted again | 002 US1-AS5 | `A/SignUpTests.cs: US1AS5AcceptanceIsChecked`, `W/routes/sign-up/page.server.test.ts` (outdated terms) |
| US1-AS5 when the service cannot be reached, what was typed stays | 002 US1-AS5 | `W/routes/sign-up/page.server.test.ts` (API not reached) |
| US1-AS5 a taken display name: the name typed again and saved | 002 US1-AS5 | the refusal: `E/browser/us1-sign-up.spec.ts: US1-AS5 a taken display name is shown at its field, and only the password is lost`; the second try: nothing |
| US1-AS6 signing up again replaces the details and the link; with the same details works (2 tests) | 002 US1-AS6 | `A/SignUpTests.cs: US1AS6OlderLinksStopWorking`, `A/SignUpTests.cs: FR011ANameIsHeldAndFreedTheSameWayForEveryAddress` (the same details) |
| US1-AS7 a wrong password explains what to do; after 5 the right one is refused (2 tests) | 002 US1-AS7 | `A/ConfirmEmailTests.cs: US1AS7AWrongPasswordLeavesTheAccountUnconfirmedAndTheLinkWorking`, `A/ConfirmEmailTests.cs: US1AS7After5WrongPasswordsTheRightOneIsRefusedToo` |
| FR-016 the terms and privacy policy can be read without an account (footer links, draft, version, settings, IP address and 90 days) | 002 FR-016 FR-018 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account`; IP address and 90 days: `E/browser/account-deletion.spec.ts: FR-012 the privacy policy says what a deletion removes, what is kept and for how long`; draft, version line and settings in the texts: nothing in the browser |
| FR-016 the links of the sign-up form open a new tab, and what was typed stays | 002 FR-016 | nothing |

### us2-accessibility.spec.ts

| Case | From | Still covered by |
|---|---|---|
| 6 checks of the status page while unavailable and checking, and in separate light and dark tests | 001 SC-006 | working, both modes: `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link`; unavailable and checking: nothing |
| US2 the keyboard reaches the refresh button, and its focus can be seen | 001 US2 | `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link` |
| US2 Enter and Space refresh the status, which is announced and keeps the focus (2 tests) | 001 US2 | `W/lib/refresh.test.ts: announces that it is busy, until the page has its new data`; focus and extra presses: nothing |
| US2 the icon turns while checking, unless the visitor asks for reduced motion | 001 US2 | nothing |
| SC-006 the working and unavailable status page fit 320 pixels (2 tests) | 001 SC-006 | working: `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link`; unavailable: nothing |

### us2-design.spec.ts, us2-language.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US2 design: the status page has the font weights of the Penpot design | 001 US2 | nothing |
| US2 FR-011 every text of the status page is in the translation files and changes in the test language (2 tests) | 001 FR-011 | `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link`; texts of the other states: nothing |
| US2 FR-011 a server without the test language refuses it and stays in English | 001 FR-011 | `W/hooks.server.test.ts: answers in English and removes the choice %j when it is not allowed` |

### us2-log-in.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US2-AS1: 5 tests of the fields of the login page, no return address, login right after confirming, capitals and spaces, a player who is logged in | 002 US1-AS2 US2-AS1 | `A/SessionTests.cs: US2AS1TheRightDetailsLogIn` (capitals and spaces), `A/SessionTests.cs: US2AS3AnUnconfirmedAccountCannotLogIn`, `E/browser/us1-sign-up.spec.ts: US1-AS1 US1-AS2 a visitor signs up, confirms with the link of the email and the password, and logs in`; field attributes: nothing |
| US2-AS1 the return address with its query, also after a failed try (2 tests) | 002 US2-AS1 | `W/routes/log-in/page.server.test.ts: leads after logging in at %j to %s`; back to the account page: `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| US2-AS2 US2-AS3 wrong details and an unconfirmed account get the same message, link and title | 002 US2-AS2 US2-AS3 | `A/LoginLockTests.cs: US2AS3US2AS7SC004EveryAddressGetsTheSameAnswersBeforeAndDuringTheLock`; a wrong password on the page: `E/browser/us2-log-in.spec.ts: US2-AS2 a wrong password gets one general message and starts no session` |
| US2-AS3 the message of a failed login leads to a new confirmation link | 002 US2-AS3 | `W/routes/log-in/page.test.ts` (the message of a failed try) |
| US2-AS2: 3 tests of missing and wrong fields, a short password, and `done` after a failed try | 002 US2-AS2 | `W/routes/log-in/page.server.test.ts: finds missing and wrong fields without the API`, `leaves it to the API to refuse the password %j`; errors at empty fields: `E/browser/pages.spec.ts: SC-005 the login page` |
| US2-AS6: 4 tests of the way through the account page, the message of arrival, and the header link from every page | 002 US2-AS6 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address`; the message of arrival: `W/routes/log-in/page.test.ts: says why the visitor is here: %s`; the header link from every page: nothing |
| FR-014 FR-015 the account page shows the own name and address, and nothing else (not another player, not the password, no-store) | 002 FR-014 FR-015 | merged into `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address`; no other player: `A/SessionTests.cs: FR014EachPlayerGetsOnlyTheirOwnData` |
| US2-AS4 US2-AS8 a reopened browser with and without Stay logged in (2 tests) | 002 US2-AS4 US2-AS8 FR-008 | the cookie that lasts: `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address`; the cookie that ends with the browser: `A/SessionTests.cs: US2AS4TheCookieHasItsParts`, `W/lib/server/session.test.ts: passes the cookie on as the API set it, for %s: %s` |
| US2-AS5: 4 tests of logging out on the server, a second tab, twice, and with an ended session | 002 US2-AS5 | `A/SessionTests.cs: US2AS5LoggingOutEndsTheSession`, `A/SessionTests.cs: US2AS5LoggingOutRemovesTheCookie`, `A/SessionTests.cs: FR014LoggingOutWithoutASession` |
| US2-AS8 an open page whose session has ended asks to log in at the next click | 002 US2-AS8 | `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |
| US2-AS7 after 5 failed logins the right password is refused too, for every address | 002 US2-AS7 | `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock` |
| FR-010 after 30 logins from one connection, the page says when to try again | 002 FR-010 | `A/LoginLockTests.cs: FR010The31stAttemptFromOneConnectionIsRefused` |
| US2-AS1 US2-AS6 when the service cannot be reached: the login page and the account page (2 tests) | 002 US2-AS1 US2-AS6 | `W/routes/log-in/page.server.test.ts: explains %i %j, and keeps all but the password`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API`, `W/routes/account/page.server.test.ts: opens the error page of a lost connection when the API cannot be reached` |
| US2-AS6 after a failed login, Account in the header takes the error away | 002 US2-AS6 | nothing |
| US2-AS1 US2-AS5 after logging out and going back, the player can log in again | 002 US2-AS1 US2-AS5 | `W/lib/history.test.ts: shows the address of the page to which the back button was redirected` |
| FR-014 a second player in the same browser never sees the first account | 002 FR-014 | `A/SessionTests.cs: FR014EachPlayerGetsOnlyTheirOwnData` |
| 17 of 18 return addresses of another website lead to the home page | 002 edge case | `W/lib/server/return-address.test.ts: leads to the home page instead of %j`; one case (`https://example.com/`) is in `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| 6 tricky paths stay on this website | 002 edge case | `W/lib/server/return-address.test.ts: accepts the path %j` |
| US2-AS1: 3 tests of typing before the scripts had loaded, a lost connection, and sending twice | 002 US2-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else`, `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j`; before the scripts: `W/routes/forms.test.ts: FR-004 every form sends by POST` |
| US2-AS5: 3 tests of logging out: not sent twice, connection lost, API not reached | 002 US2-AS5 | `W/routes/account/page.test.ts: cannot be sent again while it logs out`, `W/routes/account/page.server.test.ts: keeps the cookie and says so when the API %s` |
| SC-005: 3 tests of focus and announcements on the login page | 002 SC-005 | `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus`, `W/routes/log-in/page.test.ts: announces why to log in after a navigation of type %s as %j` |
| SC-005: 4 tests of the keyboard on the login and account pages | 002 SC-005 | the order of Tab: `E/browser/pages.spec.ts: SC-005 the login page`, `E/browser/pages.spec.ts: SC-005 the account page`; the journey and the order after a failed login: nothing |
| SC-005 and FR-017 of the login and account pages, every state (4 tests) | 002 SC-005 FR-017 | `E/browser/pages.spec.ts: SC-005 the login page`, `E/browser/pages.spec.ts: SC-005 the account page`; wrong details, locked, sending, log out failed: nothing |
| FR-017 the texts of the login and account pages are in the translation files | 002 FR-017 | `E/browser/pages.spec.ts: SC-005 the login page`, `E/browser/pages.spec.ts: SC-005 the account page` |

### us2-logs.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US2 FR-013 a password, token and cookie appear in neither log | 001 FR-013 | `A/EndpointTests.cs: EachEndpointAnswersWithItsWholeAnswer`, `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` (the web log, without made-up headers and cookies) |

### us3-reset.spec.ts

| Case | From | Still covered by |
|---|---|---|
| US3-AS1: 2 tests of the texts before and after sending | 002 US3-AS1 | `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email`, `E/browser/pages.spec.ts: SC-005 the page to ask for a password reset` |
| US3-AS1 US3-AS4 SC-004 four kinds of address get the same page | 002 US3-AS1 US3-AS4 SC-004 | `A/PasswordResetTests.cs: US3AS1SC004EveryAddressGetsTheSameAnswer` |
| US3-AS4 only a confirmed account gets a reset link, and an unconfirmed one stays as it was | 002 US3-AS4 | `A/PasswordResetTests.cs: US3AS4AnUnconfirmedAccountIsToldToFinishSigningUp` |
| US3-AS2 a reset logs the player out everywhere, also in a second browser | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2AllSessionsOfTheAccountEnd` |
| US3-AS2 the locked message leads to the reset, which ends the lock | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2AResetEndsTheLock`, `W/routes/log-in/page.test.ts: shows only why a try failed, and keeps the address and the choice: %s` |
| US3-AS2 the page of a reset link has its field and texts, and opening it uses nothing | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2CheckingALinkDoesNotUseIt`, `E/browser/pages.spec.ts: SC-005 the reset page, with a link that works and one that does not` |
| US3-AS2 a refused new password is named at the field, and the link still works (and neither password nor token in the page or console) | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2ARefusedPasswordDoesNotUseUpTheLink`, `W/routes/reset-password/page.server.test.ts: shows what only the API finds wrong: %s`; nothing in the browser console: nothing |
| US3-AS2: 7 tests of replaced, expired, unknown links, and links that stop working while the page is open | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2OnlyTheNewestLinkWorks`, `A/PasswordResetTests.cs: US3AS2ALinkExpiresAfterAnHour`, `A/PasswordResetTests.cs: US3AS2AnUnknownLinkSaysSo`; focus on the heading: nothing |
| US3-AS1 a missing or wrong address is shown at its field | 002 US3-AS1 | `W/routes/forgot-password/page.server.test.ts: finds a wrong address without the API: %j` |
| US3-AS1 after 10 requests from one connection, the page says when to try again | 002 US3-AS1 | `A/PasswordResetTests.cs: FR010OneConnectionHasOneLimitForEmailRequests`, `W/routes/forgot-password/page.server.test.ts: says when to try again after too many requests` |
| US3-AS1 after 3 reset emails to one address, the page stays the same and the newest link works | 002 US3-AS1 | `A/PasswordResetTests.cs: FR010OneAddressGetsAtMost3ResetEmails` |
| US3-AS1 US3-AS2: 5 tests of a service that cannot be reached and a lost connection | 002 US3-AS1 US3-AS2 | `W/routes/forgot-password/page.server.test.ts: keeps the address when the API fails`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API`, `W/routes/reset-password/page.server.test.ts: shows a message above the form when the API fails after sending`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API`, `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j` |
| US3-AS2 a player who is logged in sees the same pages | 002 US3-AS2 | `E/browser/us3-reset.spec.ts: US3-AS2 after a reset, neither the Account link nor the back button shows the account` (the reset page while logged in) |
| US3-AS2 the login page always has the link to a reset, above the line to sign up | 002 US3-AS2 | the link: `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email`; its place: nothing |
| US3-AS2 only one message of arrival shows, and done wins over next | 002 US3-AS2 | `W/routes/log-in/page.server.test.ts: knows after %j whether the visitor has just set a new password` |
| FR-017 the three reset emails are in the language of the account, not of the page that asked | 002 FR-017 | `E/browser/emails-language.spec.ts: FR-017 FR-018 a sign-up email is in the language of the visitor, a reset email in that of the account` (the reset email); the password changed notice: `A/PasswordChangeTests.cs: US2AS1FR013TheNoticeIsInTheLanguageOfTheAccount`; the finish sign-up email: nothing |
| 4 tests: typed before the scripts had loaded, and a lost connection | 002 US3-AS1 US3-AS2 | `W/lib/action-form.test.ts: keeps everything when the web app does not answer: %j`, `W/routes/forms.test.ts: FR-004 every form sends by POST` |
| US3-AS1 US3-AS2 while sending, nothing can be changed or sent twice (2 tests) | 002 US3-AS1 US3-AS2 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` |
| SC-005: 2 tests of focus on a wrong field and announcements | 002 SC-005 | `W/lib/action-form.test.ts: checks everything before it sends, keeps the values and moves the focus` |
| SC-005: 5 tests of the keyboard through a reset | 002 SC-005 | the order of Tab: `E/browser/pages.spec.ts: SC-005 the page to ask for a password reset`, `E/browser/pages.spec.ts: SC-005 the reset page, with a link that works and one that does not`; the journey: nothing |
| SC-005 and FR-017 of every state of the request and reset pages (4 tests) | 002 SC-005 FR-017 | the forms, their empty-field errors and the link without a token: the same two tests in `pages.spec.ts`; sent, sending, too many, unreachable, replaced, used, expired, locked: nothing |
| FR-017 the texts of the reset pages are in the translation files | 002 FR-017 | the same two tests in `pages.spec.ts` |

### us6-base-page.spec.ts, us6-colour.spec.ts

| Case | From | Still covered by |
|---|---|---|
| 6 tests: accessibility and 320 pixels of /, /status and the unknown page | 001 US6-AS2 | `E/browser/pages.spec.ts: SC-005 the start page`, `E/browser/pages.spec.ts: SC-005 the page of an unknown address`, `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link` |
| keyboard on /status and the unknown page: skip link first, focus visible (2 tests) | 001 US6-AS2 | `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link`, `E/browser/pages.spec.ts: SC-005 the page of an unknown address` |
| US6-AS2 the reference of an unexpected error is drawn as in the design | 001 US6-AS2 | nothing |
| US6-AS2 an unexpected error shows our page: its accessibility and 320 pixels | 001 US6-AS2 | the same component: `E/browser/pages.spec.ts: SC-005 the page of an unknown address` |
| US6-AS2 a server error during a refresh shows our page, and trying again works | 001 US6-AS2 | no internal text: `E/browser/us6-base-page.spec.ts: US6-AS2 an unexpected error shows our page with a reference and no internal text`; trying again after it: nothing |
| US6-AS2 the lost-connection page is accessible in both modes and fits a small screen | 001 US6-AS2 | nothing |
| US6 FR-011 the base and error pages: texts in the translation files and in the test language (2 tests) | 001 FR-011 | `E/browser/us2-accessibility.spec.ts: SC-006 the status page, with its footer and the skip link`, `E/browser/pages.spec.ts: SC-005 the page of an unknown address`; the lost-connection page: nothing |
| US6 Exo 2 and Sofia Sans are loaded from the app itself | 001 US6 | nothing else loaded from another host: `E/browser/protection.spec.ts: FR-019 ${path} has every protection header`; the fonts and equal digit widths: nothing |

### outage/us2-database.spec.ts

| Case | From | Still covered by |
|---|---|---|
| SC-006 the status page with a stopped database has no accessibility errors, light and dark (2 tests) | 001 SC-006 | nothing |
| US2 FR-011 the message about a stopped database is in the test language too | 001 FR-011 | nothing |

### Counts

Browser and outage tests: 380 before. After the review, 100: 5 are the new tests of forms sent from another website and 1 is the test of the language of emails; the others keep, rename or merge earlier cases.

## T025: unit tests of the API and the web app

Places are as in security-coverage.md. Cases with the name of a test are its whole test; `n of m rows` are rows of a test that stays. `nothing` means that no test proves the case any more. "Only in the other order" means: of the two requests, the test starts the other one first.

### U/Common/ApiControllersTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ABodyThatCannotBeReadIsABadRequest` | 004 FR-005 FR-007 | `A/EndpointTests.cs: ABodyThatCannotBeReadIsABadRequest` |
| `ABodyIsReadInItsCharset` | 004 FR-005 FR-007 | nothing |
| `AnotherContentTypeOrCharsetIsUnsupported` | 004 FR-005 FR-007 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession`, `A/EndpointTests.cs: AnUnknownCharsetIsAnUnsupportedMediaType` |
| `AnActionIsPrivateAndOnlyAnotherContentTypeIsRefusedBeforeTheSession` | 004 FR-005 FR-007 | `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession`, `A/EndpointTests.cs: ABodyWithoutAContentTypeIsRefusedAfterTheSession`, `U/Common/Security/PrivateByDefaultTests.cs: EveryEndpointHasARequirement` |
| `ABodyThatIsTooLargeKeepsTheStatusOfTheWebServer` | 004 FR-005 FR-007 | nothing |
| `TheLogHasTheRouteWithItsFirstSlash` | 004 FR-005 FR-007 | `A/EndpointTests.cs: EachEndpointAnswersWithItsWholeAnswer` |

### U/Common/Cleanup/CleanupServiceTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ItRunsAtTheStartAndThenEveryHour` | 002 FR-008 FR-020 | `A/LimitTests.cs: RecordsAreDeletedAfter90Days` (that it runs by the clock; the exact hour: nothing) |
| `AStopEndsARunThatWaits` | 002 FR-008 FR-020 | nothing |

### U/Common/Cleanup/CleanupTests.cs

| Case | From | Still covered by |
|---|---|---|
| `UnconfirmedAccountsAndReservedNamesGoAfterExactly7Days` | 002 US1-AS4 FR-011 | `A/ConfirmEmailTests.cs: US1AS4AnUnconfirmedAccountIsDeleted7DaysAfterSignUp`, `A/SignUpTests.cs: FR011ANameIsHeldFor7DaysAfterTheLatestSignUp` |
| `ARecordOutlivesItsAccountAndGoesAfter90Days` | 002 FR-020, 003 FR-009 | `A/LimitTests.cs: RecordsAreDeletedAfter90Days`, `A/DeletedDataTests.cs: FR009SecurityRecordsStayWithoutTheAccountFor90Days` |
| `ADeletedAccountIsListedForExactly30Days` | 003 FR-007 | `A/DeletedDataTests.cs: FR007TheDeletedAccountIsListedFor30Days` |
| `ALinkGoes7DaysAfterItExpired` | 002 data model | `A/ConfirmEmailTests.cs: US1AS4ALinkIsDeleted7DaysAfterItExpired` |
| `ASessionGoesAfterExactlyItsTimeWithoutActivity` | 002 FR-008 FR-020 | `A/SessionTests.cs: FR008EndedSessionsAreDeleted` |
| `AnAccountStaysThatIsConfirmedOrSignsUpAgainMeanwhile` | 002 US1-AS4 | `U/Common/Cleanup/CleanupTests.cs: AnAccountStaysThatIsConfirmedMeanwhile` (renamed; "signs up again": nothing) |
| `ANameStaysThatIsReservedAgainMeanwhile` | 002 FR-011 | nothing |
| `LoginAttemptsStayWhenAnotherOneIsAddedMeanwhile` | 002 FR-009 | nothing |
| `ARecordOfALockedAccountDoesNotWaitForACleanupThatWaits` | 002 FR-008 FR-020 | nothing |
| `AChangeOfSeveralLinksAndTheCleanupDoNotWaitForEachOther` | 002 FR-008 FR-020 | nothing |
| `ADeletionOfSeveralSessionsAndTheCleanupDoNotWaitForEachOther` | 002 FR-008 FR-020 | nothing |
| `ARecordThatIsLockedWaitsForTheNextRunAndNotTheCleanup` | 002 FR-008 FR-020 | nothing |
| `SeveralRunsAtTheSameMomentDoNotFail` | 002 FR-008 FR-020 | nothing |

### U/Common/Email/EmailDeliveryTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AnEmailArrivesInTheMailbox` | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| `OverTheLimitOfAnAddressNoEmailIsSentAndOneRecordIsSaved` | 002 FR-010 | `A/LimitTests.cs: TheFourthLinkEmailToOneAddressIsNotSent`, `A/LimitTests.cs: AnAddressLimitIsRecordedOnceForEachWindow` |
| `AnEmailTakesOnePlaceForAllItsTriesAndKeepsItWhenAllFail` | 002 FR-010 | nothing |

### U/Common/Email/EmailSenderTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ARefusalOfTheServerIsAnError` | 002 plan | `U/Common/Email/EmailServiceTests.cs: ARefusalForGoodIsNotTriedAgain` |

### U/Common/Email/EmailServiceTests.cs

| Case | From | Still covered by |
|---|---|---|
| `EmailsArriveInTheOrderOfTheirRequests` | 002 plan | nothing |
| `AfterThreeTriesOneLineTellsTheKindAndTheRequest` | 002 plan, 001 FR-013 | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` |
| `ASilentMailServerHoldsUpTheOthersForAShortTime` | 002 plan | nothing |
| `AJobRunsAgainFromItsBeginningAndCanUndoItsChanges` | 002 plan | `U/Features/Accounts/AccountEmailsTests.cs: AFailedTryLeavesOnlyTheOlderLinkAndTheNextTryMakesANewOne` |
| `ANormalStopSendsWhatWaitsAlsoForItsNextTry` | 002 plan | `U/Features/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` |
| `ASilentMailServerDoesNotHoldUpAStopForLongerThanItsTime` | 002 plan | nothing |
| `TheWebServerStopsBeforeTheQueue` | 002 plan | nothing |

### U/Common/Email/EmailTextsTests.cs

| Case | From | Still covered by |
|---|---|---|
| `EscapedBracesAndBackslashesAreText` | 002 FR-017 | nothing |
| ATextThatCannotBeWrittenIsRefused, 2 of 5 rows | 002 FR-017 | the same test, with the rows that stay |

### U/Common/Errors/ApiErrorTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AFieldInsideAnotherHasTheNamesOfTheRequest` | 001 US4-AS3 | nothing (no endpoint has such fields) |
| `AnInvalidValueInTheAddressHasItsName` | 001 US4-AS3 | nothing (no endpoint has a value in its address) |
| `TheSameNameInTheAddressAndTheBodyIsOneField` | 001 US4-AS3 | nothing (no endpoint has a value in its address) |
| `ATextThatIsNoNumberIsABadRequest` | 001 US4-AS3 | `A/EndpointTests.cs: AValueOfAnotherTypeIsABadRequest` |
| `AnEndpointChoosesTheCode` | 001 US4-AS3 | `A/SessionTests.cs: US2AS2WrongDetailsAreRefused` |
| `AnEndpointChoosesTheCodesOfFields` | 001 US4-AS3 | `A/DisplayNameTests.cs: US3AS2TheNameOfAnotherAccountIsTaken` |
| `AWrongMethodKeepsTheAllowHeader` | 001 US4-AS3 | `A/EndpointTests.cs: AnotherMethodIsRefused` (the status; the Allow header: nothing) |
| `TheFormatDoesNotDependOnTheAcceptHeader` | 001 US4-AS3 | nothing |
| `ACallerWithAnUnusableTraceIdGetsANewOne` | 001 FR-013 | nothing |

### U/Common/Logging/RequestLogTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ARequestIsOneJsonLineWithTheTraceIdItCameWith` | 001 FR-013 | `U/Common/Logging/RequestLogTests.cs: ARequestIsOneJsonLineWithItsTraceIdAndNoHeaderQueryStringOrBody` (merged) |
| `NoHeaderBodyOrQueryStringIsLogged` | 001 FR-013 | `U/Common/Logging/RequestLogTests.cs: ARequestIsOneJsonLineWithItsTraceIdAndNoHeaderQueryStringOrBody` (merged) |
| `TheDurationIsTheRealOneInMilliseconds` | 001 FR-013 | nothing |
| `ValuesThatCannotBeReadAreNotLogged` | 001 FR-013 | `A/EndpointTests.cs: ABodyThatCannotBeReadIsABadRequest` (during development: nothing) |
| `ARequestThatFailsIsLoggedWithStatus500` | 001 FR-013 | `U/Common/Errors/ApiErrorTests.cs: AFailureIsLoggedOnceWithoutItsMessage` |

### U/Common/OpenApi/OpenApiTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheDocumentIsTheSameOnEveryComputer` | 001 FR-012 | verify:generated, which makes `v1.json` again |
| `TheStatusOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheSignUpOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheOperationsOfEmailLinksAreDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheOperationThatAsksForAResetIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheResetOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheConfirmOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheLogInOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheAccountOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheOperationThatChangesThePasswordIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheOperationThatChangesTheDisplayNameIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheDeletionOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `TheLogOutOperationIsDescribed` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `AnErrorHasTheAgreedFields` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |
| `AComponentStateIsOneOfTwoTexts` | 001 FR-012 | `v1.json`, which has the description and which verify:generated makes again |

### U/Common/Passwords/Argon2idHasherTests.cs

| Case | From | Still covered by |
|---|---|---|
| `OnlyTheRightPasswordIsAccepted` | 002 US2-AS1 US2-AS2 | `A/SessionTests.cs: US2AS1TheRightDetailsLogIn`, `A/SessionTests.cs: US2AS2WrongDetailsAreRefused` |
| ADamagedHashAcceptsNoPassword, 9 of 15 rows | 002 research | the same test, with the rows that stay |

### U/Common/Security/AccountLimitTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AnAccountHasItsNumberOfRequestsInAnHour` | 003 FR-011 | `A/DisplayNameTests.cs: FR011TheLimit` |
| `ARequestWithAWrongBodyCountsAndIsRefusedBeforeItsBodyIsChecked` | 003 FR-011 | `A/DisplayNameTests.cs: FR011RefusedChangesCount`, `A/LimitOrderTests.cs: AnotherContentTypeDoesNotCountForTheAccount` |
| `ARequestWithoutASessionDoesNotCount` | 003 FR-011 | nothing |
| `TheLimitBelongsToTheAccountAndNotToItsSessionOrConnection` | 003 FR-011 | `A/DisplayNameTests.cs: FR011TheLimitIsPerAccount` |
| `RequestsAtTheSameMomentCannotPassTheLimitTogether` | 003 FR-011 | `A/DisplayNameTests.cs: FR011ChangesAtTheSameMomentCannotPassTheLimit` |
| `AReachedLimitIsRecordedOnceInAnHourWithTheAccount` | 003 FR-011 | `A/DisplayNameTests.cs: FR010AReachedLimitIsRecorded` |
| `AnEndpointWithoutTheLimitNeitherCountsNorRefuses` | 003 FR-011 | nothing |
| `TheRefusalIsDescribed` | 003 FR-011 | `v1.json`, which has the description and which verify:generated makes again |

### U/Common/Security/ConnectionLimitTests.cs

| Case | From | Still covered by |
|---|---|---|
| `EachLimitHasItsNumberAndItsWindow` | 002 FR-010 | `A/LimitTests.cs: TheLimitForOneConnection`, `A/LoginLockTests.cs: FR010The31stAttemptFromOneConnectionIsRefused` |
| `ARequestThatBreaksARuleOfTheModelDoesNotCount` | 002 FR-010 | `A/LimitOrderTests.cs: OnlyAProperRequestTakesAPlace` |
| `ARequestThatOnlyTheEndpointRefusesCounts` | 002 FR-010 | `A/SignUpTests.cs: FR010ATakenNameCounts` |
| `AnIpv6ConnectionCountsByItsFirst64BitsAndIsRecordedWhole` | 002 FR-010 | `A/LimitTests.cs: AnIpv6ConnectionCountsByItsFirst64Bits` (the whole address in the record: nothing) |
| `ALimitIsRecordedOnceUntilItsWindowHasPassedSinceThatRecord` | 002 FR-010 | `A/LimitTests.cs: AConnectionLimitIsRecordedOnceForEachWindow` |

### U/Common/Security/LimitCleanupTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ARunThatFailsIsLoggedAndTheNextOneStillForgets` | 002 FR-010 | nothing |
| `AStopEndsItsTimer` | 002 FR-010 | nothing |

### U/Common/Security/PrivateByDefaultTests.cs

| Case | From | Still covered by |
|---|---|---|
| `OnlyTheExpectedEndpointsArePublicAndAllAreActions` | 002 FR-014 | `A/PrivateEndpointTests.cs: OnlyTheKnownEndpointsArePublic`, `U/Common/Security/PrivateByDefaultTests.cs: EveryEndpointHasARequirement` (renamed, now only what the API test cannot see) |
| `WithoutASessionAPrivateEndpointSaysOnlyThat` | 002 FR-014 | `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted`, `A/SessionTests.cs: FR014OnlyTheRightKeyCounts` |
| `ARefusedRequestHasItsLineInTheLog` | 002 FR-014 | nothing |
| `AnUnknownAddressAndAWrongMethodNeedNoSession` | 002 FR-014 | `A/ErrorTests.cs: US4AS3UnknownAddressIsNotFound`, `A/EndpointTests.cs: AnotherMethodIsRefused` |
| `OnlyAPrivateEndpointWithAPossibleKeyLooksForItsSession` | 002 FR-014 | nothing |
| `AForbiddenRequestHasTheSharedFormat` | 002 FR-014 | nothing (no endpoint forbids) |
| `OnlyAPrivateEndpointIsDescribedWithASessionAndItsRefusal` | 002 FR-014 | `A/PrivateEndpointTests.cs: EveryEndpointIsDescribed` |

### U/Common/Security/SecurityRecorderTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ARecordIsSavedOnlyWithTheTransactionOfTheCaller` | 002 FR-020 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `ALimitOfAnotherKeyIsRecordedOnceWithItsAccount` | 002 FR-020 | `A/LimitTests.cs: AnAddressLimitIsRecordedOnceForEachWindow`, `A/DisplayNameTests.cs: FR010AReachedLimitIsRecorded` |

### U/Common/Security/SlidingWindowTests.cs

| Case | From | Still covered by |
|---|---|---|
| `KeysDoNotShareTheirPlaces` | 002 FR-010 | `A/DisplayNameTests.cs: FR011TheLimitIsPerAccount`, `A/LimitTests.cs: AnIpv6ConnectionCountsByItsFirst64Bits` |
| `AKeyIsForgottenWhenItsPlacesHaveLeftTheWindow` | 002 FR-010 | `U/Common/Security/LimitCleanupTests.cs: EveryLimitForgetsAKeyAfterItsWindowWithoutAnotherRequest` |
| `RemovingOldPlacesForgetsThemAndKeepsThoseInTheWindow` | 002 FR-010 | `U/Common/Security/LimitCleanupTests.cs: EveryLimitForgetsAKeyAfterItsWindowWithoutAnotherRequest` (that newer places stay: nothing) |

### U/Common/Settings/ApiSettingsTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ValidSettingsAreBound` | 001 FR-007, 002 plan | the main path of every test in `A`, which starts with these settings |
| `TheLimitsAndTheTrustedNetworkHaveDefaults` | 001 FR-007, 002 plan | `A/LimitTests.cs: TheLimitForOneConnection` (the defaults of the limits for one connection; of the others: nothing) |
| `TheLimitsAndTheTrustedNetworkCanBeSet` | 001 FR-007, 002 plan | `A/LimitTests.cs: AnIpv6ConnectionCountsByItsFirst64Bits` (one limit; the others and the network: nothing) |
| `NoSettingIsNeededWhileTheOpenApiFileIsBuilt` | 001 FR-007, 002 plan | the build of the API itself |
| AWrongSettingIsNamedWithoutItsValue, 9 of 22 rows | 001 FR-007, 002 plan | the same test, with the rows that stay |

### U/Common/Validation/ValidationFilterTests.cs

| Case | From | Still covered by |
|---|---|---|
| `OnlyARequestWithRightFieldsTakesAPlaceInTheLimitOfTheConnection` | 004 FR-005 | `A/LimitOrderTests.cs: OnlyAProperRequestTakesAPlace` |
| `AnActionIsDescribedWithItsFieldsAndErrors` | 004 FR-005 | `v1.json`, which has the description and which verify:generated makes again |
| InvalidFieldsAreListedWithTheirCodesInTheirOrder, 2 of 4 rows | 004 FR-005 | the same test, with the rows that stay |

### U/Data/AccountDataTests.cs

| Case | From | Still covered by |
|---|---|---|
| `DeletingAnAccountDeletesItsLinksAndKeepsItsRecordsWithoutIt` | 003 FR-007 FR-009 | `A/DeletedDataTests.cs: SC002NothingOfTheAccountIsLeft`, `A/DeletedDataTests.cs: FR009SecurityRecordsStayWithoutTheAccountFor90Days` |
| `DeletingAnAccountDeletesItsSessionsAndNoOthers` | 003 FR-007 | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds`, `A/AccountDeletionTests.cs: SC003OnlyTheOwnAccountIsDeleted` |
| `AReservedNameBelongsToOneAccountAndGoesWithIt` | 003 FR-007 | `A/DeletedDataTests.cs: SC002NothingOfTheAccountIsLeft` (that the database refuses a second one: nothing) |
| `TheDatabaseRefusesASecondLinkWithTheSameToken` | 002 data model | nothing |
| `PurposesAreStoredWithTheNamesOfTheDataModel` | 002 data model | nothing |
| `TypesOfRecordsAreStoredWithTheNamesOfTheDataModel` | 002 FR-020 | `A/LoginLockTests.cs: FR020FailedLoginsAndTheLockAreRecorded`, `A/LimitTests.cs: ASignUpIsRecorded`, `A/AccountDeletionTests.cs: FR010ADeletionIsRecorded` |
| `LoginAttemptsKeepTheirTimesAndNeedNoAccount` | 002 FR-009 | `A/LoginLockTests.cs: US2AS3US2AS7SC004EveryAddressGetsTheSameAnswersBeforeAndDuringTheLock` |

### U/Data/TransactionsTests.cs

| Case | From | Still covered by |
|---|---|---|
| `OnlyACommitKeepsWhatTheRequestAddedAndChanged` | 004 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |

### U/Features/Accounts/AccountDeletionTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ADeletionRemovesEverythingAndSendsOneEmailToTheAddressAsItWasWritten` | 003 FR-007 SC-002 | `A/DeletedDataTests.cs: SC002NothingOfTheAccountIsLeft`, `A/AccountDeletionTests.cs: US1AS2FR007TheFinalEmail` |
| `AnErrorInTheLastStepChangesNothingAndSendsNothing` | 003 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `ADeletionGoesOnWhenTheBrowserHangsUp` | 003 US1-AS2 | nothing |
| `ALoginDuringADeletionFailsAsForAnUnknownAddress` | 003 US1-AS2 | `U/Features/Accounts/AccountDeletionTests.cs: ADeletionWaitsForWhatIsFirstAndStillLeavesNothing` (only in the other order) |
| `ALogoutDuringADeletionSucceedsWithoutARecord` | 003 US1-AS2 | `U/Features/Accounts/AccountDeletionTests.cs: ADeletionWaitsForWhatIsFirstAndStillLeavesNothing` (only in the other order) |
| `AResetDuringADeletionFindsItsLinkUnknown` | 003 US1-AS2 | `U/Features/Accounts/AccountDeletionTests.cs: ADeletionWaitsForWhatIsFirstAndStillLeavesNothing` (only in the other order) |
| `ASignUpDuringADeletionCreatesANewAccount` | 003 US1-AS2 | nothing |
| `ACleanupDuringADeletionDoesNotWaitAndLeavesItsRecordsForTheNextRun` | 003 US1-AS2 | nothing |
| `ASecondDeletionThatCountsItsAttemptAfterTheFirstAsksForALogin` | 003 US1-AS2 | `U/Features/Accounts/Services/CurrentPasswordTests.cs: AnAccountDeletedMeanwhileLeavesNoAttemptsBehind` |
| `OfTwoDeletionsThatHaveCheckedThePasswordOnlyOneDeletes` | 003 US1-AS2 | `U/Features/Accounts/Services/CurrentPasswordTests.cs: AnAccountDeletedMeanwhileLeavesNoAttemptsBehind` |
| `ADeletionThatHasCheckedTheOldPasswordIsRefusedAfterAReset` | 003 US1-AS2 | `U/Features/Accounts/Services/CurrentPasswordTests.cs: AHashThatChangesDuringTheCheckIsCheckedAgain` |
| `ADeletionWaitsForACleanupThatDeletesItsRecords` | 003 US1-AS2 | nothing |

### U/Features/Accounts/AccountEmailsTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ASignUpSendsTheConfirmationEmail` | 002 US1-AS1 | `A/SignUpTests.cs: US1AS1ValidDetailsGetAConfirmationEmail` |
| `AConfirmedAccountIsToldAboutASignUpButGetsNoLink` | 002 US1-AS3 | `A/SignUpTests.cs: US1AS3AConfirmedAccountDoesNotChangeAndItsOwnerIsTold` |
| `AnOlderLinkWorksUntilTheMailServerHasTheNewerOne` | 002 US1-AS4 | `U/Features/Accounts/AccountEmailsTests.cs: AFailedTryLeavesOnlyTheOlderLinkAndTheNextTryMakesANewOne` |
| `AConfirmedAccountGetsTheLinkToResetItsPassword` | 002 US3-AS1 | `A/PasswordResetTests.cs: US3AS1AConfirmedAccountGetsAResetLink` |
| `AnUnconfirmedAccountIsToldToFinishSigningUpAndGetsNoLink` | 002 US3-AS4 | `A/PasswordResetTests.cs: US3AS4AnUnconfirmedAccountIsToldToFinishSigningUp` |
| `AnAccountThatWasConfirmedBeforeTheNextTryGetsTheResetLinkInstead` | 002 US3-AS4 | nothing |
| `TheFinalEmailNeedsNoAccount` | 003 US1-AS2 | `A/AccountDeletionTests.cs: US1AS2FR007TheFinalEmail` |
| `ASignUpDuringTheSendingReplacesThatLinkToo` | 002 US1-AS6 | nothing |
| `ConfirmingWithTheOlderLinkDuringTheSendingUsesUpTheNewerOne` | 002 US1-AS2 | `U/Features/Accounts/Services/EmailLinkServiceTests.cs: UsingOneLinkUsesUpTheOthersOfItsPurpose` |
| `AResetDuringTheSendingUsesUpTheNewerLinkToo` | 002 US3-AS2 | `A/PasswordResetTests.cs: US3AS2ALinkOnItsWayDoesNotWorkAfterAReset` |
| `AnAccountThatWasConfirmedBeforeTheNextTryGetsNothingMore` | 002 US1-AS4 | nothing |
| `AnAccountThatIsDeletedDuringTheSendingIsNoProblem` | 003 US1-AS4 | `A/AccountDeletionTests.cs: US1AS4AWaitingResetEmailGivesNoLink` |
| `AJobWaitsForASignUpAndThenWritesAboutTheNewAccount` | 002 US1-AS6 | nothing |
| `AJobWaitsForAConfirmationAndThenSendsNothingAndTakesNoPlace` | 002 FR-010 | nothing |
| `ARequestOverTheLimitIsRecordedAndChangesNoLink` | 002 FR-010 | `A/LimitTests.cs: TheFourthLinkEmailToOneAddressIsNotSent`, `A/LimitTests.cs: AnAddressLimitIsRecordedOnceForEachWindow` |

### U/Features/Accounts/DisplayNameChangeTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AChangeKeepsAnotherNameThatIsReservedThroughTheAddressAndLogsNoName` | 001 FR-013, 003 SC-002 | `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` (that another reserved name stays: nothing) |
| `TenInvalidNamesUseUpTheLimitForAValidOne` | 003 FR-011 | `A/DisplayNameTests.cs: FR011RefusedChangesCount` |
| `AnErrorInTheLastStepChangesNothing` | 003 US3-AS1 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `AChangeWaitsForASignUpWithTheNameAndThenFindsItTaken` | 003 US3-AS2 | `U/Features/Accounts/Repositories/DisplayNameRepositoryTests.cs: ASecondCallerWithTheSameNameWaitsAndThenFindsItTaken` |
| `ASignUpWaitsForAChangeToTheNameAndThenFindsItTaken` | 003 US3-AS2 | `U/Features/Accounts/Repositories/DisplayNameRepositoryTests.cs: ASecondCallerWithTheSameNameWaitsAndThenFindsItTaken` |
| `ASignUpWithTheOwnAddressNeverKeepsTheNewNameReserved` | 003 US3-AS4 | nothing |
| `ADeletionAtTheSameMomentLeavesNoName` | 003 SC-002 | `U/Features/Accounts/AccountDeletionTests.cs: ADeletionWaitsForWhatIsFirstAndStillLeavesNothing` (merged, its row "name change") |

### U/Features/Accounts/EmailConfirmationTests.cs

| Case | From | Still covered by |
|---|---|---|
| `Of20WrongPasswordsAtTheSameMomentOnly5AreChecked` | 002 US1-AS7 | `A/ConfirmEmailTests.cs: US1AS7After5WrongPasswordsTheRightOneIsRefusedToo`, `A/LoginLockTests.cs: US2AS7Only5OfManyPasswordsAtTheSameMomentAreChecked` |
| `ALinkThatDoesNotWorkIsNotAnAttempt` | 002 US1-AS7 | nothing |
| `ConfirmingCountsTowardsTheLoginsOfAConnection` | 002 FR-010 | `A/LoginLockTests.cs: FR010LoginsAndConfirmationsCountTogether` |
| `ALinkThatStopsWorkingMeanwhileConfirmsNothing` | 002 US1-AS2 | `A/ConfirmEmailTests.cs: US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce` |
| `AWrongPasswordForAnAccountThatIsDeletedMeanwhileIsStillWrong` | 002 US1-AS7 | nothing |

### U/Features/Accounts/GetAccountTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AnAccountThatIsDeletedDuringTheRequestIsNotLoggedIn` | 003 US1-AS2 | nothing |

### U/Features/Accounts/PasswordChangeTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AChangeSendsOneNoticeAndLogsNoSecret` | 001 FR-013, 003 FR-005 | `A/PasswordChangeTests.cs: US2AS1FR005TheNotice`, `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` |
| `AnErrorInTheLastStepChangesNothingAndSendsNothing` | 003 US2-AS1 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `AChangeGoesOnWhenTheBrowserHangsUp` | 003 US2-AS1 | nothing |
| `AChangeLocksTheAccountBeforeAnythingElseAndHashesNothingAfterwards` | 003 US2-AS1 | nothing |
| OfTwoAtTheSameMomentTheSecondSeesWhatTheFirstDid, 6 of 11 rows | 003 US2-AS1 | the same test, with the rows that stay, `U/Features/Accounts/Services/CurrentPasswordTests.cs: AnAccountDeletedMeanwhileLeavesNoAttemptsBehind` (a deletion first), the other pairs: nothing |

### U/Features/Accounts/PasswordResetTests.cs

| Case | From | Still covered by |
|---|---|---|
| `NoLogLineHasTheTokenThePasswordOrTheAddress` | 001 FR-013 | `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` |
| `ALinkThatStopsWorkingDuringTheHashingChangesNothing` | 002 US3-AS2 | `U/Features/Accounts/PasswordResetTests.cs: ALinkThatIsUsedDuringTheHashingChangesNothing` (renamed; replaced, expired or deleted meanwhile: nothing) |
| `AResetLocksTheAccountBeforeAnythingElse` | 002 US3-AS2 | nothing |
| `ALoginThatHasCheckedTheOldPasswordWaitsForTheResetAndStartsNoSession` | 002 FR-013 | `U/Features/Sessions/LogInTests.cs: TheOldPasswordStartsNoSessionAfterAChange` |
| `ANewResetRequestDuringAResetGetsALinkThatWorks` | 002 US3-AS2 | nothing |
| `ANoticeThatFailsIsSentAgainAndTheResetStays` | 002 US3-AS3 | `U/Common/Email/EmailServiceTests.cs: AFailedEmailWaitsForItsNextTryWithoutHoldingUpTheOthers` |
| `AResetThatCannotBeSavedChangesNothingAndSendsNoNotice` | 004 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |

### U/Features/Accounts/Repositories/AccountLockTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheLockByIdReadsTheAccountAsItIsNowAndFindsNoneAfterItsDeletion` | 003 FR-002 | `U/Features/Accounts/Services/CurrentPasswordTests.cs: AHashThatChangesDuringTheCheckIsCheckedAgain`, `U/Features/Accounts/Services/CurrentPasswordTests.cs: AnAccountDeletedMeanwhileLeavesNoAttemptsBehind` |

### U/Features/Accounts/Repositories/DisplayNameRepositoryTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheNameOfAnAccountIsTakenForEveryoneButThatAccount` | 003 US3-AS2 | `A/DisplayNameTests.cs: US3AS2TheNameOfAnotherAccountIsTaken`, `A/SignUpTests.cs: US1AS5TheNameOfAnotherAccountIsTaken` |
| `AReservedNameIsTakenForEveryoneButItsAddress` | 003 US3-AS4, 002 FR-011 | `A/DisplayNameTests.cs: US3AS4TheNameReservedThroughTheOwnAddress`, `A/SignUpTests.cs: FR011ANameIsHeldAndFreedTheSameWayForEveryAddress` |

### U/Features/Accounts/Services/CurrentPasswordTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheRightPasswordClearsTheAttemptsAndSavesTheWork` | 003 FR-002 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` (its control case, in which the action succeeds) |
| `TheFifthWrongPasswordStartsTheLockAndLeavesTheSession` | 003 FR-002 | `A/PasswordChangeTests.cs: US2AS2FR002FiveWrongPasswordsLock`, `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock` |
| `WorkThatRefusesOrFailsChangesNothingButTheCounter` | 003 FR-002 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `NothingIsLockedWhileThePasswordIsChecked` | 003 FR-002 | nothing |
| `AnAccountThatIsGoneBeforeTheCheckCountsNoAttempt` | 003 FR-002 | nothing |
| AnAccountDeletedMeanwhileLeavesNoAttemptsBehind, 3 of 6 rows | 003 FR-002 | the same test, with the rows that stay |

### U/Features/Accounts/Services/EmailLinkServiceTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ALinkWorksForItsPurposeUntilItsTimeIsOver` | 002 FR-005 | `A/ConfirmEmailTests.cs: US1AS4ALinkExpiresAfter24Hours`, `A/PasswordResetTests.cs: US3AS2ALinkExpiresAfterAnHour`, `A/PasswordResetTests.cs: US3AS2ALinkWorksOnlyForItsOwnPurpose` |
| `OneStateCountsWhenSeveralApply` | 002 contracts | nothing |
| `OfUsesAtTheSameMomentOnlyOneSucceeds` | 002 FR-005 | `A/ConfirmEmailTests.cs: US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce` |
| `AReplacedLinkCannotBeUsedAndANewerOneIsNotReplaced` | 002 FR-005 | `A/ConfirmEmailTests.cs: US1AS4ALinkThatANewerOneReplacedSaysSo`, `A/PasswordResetTests.cs: US3AS2OnlyTheNewestLinkWorks` |

### U/Features/Accounts/SignUpTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AFieldHasEveryCodeThatApplies` | 002 US1-AS5 | `A/EndpointTests.cs: AFieldWithSeveralErrorsHasAllTheirCodes` |
| `ABrokenCharacterIsABadRequest` | 002 US1-AS5 | `A/SignUpTests.cs: US1AS5AnAddressWithANoncharacterIsNoInternalError`, `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode` (a broken half of a character: nothing) |
| `TheLengthOfAnAddressIsThatOfItsNormalForm` | 002 US1-AS5 | nothing |
| `ANewSignUpReplacesTheWholeUnconfirmedAccountAndItsLinks` | 002 US1-AS6 | `A/SignUpTests.cs: US1AS6OlderLinksStopWorking`, `U/Features/Accounts/EmailConfirmationTests.cs: TheOldPasswordDoesNotConfirmANewSignUp` |
| `AConfirmedAccountKeepsEverythingAndItsAddressHoldsOnlyTheLatestName` | 002 US1-AS3 FR-011 | `A/SignUpTests.cs: US1AS3AConfirmedAccountDoesNotChangeAndItsOwnerIsTold`, `A/SignUpTests.cs: FR011ANameIsHeldAndFreedTheSameWayForEveryAddress` |
| `ATakenNameTakesNoPlaceAndComesAlsoOverTheLimit` | 002 FR-011 | `A/SignUpTests.cs: SC004ATakenNameGetsTheSameAnswerForEveryAddress` |
| `PeopleWhoTakeOneNameAtTheSameMomentWaitForEachOther` | 002 FR-011 | `A/SignUpTests.cs: FR011OnlyOneGetsANameAtTheSameMoment` |
| `SignUpsThatShareNamesAndAddressesNeverFail` | 002 FR-011 | nothing |
| `ASignUpThatFailsLeavesNothingBehindAndFreesItsLocks` | 004 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |
| `ASignUpHoldsItsNameAlsoWhenTheCleanupDeletesTheOldOneMeanwhile` | 002 FR-011 | nothing |

### U/Features/Sessions/Contracts/SessionCookieTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ItLastsUntilTheBrowserClosesOr400Days` | 002 FR-012 | `A/SessionTests.cs: US2AS4TheCookieHasItsParts` |
| `RemovingItKeepsItsParts` | 002 FR-007 | `A/SessionTests.cs: US2AS5LoggingOutRemovesTheCookie` |

### U/Features/Sessions/LogInTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ALoginEndsOnlyTheSessionOfTheSameBrowser` | 002 FR-007 | `A/SessionTests.cs: FR007ALoginEndsTheOldSessionOfTheBrowser` |
| `AMissingChoiceToStayLoggedInIsRequired` | 002 US2-AS1 | `A/EndpointTests.cs: MissingAndNullFieldsAreRequired` |
| `LoginsAtTheSameMomentAllSucceedWhenOneOfThemReplacesTheHash` | 002 US2-AS1 | nothing |
| `ANewHashOfTheOldPasswordDoesNotReplaceANewPassword` | 002 FR-013 | `U/Features/Sessions/LogInTests.cs: TheOldPasswordStartsNoSessionAfterAChange` (merged) |

### U/Features/Sessions/LogOutTests.cs

| Case | From | Still covered by |
|---|---|---|
| `ASessionThatAnotherRequestEndsMeanwhileIsLoggedOutWithoutARecord` | 002 FR-007 | nothing |
| `ALogoutWaitsForTheDeletionOfItsAccountAndThenSucceedsWithoutARecord` | 002 FR-007 | nothing |
| `ASessionStaysWhenItsEndCannotBeRecorded` | 004 FR-007 | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` |

### U/Features/Sessions/Services/LoginLockTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheFifthWrongPasswordLocksFor15MinutesAndThenThereAre5More` | 002 FR-009 | `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock`, `A/LoginLockTests.cs: US2AS7TheLockEndsAfter15Minutes` |
| `AnAttemptCountsFor15Minutes` | 002 FR-009 | `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock` |
| `AttemptsCountBeforeTheirPasswordIsChecked` | 002 FR-009 | `A/LoginLockTests.cs: US2AS7Only5OfManyPasswordsAtTheSameMomentAreChecked` |
| `OfAttemptsAtTheSameMomentOnlyThoseThatAreLeftMayStart` | 002 FR-009 | `A/LoginLockTests.cs: US2AS7Only5OfManyPasswordsAtTheSameMomentAreChecked` |
| `AttemptsNeverFailWhileTheRowComesAndGoes` | 002 FR-009 | nothing |
| `ARightPasswordForgetsTheAttempts` | 002 FR-009 | `A/LoginLockTests.cs: FR009TheRightPasswordForgetsTheAttempts` |
| `FailuresAreRecordedWithTheAccountAndTheLockOnce` | 002 FR-020 | `A/LoginLockTests.cs: FR020FailedLoginsAndTheLockAreRecorded` |
| `AnAddressWithoutAnAccountIsRecordedWithoutOne` | 002 FR-020 | `A/LoginLockTests.cs: FR020FailedLoginsAndTheLockAreRecorded` |

### U/Features/Sessions/SessionLookupTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheKeyOfASessionGivesItsAccountAndOnlyItsHashIsStored` | 002 FR-014 | `A/SessionTests.cs: FR014EachPlayerGetsOnlyTheirOwnData`, `A/SessionTests.cs: FR012TheKeyStaysInTheCookie` |
| `ASessionEndsAfterExactlyItsTimeWithoutActivity` | 002 FR-008 | `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` |
| `APublicEndpointIsNoActivityAndWorksWithAnEndedSession` | 002 FR-008 | `A/SessionTests.cs: US2AS8PublicRequestsAreNoActivity` |
| `OnlyTheCookieOfTheWebAddressCounts` | 002 FR-012 | `U/Features/Sessions/SessionLookupTests.cs: OverHttpsOnlyTheExactNameOfTheCookieCounts` (renamed), `A/SessionTests.cs: FR012OverHttpsOnlyTheHostCookieCounts` |
| `AKeyInAnyOtherFormIsNoSession` | 002 FR-014 | `A/SessionTests.cs: FR014OnlyTheRightKeyCounts` |
| `OtherCookiesDoNotHideTheSession` | 002 FR-014 | nothing |
| `EndingASessionGivesItsAccountOnceAndLeavesTheOthers` | 002 FR-007 | `A/SessionTests.cs: US2AS5LoggingOutEndsTheSession` |
| `EndingNoSessionChangesNothing` | 002 FR-014 | `A/SessionTests.cs: FR014LoggingOutWithoutASession` |
| `ReplacingAllSessionsLeavesANewOneWithTheSameChoice` | 003 FR-005 | `A/PasswordChangeTests.cs: US2AS1TheSessionGoesOnWithANewKey`, `A/PasswordChangeTests.cs: US2AS1AllOtherSessionsEndAndOnlyTheNewPasswordWorks` |
| `WithoutItsOwnSessionAnAccountKeepsTheOthers` | 003 FR-005 | nothing |
| `ManyRequestsAtTheSameMomentAllWork` | 002 FR-014 | nothing |

### U/Features/Status/Services/StatusServiceTests.cs

| Case | From | Still covered by |
|---|---|---|
| `AFailureAfterTheLimitIsNotLeftUnobserved` | 001 US2-AS2 | nothing |

### U/Features/Status/StatusTests.cs

| Case | From | Still covered by |
|---|---|---|
| `TheTimeOfTheCheckComesFromTheTimeProvider` | 001 US2-AS1 | `A/StatusTests.cs: US2AS1WorkingApiAndDatabaseAreReportedWithVersionAndCheckTime` |
| `ASlowDatabaseIsUnavailableAfter2Seconds` | 001 US2-AS2 | `A/StatusTests.cs: US2AS2DatabaseThatStopsAnsweringIsReportedAsUnavailableInUnder3Seconds`, `U/Features/Status/Services/StatusServiceTests.cs: TheLimitCoversWorkThatBlocksBeforeTheFirstAwait` |
| `AWorkingDatabaseAddsNothingToTheLogButTheRequest` | 001 FR-013 | `A/EndpointTests.cs: EachEndpointAnswersWithItsWholeAnswer` |

### W/env.test.ts

| Case | From | Still covered by |
|---|---|---|
| needs no settings while the app is built | 001 FR-007 | the build of the web app itself |

### W/hooks.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| uses English without a chosen language | 002 FR-017 | `W/hooks.server.test.ts: answers in English and removes the choice %j when it is not allowed` |
| keeps the choice of a player language | 002 FR-017 | nothing (there is only English) |
| adds the protection headers to an answer, also to one whose headers cannot be changed | 002 FR-019 | `E/browser/protection.spec.ts: FR-019 ${path} has every protection header`, `E/browser/protection.spec.ts: FR-019 the redirect after signing up has every protection header` |
| writes null as the route of an unknown address | 001 FR-013 | nothing |
| also prints an unexpected error in full during development | 001 FR-013 | nothing |
| writes nothing more about a page that does not exist | 001 FR-013 | nothing |

### W/lib/action-form.test.ts

| Case | From | Still covered by |
|---|---|---|
| sends again without a change, because the server may have changed its mind | 002 plan | nothing |
| starts with the answer of the server when the form was sent without JavaScript | 002 plan | nothing (only a form sent before the scripts had loaded) |

### W/lib/errors.test.ts

| Case | From | Still covered by |
|---|---|---|
| tells which characters a password and a display name can have | 002 FR-002 FR-003 | nothing |

### W/lib/legal-sections.test.ts

| Case | From | Still covered by |
|---|---|---|
| names the product, its domain and the support address in the %s | 002 FR-016 | `W/routes/terms/page.test.ts: has every section in its order, with the settings in the texts`, `W/routes/privacy/page.test.ts: has every section in its order, with the settings in the texts` |
| says in the privacy policy that records with IP addresses are kept for 90 days | 002 FR-020, 003 FR-012 | `E/browser/account-deletion.spec.ts: FR-012 the privacy policy says what a deletion removes, what is kept and for how long` |

### W/lib/refresh.test.ts

| Case | From | Still covered by |
|---|---|---|
| says when the refresh ended in an error page, which SvelteKit does not | 001 US2-AS2 | `E/browser/us6-base-page.spec.ts: US6-AS2 a lost connection during a refresh shows our page, and trying again recovers` |
| is not busy any more after an unexpected failure | 001 US2-AS2 | nothing |

### W/lib/server/account.test.ts

| Case | From | Still covered by |
|---|---|---|
| returns the account of the player | 002 FR-014 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |

### W/lib/server/api.test.ts

| Case | From | Still covered by |
|---|---|---|
| makes no client when the web server cannot tell the address | 002 FR-010 | nothing |

### W/lib/server/headers.test.ts

| Case | From | Still covered by |
|---|---|---|
| keeps the policy that SvelteKit gave a page, and adds the other headers | 002 FR-019 | `E/browser/protection.spec.ts: FR-019 ${path} has every protection header` |
| protects a redirect, whose own headers cannot be changed | 002 FR-019 | `E/browser/protection.spec.ts: FR-019 the redirect after signing up has every protection header` |

### W/logs.test.ts

| Case | From | Still covered by |
|---|---|---|
| writes only the route when a link is opened | 001 FR-013 | `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` |
| writes only the route when an address is confirmed | 001 FR-013 | `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` |
| writes only the route after a failed try | 001 FR-013 | `W/hooks.server.test.ts: writes one line for a request, with its route instead of its address` |

### W/routes/account-deleted/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| says that the account is deleted and leads to the start page | 003 US1-AS2 | `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session`, `E/browser/pages.spec.ts: SC-004 the page after a deletion` |

### W/routes/account/delete/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| opens for a player, without the account in the page | 003 US1-AS1 | `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session` |
| leads to log in without a valid session, and then back | 003 FR-001 | `W/lib/server/account.test.ts: leads from %s without a valid session to %s` |
| opens the error page of a lost connection when the API cannot be reached | 003 US1-AS1 | `W/routes/account/page.server.test.ts: opens the error page of a lost connection when the API cannot be reached` (the account page) |
| does not ask for the account again after the form was sent | 003 US1-AS1 | nothing (only a form sent before the scripts had loaded) |
| deletes the account, removes the cookie as the API says and leads to the last page | 003 US1-AS2 | `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session` |
| asks to try again when the API cannot be reached | 003 US1-AS2 | `W/routes/account/delete/page.server.test.ts: explains %i %j above the form, and keeps the session`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |
| explains %i %j above the form, and keeps the session, 2 of 6 rows | 003 US1-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/account/delete/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| says what is removed and what is kept, and has a form that works without JavaScript | 003 US1-AS1 | `E/browser/account-deletion.spec.ts: US1-AS1 US1-AS2 US1-AS4 a player deletes the account with the password, which ends every session`, `E/browser/pages.spec.ts: SC-004 the deletion page` |
| cannot be changed or sent again while it deletes | 003 US1-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` (the logic; on this page: nothing) |
| shows at the field and above the form that the password is %s, 2 of 3 rows | 003 US1-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text for the field %s with the code %s` |
| says above the form why a try did not work: %s, 1 of 3 rows | 003 US1-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/account/display-name/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| has the current name, and no more of the account: %s | 003 US3-AS1 | `E/browser/display-name.spec.ts: US3-AS1 a free name is saved and shown in place of the old one` |
| leads to log in without a valid session, and then back | 003 FR-001 | `W/lib/server/account.test.ts: leads from %s without a valid session to %s` |
| opens the error page of a lost connection when the API cannot be reached | 003 US3-AS1 | `W/routes/account/page.server.test.ts: opens the error page of a lost connection when the API cannot be reached` (the account page) |
| opens without the name after the form was sent when the API %s | 003 US3-AS1 | nothing (only a form sent before the scripts had loaded) |
| says what to try when the API cannot be reached | 003 US3-AS1 | `W/routes/account/display-name/page.server.test.ts: explains %i %j above the form, and keeps the name`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |
| passes on %s and leads to the account, 2 of 4 rows | 003 US3-AS1 | the same test, with the rows that stay |
| shows at the field why %j was refused, and keeps it, 2 of 3 rows | 003 US3-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text for the field %s with the code %s` |
| explains %i %j above the form, and keeps the name, 2 of 5 rows | 003 US3-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/account/display-name/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows a form with the current name, between its text and the link back | 003 US3-AS1 | `E/browser/pages.spec.ts: SC-004 the display name page` |
| cannot be changed or sent again while it saves | 003 US3-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` (the logic; on this page: nothing) |
| shows at the field and above the form that the name is %s, 4 of 6 rows | 003 US3-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text for the field %s with the code %s` |
| says above the form why a try did not work: %s, 1 of 3 rows | 003 US3-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/account/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows the player's own account | 002 US2-AS6 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| leads to log in without a valid session | 002 FR-014 | `W/lib/server/account.test.ts: leads from %s without a valid session to %s` |
| logs out, removes the cookie as the API says and leads to the home page | 002 US2-AS5 | `E/browser/us2-log-in.spec.ts: US2-AS5 the back button after logging out does not show the account again`, `W/lib/server/session.test.ts: removes the cookie in the form that the browser accepts for %s` |

### W/routes/account/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows the account and a form to log out that works without JavaScript | 002 US2-AS6 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address`, `E/browser/pages.spec.ts: SC-005 the account page` |
| says above the account after a try without JavaScript that it failed | 002 US2-AS6 | `W/routes/account/page.test.ts: says above the account that the logout failed` (renamed) |
| leads to the deletion after everything else, apart from it | 003 US1-AS1 | `E/browser/pages.spec.ts: SC-005 the account page` (that the link is not loaded ahead: nothing) |

### W/routes/account/password/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| has the email address for password managers, and no more of the account: %s | 003 US2-AS1 | `W/routes/account/password/page.test.ts: tells a password manager the address of the account, without showing or sending it` |
| leads to log in without a valid session, and then back | 003 FR-001 | `W/lib/server/account.test.ts: leads from %s without a valid session to %s` |
| opens the error page of a lost connection when the API cannot be reached | 003 US2-AS1 | `W/routes/account/page.server.test.ts: opens the error page of a lost connection when the API cannot be reached` (the account page) |
| opens without the address after the form was sent when the API %s | 003 US2-AS1 | nothing (only a form sent before the scripts had loaded) |
| changes the password and gives the browser its new key, %s | 003 FR-005 | `E/browser/password-change.spec.ts: US2-AS1 a change keeps this browser logged in with a new key, ends all other sessions and tells the player by email` |
| says what to try when the API cannot be reached | 003 US2-AS1 | `W/routes/account/password/page.server.test.ts: explains %i %j above the form, and keeps the session`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |
| explains %i %j above the form, and keeps the session, 2 of 6 rows | 003 US2-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/account/password/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows an empty form that works without JavaScript, between its text and the link back | 003 US2-AS1 | `E/browser/pages.spec.ts: SC-004 the password page` |
| cannot be changed or sent again while it saves | 003 US2-AS1 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` (the logic; on this page: nothing) |
| shows at %s and above the form that it is %s, 6 of 8 rows | 003 US2-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text for the field %s with the code %s` |
| says above the form why a try did not work: %s, 1 of 3 rows | 003 US2-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |

### W/routes/base-page.test.ts

| Case | From | Still covered by |
|---|---|---|
| has the skip link, header, content and footer in this order | 001 US6-AS2 | `E/browser/us6-base-page.spec.ts: US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon` |
| links to the account page from the header, after the product name | 001 US6-AS2 | `E/browser/us6-base-page.spec.ts: US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon` |
| links to the terms and the privacy policy from the footer | 001 US6-AS2 | `E/browser/us6-base-page.spec.ts: US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon` |
| announces nothing at first, outside the content | 001 US6-AS2 | nothing |

### W/routes/confirm-email/new/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows what the API finds wrong with the address | 002 US1-AS4 | `W/routes/confirm-email/new/page.server.test.ts: finds a wrong address without the API: %j` (by our own check; by the API: nothing) |

### W/routes/confirm-email/new/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| asks for the address, and sends it without JavaScript | 002 US1-AS4 | `E/browser/pages.spec.ts: SC-005 the page to ask for a new confirmation link` |

### W/routes/confirm-email/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| does not check the link again after the form was sent | 002 US1-AS2 | nothing (only a form sent before the scripts had loaded) |
| shows a message above the form when the API cannot be reached after sending | 002 US1-AS2 | `W/routes/confirm-email/page.server.test.ts: explains %i %j with the message alone`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |

### W/routes/confirm-email/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| sends the password without JavaScript, to the address with the token | 002 US1-AS2 | `E/browser/us1-sign-up.spec.ts: US1-AS1 US1-AS2 a visitor signs up, confirms with the link of the email and the password, and logs in` |

### W/routes/error.test.ts

| Case | From | Still covered by |
|---|---|---|
| leads from an unknown page to the start page, without a reference | 001 US6-AS2 | `E/browser/us6-base-page.spec.ts: US6-AS2 an unknown address shows our page with status 404 and leads to the start page` |

### W/routes/forgot-password/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| asks for the email, and keeps the address so that a mistake can be seen | 002 US3-AS1 | `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email` |
| shows what the API finds wrong with the address | 002 US3-AS1 | `W/routes/forgot-password/page.server.test.ts: finds a wrong address without the API: %j` (by our own check; by the API: nothing) |
| keeps the address when the API cannot be reached | 002 US3-AS1 | `W/routes/forgot-password/page.server.test.ts: keeps the address when the API fails`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |

### W/routes/forgot-password/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| asks for the address, and sends it without JavaScript | 002 US3-AS1 | `E/browser/pages.spec.ts: SC-005 the page to ask for a password reset` |
| shows why a try failed above the form, when no field is wrong | 002 US3-AS1 | `W/routes/forgot-password/page.test.ts: shows why a try failed` |

### W/routes/layout.test.ts

| Case | From | Still covered by |
|---|---|---|
| gives every page the product name, the support address and the version of the app | 001 FR-007 | `E/browser/us6-base-page.spec.ts: US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon` |

### W/routes/log-in/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| logs in, gives the browser the new session and leads to the account | 002 US2-AS1 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| tells the API to keep the player logged in when the box is checked | 002 US2-AS4 | `E/browser/us2-log-in.spec.ts: US2-AS1 US2-AS4 US2-AS6 a visitor of the account page logs in, stays logged in and sees only their own name and address` |
| shows a message above the form when the API cannot be reached | 002 US2-AS1 | `W/routes/log-in/page.server.test.ts: explains %i %j, and keeps all but the password`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |
| knows after %j whether the visitor has just confirmed, 2 of 5 rows | 002 US2-AS1 | the same test, with the rows that stay |
| knows after %j whether the visitor has just set a new password, 3 of 5 rows | 002 US2-AS1 | the same test, with the rows that stay |
| knows after %j whether a page of the account needs the login, 7 of 14 rows | 002 US2-AS1 | the same test, with the rows that stay, `W/lib/server/return-address.test.ts: leads to the home page instead of %j` |
| leads after logging in at %j to %s, 1 of 4 rows | 002 US2-AS1 | the same test, with the rows that stay, `W/lib/server/return-address.test.ts: leads to the home page instead of %j` |

### W/routes/log-in/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows an empty form that works without JavaScript | 002 US2-AS1 | `E/browser/pages.spec.ts: SC-005 the login page` |
| offers a new password in the message of a lock | 002 US3-AS2 | `W/routes/log-in/page.test.ts: shows only why a try failed, and keeps the address and the choice: %s` |
| shows only why a try failed, and keeps the address and the choice: %s, 2 of 5 rows | 002 US2-AS1 | the same test, with the rows that stay, `W/lib/errors.test.ts: has a text of its own for %s` |
| announces why to log in after a navigation of type %s as %j, 1 of 3 rows | 002 US2-AS1 | the same test, with the rows that stay |

### W/routes/privacy/load.test.ts

| Case | From | Still covered by |
|---|---|---|
| gives the page the domain of the product and the version of its text | 002 FR-016 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account` |

### W/routes/privacy/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| has the title in the browser and as the heading | 002 FR-016 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account` |

### W/routes/reset-password/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| opens with the state of the link: %s | 002 US3-AS2 | `W/routes/confirm-email/page.server.test.ts: opens with the state of the link: %s` (shared code), `E/browser/us3-reset.spec.ts: US3-AS2 a used link says so and cannot set another password` |
| does not ask the API about a missing or too long link | 002 US3-AS2 | `W/routes/confirm-email/page.server.test.ts: does not ask the API about a missing or too long link` (shared code) |
| opens the error page of a lost connection when the API cannot be reached | 002 US3-AS2 | `W/routes/confirm-email/page.server.test.ts: opens the error page of a lost connection when the API cannot be reached` (shared code) |
| does not check the link again after the form was sent | 002 US3-AS2 | nothing (only a form sent before the scripts had loaded) |
| saves the password with the token of the address, and leads to log in | 002 US3-AS2 | `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email` |
| shows a message above the form when the API cannot be reached after sending | 002 US3-AS2 | `W/routes/reset-password/page.server.test.ts: shows a message above the form when the API fails after sending`, `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API` (nothing listens) |

### W/routes/reset-password/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| sends the password without JavaScript, to the address with the token | 002 US3-AS2 | `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS2 US3-AS3 a player who forgot the password sets a new one and is told by email` |
| shows why a try failed above the form, when the field is right: %s | 002 US3-AS2 | `W/routes/reset-password/page.test.ts: shows why a try failed` |
| cannot be changed while it is sent | 002 US3-AS2 | `W/lib/action-form.test.ts: is busy until the server has answered, and sends nothing else` (the logic; on this page: nothing) |

### W/routes/sign-up/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| sends what was typed to the API, and leads to the next page | 002 US1-AS1 | `E/browser/us1-sign-up.spec.ts: US1-AS1 US1-AS2 a visitor signs up, confirms with the link of the email and the password, and logs in` |
| asks for everything when nothing was sent, also for fields that are missing | 002 US1-AS5 | nothing |
| shows a taken name, and asks for the password again | 002 US1-AS5 | `E/browser/us1-sign-up.spec.ts: US1-AS5 a taken display name is shown at its field, and only the password is lost` |
| keeps what was typed when the API fails, and logs it | 002 US1-AS1 | `W/routes/sign-up/page.server.test.ts: keeps what was typed when nothing listens at the address of the API`, `W/routes/status/page.server.test.ts: says that the service is unavailable when the API %s, and logs why` |

### W/routes/sign-up/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| sends the form without JavaScript, and leaves the checks to us | 002 US1-AS1 | `W/routes/sign-up/page.test.ts: sends the versions that the page shows, and leaves the checks to us` (renamed) |
| shows the answer after a try without JavaScript | 002 US1-AS1 | `W/routes/sign-up/page.test.ts: shows why a try failed, and keeps all but the password` (renamed) |
| writes its texts from the translation files | 002 FR-017 | `E/browser/pages.spec.ts: SC-005 the sign-up page` |
| offers to log in to whoever has an account | 002 US1-AS1 | `E/browser/pages.spec.ts: SC-005 the sign-up page` |

### W/routes/sign-up/sent/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| says that an email is on its way, and that the password is needed again | 002 US1-AS1 | `E/browser/us1-sign-up.spec.ts: US1-AS1 US1-AS2 a visitor signs up, confirms with the link of the email and the password, and logs in`, `E/browser/pages.spec.ts: SC-005 the page after signing up` |
| says what to try without an email, with the page that helps | 002 US1-AS4 | `E/browser/pages.spec.ts: SC-005 the page after signing up` |

### W/routes/status/page.server.test.ts

| Case | From | Still covered by |
|---|---|---|
| shows a report with a working database | 001 US2-AS1 | `E/browser/us2-status.spec.ts: US2-AS1 the status page shows that the API and database work, and the version` |
| sends the trace of the request and the visitor's address to the API | 001 FR-013 | `E/browser/us2-logs.spec.ts: US2 FR-013 one request has the same trace ID in the web and API logs`, `W/lib/server/api.test.ts: sends the trace and the address of the visitor` |
| says that the service is unavailable when nothing listens at the address of the API | 001 US2-AS3 | `E/browser/us2-status.spec.ts: US2-AS3 without an API the page loads and says that the service is unavailable` |

### W/routes/status/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| leaves the landmark and the announcements to the layout | 001 US2-AS1 | `E/browser/us6-base-page.spec.ts: US6-AS2 ${path} has the base page: landmarks, header, footer and a browser icon` |

### W/routes/terms/load.test.ts

| Case | From | Still covered by |
|---|---|---|
| gives the page the domain of the product and the version of its text | 002 FR-016 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account` |

### W/routes/terms/page.test.ts

| Case | From | Still covered by |
|---|---|---|
| has the title in the browser and as the heading | 002 FR-016 | `E/browser/pages.spec.ts: SC-005 FR-016 ${path} can be read without an account` |

## T026: tests of the commands

Places: `E` = `tests/e2e`, `S` = `scripts`. "Nothing" means that no other test covers the case now.

### E/tooling/: setup, start, database and messages

| Case | From | Still covered by |
|---|---|---|
| The README gives one command to install and one to start | 001 US1-AS1 | nothing |
| A changed page and a changed API answer appear without a restart | 001 US1-AS2 | nothing |
| The running project keeps working while the unit tests run, and while the browser tests build | 001 US1-AS2 | nothing |
| A hand-made table survives a stop; a refused reset changes nothing; `db:reset --yes` removes the content (three tests) | 001 US1-AS4 | merged into one test in `E/tooling/us1-database.spec.ts` |
| A table of the browser tests' database is gone at their next start | 001 US1-AS4 | nothing |
| The browser tests still start after the login in `.env` has changed; `db:reset` after a changed password works or deletes nothing | 001 US1-AS4 | nothing |
| A refused `POSTGRES_USER` or `POSTGRES_DB` is named, not printed | 001 US1-AS3 | the test of `POSTGRES_PASSWORD` in `E/tooling/us1-login.spec.ts` |
| No command prints a part of a password with a `$` in it | 001 US1-AS3 | nothing |
| Ctrl+C during the checks reports no missing tool | 001 US1-AS3 | `S/programs.test.ts: stops a program that ignores Ctrl+C, and what it started` (the stop, not the message) |
| Setup or start names a missing tool (Node, pnpm, .NET SDK, Docker) | 001 US1-AS3 | nothing |
| Setup with an old Node or pnpm names it | 001 US1-AS3 | `S/tools.test.ts: names an old Node with the version needed`, `names a wrong pnpm and .NET SDK together` |
| Start says to start Docker when it is not running | 001 US1-AS3 | nothing |
| A missing setting is named with its file | 001 US1-AS3 | `S/settings.test.ts: names a missing or empty setting and the file to change` |
| Each other invalid setting is named with its file, not its value | 001 US1-AS3 | the one example in `E/tooling/us1-messages.spec.ts` |
| A used port is named with its setting and file, also on `::1` | 001 edge case | `S/start.test.ts: names every used port, its setting and the file to change` (not `::1`) |
| Start on a fresh copy, or without `.instance.env`, names the setup command | 001 US1-AS3 | `S/settings.test.ts: names the setup command when %s is missing` |
| A changed `PRODUCT_NAME` appears on the base page | 001 FR-007 | `E/support/checks.ts` reads the name from the settings, but nothing changes it |

### E/tooling/: checks, migrations, workflow and generated code

| Case | From | Still covered by |
|---|---|---|
| A run that ends without removing its clone leaves no folder and no program | 001 US3 | nothing |
| A model conflict resolved by keeping one side fails `verify:generated` | 001 US3 | `E/tooling/us3-migrations.spec.ts: two branches that change the model end in a git conflict or a failed check` (the conflict, not a wrong resolution) |
| The branch check accepts a feature branch or a fork's branch into develop, and a deleted fork | 001 FR-015 | `S/release-source.test.ts` (a deleted fork) |
| The branch check refuses `develop-2`, `fix/develop`, a deleted fork and an unreadable pull request into main | 001 FR-015 | `S/release-source.test.ts` (`Develop` only), `E/tooling/us3-workflow.spec.ts` (a feature branch and a fork) |
| Up-to-date generated code passes `verify:generated` | 001 US4-AS2 | the test of `verify` on a clean clone in `E/tooling/us3-workflow.spec.ts` |
| An outdated API description or client, design values, test language, or a file that Git does not know fails `verify:generated` | 001 US4-AS2 | `S/outdated.test.ts` (each kind of difference), and the changed API model in `E/tooling/us4-outdated.spec.ts` |

### E/tooling/: hooks, agents and worktrees

| Case | From | Still covered by |
|---|---|---|
| An edited Svelte file, or a new file with a space in its name, is formatted | 001 US5 | the TypeScript and C# test in `E/tooling/us5-hooks.spec.ts` |
| Generated, ignored, unknown and outside files stay as they are; a half written or deleted file never blocks | 001 US5 | nothing |
| The fast checks run again for background tasks, untracked and uncommitted files | 001 US5 | `S/claude-hooks.test.ts` (another agent at work, and a rerun after a change or commit) |
| The settings run the format hook, the fast checks and deny generated code (three tests) | 001 US5 | merged into one test in `E/tooling/us5-hooks.spec.ts` |
| `CLAUDE.md` points to the constitution and roadmap, and has a command for every task | 001 FR-004, FR-018 | nothing; that each listed command exists is still tested |
| The reviewer checks against the constitution and spec | 001 US5-AS2 | nothing |
| The reviewer has no tool that edits files | 001 FR-019 | the test of each agent's tool list in `E/tooling/us5-agents.spec.ts` |
| Browser and Penpot tools are in `.mcp.json`; GitHub is reached through `gh` | 001 US5-AS3 | nothing |
| Every task has one owner, and acceptance tests come before build tasks | 001 US5-AS4 | nothing; the task template says both |
| The source commit and licence of the skills are recorded | 001 FR-020 | nothing |
| Two plain clones share no database | 001 US5-AS5 | `S/instance.test.ts: gives a second clone and a worktree their own names` |

### E/tooling/: tests of the helpers, and one example

| Case | From | Still covered by |
|---|---|---|
| The clone helper: uncommitted work, worktrees, no push back (three tests) | helper | merged into one test in `E/tooling/clone-helper.spec.ts` |
| The clone helper: file and folder swaps, executable bit, removal, failed clone, default source, own ports | helper | nothing |
| No setting of the checkout reaches a clone (two tests) | helper | one test in `E/tooling/commands-helper.spec.ts` |
| The accessibility check ignores advice that is not part of WCAG | helper | nothing; a stricter helper cannot make a test pass wrongly |
| The lock and the waiting for an app stack | helper | nothing; a broken lock makes tests fail, not pass |
| The example page test (`E/browser/example.spec.ts`) | helper | `E/tooling/accessibility-helper.spec.ts` |
