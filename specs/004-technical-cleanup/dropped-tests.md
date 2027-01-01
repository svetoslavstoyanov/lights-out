# Dropped test cases

For FR-011. Places are as in [security-coverage.md](security-coverage.md).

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
| US1-AS5 a wrong address for a new link is shown at its field and stays | 002 US1-AS5 | the same test with JavaScript; web server: `W/routes/confirm-email/new/page.server.test.ts: shows what the API finds wrong with the address` |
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
| US3-AS1 a missing or wrong address is shown at its field | 002 US3-AS1 | the same test with JavaScript; web server: `W/routes/forgot-password/page.server.test.ts: shows what the API finds wrong with the address` |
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
| wrong current passwords count towards the login lock, the player stays logged in, and a reset ends it (password-change) | 003 US2-AS2 FR-002 | `A/PasswordChangeTests.cs: US2AS2FR002FiveWrongPasswordsLock`<br>`A/PasswordChangeTests.cs: FR002AResetEndsTheLock`<br>`E/browser/password-change-accessibility.spec.ts: SC-004 password change: no accessibility errors in light and dark mode, and every state fits 320 pixels` (locked state, and the player opens the page again) |
| the last step of the name limit test: over the limit, the page says when to try again (display-name) | 003 FR-011 | the same test with JavaScript, in the same test |

## Counts

138 test runs removed, and one step of a test. 6 tests with JavaScript replace the 6 redirect tests.
