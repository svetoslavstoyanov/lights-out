# Security, data protection and permission rules of 001 to 003

For FR-010, FR-015 and SC-004. "Stays" is the test that covers the rule under FR-008. "Also at" are other levels that story 3 may trim.

Places: `A` = `apps/api/tests/LightsOut.Api.AcceptanceTests`, `U` = `apps/api/tests/LightsOut.Api.Tests`, `W` = `apps/web/src`, `E` = `tests/e2e`.

## Access checks

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Private by default (002 FR-014) | every endpoint | `A/PrivateEndpointTests.cs: OnlyTheKnownEndpointsArePublic`<br>`A/PrivateEndpointTests.cs: EveryEndpointIsDescribed` | `U/Sessions/PrivateByDefaultTests.cs: OnlyTheExpectedEndpointsArePublicAndAllAreInTheGroup` |
| Only with a valid session (002 FR-014) | see the account | `A/SessionTests.cs: FR014OnlyTheRightKeyCounts` | `W/routes/account/page.server.test.ts: leads to log in without a valid session` |
| Only the own account (002 FR-014) | see the account | `A/SessionTests.cs: FR014EachPlayerGetsOnlyTheirOwnData` | `E/browser/us2-log-in.spec.ts: FR-014 a second player in the same browser never sees the first player's account` |
| Only with a valid session (003 FR-001) | delete | `A/AccountDeletionTests.cs: SC003WithoutASessionNothingIsDeleted` | `W/routes/account/delete/page.server.test.ts: leads to log in without a valid session, and then back` |
| Only the own account (003 FR-001) | delete | `A/AccountDeletionTests.cs: SC003OnlyTheOwnAccountIsDeleted` | |
| Only with a valid session (003 FR-001) | change password | `A/PasswordChangeTests.cs: SC003WithoutASessionNothingIsChanged` | `W/routes/account/password/page.server.test.ts: leads to log in without a valid session, and then back` |
| Only the own account (003 FR-001) | change password | `A/PasswordChangeTests.cs: SC003OnlyTheOwnPasswordIsChanged` | |
| Only with a valid session (003 FR-001) | change name | `A/DisplayNameTests.cs: SC003WithoutASessionNothingIsChanged` | `W/routes/account/display-name/page.server.test.ts: leads to log in without a valid session, and then back` |
| Only the own account (003 FR-001) | change name | `A/DisplayNameTests.cs: SC003OnlyTheOwnNameIsChanged` | |
| Logout needs no session and harms no other (002 FR-014) | log out | `A/SessionTests.cs: FR014LoggingOutWithoutASession` | |
| Confirmed before first login (002 FR-004) | log in | `A/SessionTests.cs: US2AS3AnUnconfirmedAccountCannotLogIn` | |
| Confirming needs the password (002 FR-004) | confirm | `A/ConfirmEmailTests.cs: US1AS7AWrongPasswordLeavesTheAccountUnconfirmedAndTheLinkWorking` | |
| A return address of another website is ignored (002 edge case) | log in | `W/lib/server/return-address.test.ts: leads to the home page instead of %j` | `W/routes/log-in/page.server.test.ts: leads after logging in at %j to %s`<br>`E/browser/us2-log-in.spec.ts: US2-AS1 next=${JSON.stringify(next)} leads to the home page` |

## Sessions

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Ends after its idle time (002 FR-008) | any private request | `A/SessionTests.cs: US2AS8ASessionEndsWithoutActivity` | `U/Sessions/SessionLookupTests.cs: ASessionEndsAfterExactlyItsTimeWithoutActivity` |
| Public pages are no activity (002 FR-008) | public request | `A/SessionTests.cs: US2AS8PublicRequestsAreNoActivity` | |
| Logout ends it at once (002 FR-007) | log out | `A/SessionTests.cs: US2AS5LoggingOutEndsTheSession` | `E/browser/us2-log-in.spec.ts: US2-AS5 logging out leads to the home page and ends the session on the server` |
| Back button after logout shows nothing (002 US2-AS5) | log out | `E/browser/us2-log-in.spec.ts: US2-AS5 the back button after logging out does not show the account again` | browser only |
| A login ends the old session and takes no planted key (002 FR-007) | log in | `A/SessionTests.cs: FR007ALoginDoesNotTakeOverAKey`<br>`A/SessionTests.cs: FR007ALoginEndsTheOldSessionOfTheBrowser` | |
| A reset ends all sessions (002 FR-013) | reset | `A/PasswordResetTests.cs: US3AS2AllSessionsOfTheAccountEnd` | `E/browser/us3-reset.spec.ts: US3-AS2 a reset logs the player out everywhere, also in a second browser` |
| Back button after a reset shows nothing (002 FR-013) | reset | `E/browser/us3-reset.spec.ts: US3-AS2 after a reset, neither the Account link nor the back button shows the account` | browser only |
| A change ends other sessions and renews the key (003 FR-005) | change password | `A/PasswordChangeTests.cs: US2AS1AllOtherSessionsEndAndOnlyTheNewPasswordWorks`<br>`A/PasswordChangeTests.cs: US2AS1TheSessionGoesOnWithANewKey` | |
| A deletion ends all sessions (003 FR-007) | delete | `A/AccountDeletionTests.cs: US1AS2EverySessionEnds` | |
| No old password works after a change at the same moment (002 FR-013) | log in | `U/Sessions/LogInTests.cs: TheOldPasswordStartsNoSessionAfterAChange` | |

## Login lock and rate limits

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Lock after 5 failures (002 FR-009) | log in | `A/LoginLockTests.cs: US2AS7Only5FailuresWithin15MinutesLock` | `U/Security/LoginLockTests.cs: TheFifthWrongPasswordLocksFor15MinutesAndThenThereAre5More` |
| Lock after 5 failures (002 FR-004) | confirm | `A/ConfirmEmailTests.cs: US1AS7After5WrongPasswordsTheRightOneIsRefusedToo` | |
| Lock after 5 failures (003 FR-002) | delete | `A/AccountDeletionTests.cs: US1AS3FR002FiveWrongPasswordsLock` | |
| Lock after 5 failures (003 FR-002) | change password | `A/PasswordChangeTests.cs: US2AS2FR002FiveWrongPasswordsLock` | |
| Attempts at the same moment cannot pass the lock (002 FR-009) | log in | `A/LoginLockTests.cs: US2AS7Only5OfManyPasswordsAtTheSameMomentAreChecked` | |
| 30 attempts per connection (002 FR-010) | log in | `A/LoginLockTests.cs: FR010The31stAttemptFromOneConnectionIsRefused` | `E/browser/us2-log-in.spec.ts: FR-010 after 30 logins from one connection, the page says when to try again` |
| Counts as a login attempt (002 FR-010) | confirm | `A/LoginLockTests.cs: FR010LoginsAndConfirmationsCountTogether` | `A/ConfirmEmailTests.cs: FR010ThePasswordsOfTheConfirmationPageCountAsLoginAttempts`<br>`E/browser/us1-keeping.spec.ts: FR-010 after 30 password attempts from one connection, confirming says when to try again` |
| Counts as a login attempt (003 FR-002) | delete | `A/AccountDeletionTests.cs: FR002DeletionsAndLoginsShareTheLimitOfAConnection` | `A/AccountDeletionTests.cs: FR002The31stEntryFromOneConnectionIsRefused` |
| Counts as a login attempt (003 FR-002) | change password | `A/PasswordChangeTests.cs: FR002ChangesAndLoginsShareTheLimitOfAConnection` | |
| 10 sign-ups per connection (002 FR-010) | sign up | `A/LimitTests.cs: TheLimitForOneConnection` | `E/browser/us1-keeping.spec.ts: FR-010 after 10 sign-ups from one connection, the page says when to try again and keeps the rest` |
| 10 email requests per connection (002 FR-010) | new confirmation link | `A/LimitTests.cs: TheLimitForOneConnection` | `E/browser/us1-keeping.spec.ts: FR-010 after 10 requests for a new link from one connection, the page says when to try again` |
| 10 email requests per connection (002 FR-010) | ask for a reset | `A/PasswordResetTests.cs: FR010OneConnectionHasOneLimitForEmailRequests` | `E/browser/us3-reset.spec.ts: US3-AS1 after 10 requests from one connection, the page says when to try again` |
| 3 emails per hour to an address (002 FR-010) | sign up | `A/LimitTests.cs: ASignUpOverTheLimitOfAnAddressChangesNothing` | |
| 3 emails per hour to an address (002 FR-010) | new confirmation link | `A/LimitTests.cs: TheFourthLinkEmailToOneAddressIsNotSent` | |
| 3 emails per hour to an address (002 FR-010) | ask for a reset | `A/PasswordResetTests.cs: FR010OneAddressGetsAtMost3ResetEmails` | `E/browser/us3-reset.spec.ts: US3-AS1 after 3 reset emails to one address, the page stays the same and the newest link works` |
| 10 name changes per hour (003 FR-011) | change name | `A/DisplayNameTests.cs: FR011TheLimit` | `E/browser/display-name.spec.ts: FR-011 after 10 submitted names in an hour, also refused ones, the page says when to try again and keeps the typed name` |
| A limit counts only proper requests, after the session and the fields (004 FR-007) | every limit | `A/LimitOrderTests.cs: OnlyAProperRequestTakesAPlace`<br>`A/DisplayNameTests.cs: FR011RefusedChangesCount`<br>`A/LimitOrderTests.cs: AnotherContentTypeDoesNotCountForTheAccount` | |
| The address of the visitor cannot be faked (002 FR-010) | every limit | `A/LimitTests.cs: ACallerFromAnotherComputerCannotFakeItsAddress` | `W/lib/server/api.test.ts: sends nothing else that the browser sent` |

## Not revealing whether an address has an account

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Same answer (002 FR-011) | sign up | `A/SignUpTests.cs: SC004EveryAddressGetsTheSameAnswer`<br>`A/SignUpTests.cs: SC004ATakenNameGetsTheSameAnswerForEveryAddress` | `E/browser/us1-sign-up.spec.ts: US1-AS3 an address with a confirmed account gets the same page, and its owner an email` |
| Same answer, also locked (002 FR-011) | log in | `A/LoginLockTests.cs: US2AS3US2AS7SC004EveryAddressGetsTheSameAnswersBeforeAndDuringTheLock` | `E/browser/us2-log-in.spec.ts: US2-AS2 US2-AS3 wrong details and an unconfirmed account get the same message, link and title` |
| Same time (002 FR-011) | log in | `U/Sessions/LogInTests.cs: EveryFailedLoginWaitsForAPasswordCheck` | |
| Same answer (002 FR-011) | ask for a reset | `A/PasswordResetTests.cs: US3AS1SC004EveryAddressGetsTheSameAnswer` | `E/browser/us3-reset.spec.ts: US3-AS1 US3-AS4 SC-004 a confirmed, an unconfirmed, a locked and an unknown address get the same page` |
| Same time (002 FR-011) | ask for a reset | `A/PasswordResetTests.cs: FR011TheAnswerDoesNotWaitForTheAccount` | |
| Same answer (002 FR-011) | new confirmation link | `A/ConfirmEmailTests.cs: US1AS4SC004AskingForALinkAnswersTheSameForEveryAddress` | `E/browser/us1-sign-up.spec.ts: US1-AS4 asking for a new link says the same for every address` |
| Limits show nothing (002 FR-010) | email requests | `A/LimitTests.cs: LinkRequestsDoNotShowWhetherAnAddressHasAnAccount` | |
| Same time (002 FR-011) | sign up | `A/SignUpTimeTests.cs: ASignUpSendsAsManyQueriesForEveryAddress`<br>`A/SignUpTimeTests.cs: ASignUpHashesThePasswordForEveryAddress` | |
| Same time (002 FR-011) | new confirmation link | `A/ConfirmEmailTests.cs: FR011TheAnswerForANewLinkDoesNotWaitForTheAccount` | |

## No secrets in logs, web addresses, pages or the repository

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Logs have no header, body or query (001 FR-013) | every API request | `A/EndpointTests.cs: EachEndpointAnswersWithItsWholeAnswer`<br>`A/EndpointTests.cs: ABodyThatCannotBeReadIsABadRequest` | `U/Logging/RequestLogTests.cs: NoHeaderBodyOrQueryStringIsLogged`<br>`E/browser/us2-logs.spec.ts: US2 FR-013 a password, token and cookie appear in neither log` |
| Logs of API and web (001 FR-013, 003 SC-002) | reset, name, password, deletion, login | `E/browser/us2-logs.spec.ts: US3 FR-013 and 003 SC-002 no password, token, address or name appears in either log` | `U/Accounts/PasswordResetTests.cs: NoLogLineHasTheTokenThePasswordOrTheAddress`<br>`U/Accounts/PasswordChangeTests.cs: AChangeSendsOneNoticeAndLogsNoSecret`<br>`U/Accounts/DisplayNameChangeTests.cs: AChangeKeepsAnotherNameThatIsReservedThroughTheAddressAndLogsNoName` |
| Logs (001 FR-013) | confirm | `U/Accounts/EmailConfirmationTests.cs: NoLogLineHasTheTokenThePasswordOrTheAddress` | `W/logs.test.ts: writes only the route when an address is confirmed` |
| Logs (001 FR-013) | failed email | `U/Accounts/AccountEmailsTests.cs: TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress` | `U/Email/EmailServiceTests.cs: AfterThreeTriesOneLineTellsTheKindAndTheRequest` |
| Logs of the web server have routes, not addresses (001 FR-013) | every page | `W/hooks.server.test.ts: writes one line for a request, with its route instead of its address` | |
| No internal text in errors (001 FR-010) | every request | `A/ErrorTests.cs: US4AS3UnexpectedFailureIsAnInternalErrorWithoutItsText`<br>`A/StatusTests.cs: AnswerHasNoConnectionDetailsOrFailureText` | |
| The session key is only in the cookie (002 FR-012) | log in, account, log out | `A/SessionTests.cs: FR012TheKeyStaysInTheCookie` | `E/browser/us2-log-in.spec.ts: US2-AS4 FR-012 no page script, page, address or storage has the session key` (the only browser proof) |
| Password stays out of pages (002 US1-AS5) | sign up | `W/routes/sign-up/page.server.test.ts: finds wrong details without the API, and keeps what was typed` | |
| Password stays out of pages | log in | `W/routes/log-in/page.server.test.ts: explains %i %j, and keeps all but the password` | |
| Password and token stay out of the answer | confirm | `W/routes/confirm-email/page.server.test.ts: confirms with the token of the address and the password, and leads to log in` | |
| Password and token stay out of the answer | reset | `W/routes/reset-password/page.server.test.ts: shows a message above the form when the API fails after sending` | |
| Password stays out of the answer | change password | `W/routes/account/password/page.server.test.ts: shows a wrong current password at its field, with a text of its own` | |
| Password stays out of the answer | delete | `W/routes/account/delete/page.server.test.ts: shows a wrong password at its field, with a text of its own` | |
| A password manager field is not sent (003 plan) | change password | `W/routes/account/password/page.test.ts: tells a password manager the address of the account, without showing or sending it` | |
| Forms send by POST (004 FR-004) | every form | `W/routes/forms.test.ts: FR-004 every form sends by POST`<br>`W/routes/forms.test.ts: FR-004 no button changes the method of its form` | |
| No secret in the repository (001 FR-006, FR-014) | every commit | `E/tooling/us3-problems.spec.ts: US3-AS2 SC-004 a made-up key fails verify:secrets`<br>`E/tooling/us3-problems.spec.ts: US3-AS2 SC-004 a key that was committed and removed again still fails verify:secrets` | |
| No email leaves a developer's computer (001 FR-012) | every email | `E/tooling/us1-mail.spec.ts: FR-012 a message is caught by the local mail server, which cannot pass it on` | |
| The password of the mail server goes only over encryption | every email | `U/Email/EmailSenderTests.cs: APasswordIsNeverSentToAServerWithoutEncryption`<br>`U/Email/EmailSenderTests.cs: ACertificateThatNobodyTrustsIsRefused` | |

## Requests from other websites

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Refused (002 research 11) | log in | `E/browser/us2-log-in.spec.ts: US2-AS1 a login form sent from another website is refused and starts no session` | |
| Refused (002 research 11) | log out | `E/browser/us2-log-in.spec.ts: US2-AS5 a logout form sent from another website is refused and the player stays logged in` | |
| Refused (003 FR-001) | delete | `E/browser/account-deletion.spec.ts: US1-AS2 a deletion sent from another website is refused and deletes nothing` | `A/AccountDeletionTests.cs: FR001OnlyJsonDeletes` |
| Refused (003 FR-001) | change password | `E/browser/password-change.spec.ts: US2-AS1 a password change sent from another website is refused and changes nothing` | `A/PasswordChangeTests.cs: FR001OnlyJsonChanges` |
| Refused (003 FR-001) | change name | `E/browser/display-name.spec.ts: US3-AS1 a name change sent from another website is refused and changes nothing` | `A/DisplayNameTests.cs: FR001OnlyJsonChanges` |
| Refused (002 research 11) | sign up | **No test** | |
| Refused (002 research 11) | confirm | **No test** | |
| Refused (002 research 11) | new confirmation link | **No test** | |
| Refused (002 research 11) | ask for a reset | **No test** | |
| Refused (002 research 11) | reset | **No test** | |

The API takes only JSON for every action, which `A/EndpointTests.cs: AnotherContentTypeIsRefusedBeforeTheSession` proves. That is the second protection behind this one.

The five actions without a test use the same check of SvelteKit as the five with one. The web server is what refuses, so only a browser test or a request to it can prove it.

## Security headers and cookies

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Headers on every page (002 FR-019, 003 FR-013) | every page | `E/browser/protection.spec.ts: FR-019 ${path} has every protection header` | `W/lib/server/headers.test.ts: keeps the policy that SvelteKit gave a page, and adds the other headers` |
| Headers on error pages (002 FR-019) | unexpected error, refused form | `E/browser/protection.spec.ts: FR-019 the page of an unexpected error has every protection header`<br>`E/browser/protection.spec.ts: FR-019 the page of a refused form has every protection header` | |
| Added scripts do not run (002 FR-019) | every page | `E/browser/protection.spec.ts: FR-019 a script added to ${path} does not run`, with its control test without a policy | |
| No frame of another website (002 FR-019) | login page | `E/browser/protection.spec.ts: FR-019 another website cannot show the login address in a frame`, with its control test without a policy | |
| A new nonce for each page (002 FR-019) | every page | `E/browser/protection.spec.ts: FR-019 each page gets a new nonce` | |
| HTTPS only, over HTTPS (002 FR-019) | every page | `W/lib/server/headers.test.ts: on %s, sends Strict-Transport-Security: %s` | |
| Headers on redirects (002 FR-019) | sign up | `E/browser/protection.spec.ts: FR-019 the redirect after signing up has every protection header` | `W/lib/server/headers.test.ts: protects a redirect, whose own headers cannot be changed` |
| Headers on redirects (002 FR-019) | private page, log in, log out | `E/browser/protection.spec.ts: FR-019 the redirects of the account page, of logging in and of logging out have every protection header` | |
| Headers on redirects (002 FR-019) | reset | `E/browser/protection.spec.ts: FR-019 the redirect after a password reset has every protection header` | |
| Headers on redirects (003 FR-013) | delete | `E/browser/protection.spec.ts: FR-013 the redirect after a deletion has every protection header` | |
| Headers on redirects (003 FR-013) | change password | `E/browser/protection.spec.ts: FR-013 the redirect after a password change has every protection header` | |
| Headers on redirects (003 FR-013) | change name | `E/browser/protection.spec.ts: FR-013 the redirect after a name change has every protection header` | |
| Cookie settings (002 FR-012) | log in | `A/SessionTests.cs: US2AS4TheCookieHasItsParts` | `U/Sessions/SessionCookieTests.cs: ItLastsUntilTheBrowserClosesOr400Days` |
| Only the __Host- cookie over HTTPS (002 FR-012) | any private request | `A/SessionTests.cs: FR012OverHttpsOnlyTheHostCookieCounts` | |
| The cookie is removed (002 FR-007) | log out | `A/SessionTests.cs: US2AS5LoggingOutRemovesTheCookie` | `W/lib/server/session.test.ts: removes the cookie in the form that the browser accepts for %s` |
| The web server passes on only the session cookie (002 contracts/web.md) | every request | `W/lib/server/session.test.ts: passes no other cookie on` | `W/lib/server/api.test.ts: sends nothing else that the browser sent` |
| Forms, links and account data are not stored (002 contracts/web.md) | every sent form | `W/hooks.server.test.ts: keeps the answer to a form out of the browser's store, and leaves other answers alone` | `E/browser/us1-sign-up.spec.ts: US1-AS1 the sign-up page has its texts and fields` and one assertion on each other page |

## Password storage and rules

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Stored only as a hash (002 FR-002) | sign up | `A/SignUpTests.cs: US1AS1ThePasswordIsNotStoredReadable` | |
| The hashing method (002 research) | sign up, reset, change | `U/Passwords/Argon2idHasherTests.cs: AHashNamesItsSettingsAndIsDifferentEachTime` | |
| Length, characters, not common (002 FR-002) | sign up | `A/SignUpTests.cs: US1AS5ARefusedPasswordGetsItsCode` | `E/browser/us1-sign-up.spec.ts: US1-AS5 a password that is too common is shown at the password` |
| Length, characters, not common (002 FR-002) | reset | `A/PasswordResetTests.cs: US3AS2ARefusedPasswordDoesNotUseUpTheLink` | `E/browser/us3-reset.spec.ts: US3-AS2 a refused new password is named at the field, and the link still works` |
| Length, characters, not common (003 FR-005) | change password | `A/PasswordChangeTests.cs: US2AS3AFieldThatBreaksTheRulesIsRefused` | |

## Email links

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Expires after 24 hours (002 FR-005) | confirm | `A/ConfirmEmailTests.cs: US1AS4ALinkExpiresAfter24Hours` | `U/Accounts/EmailLinksTests.cs: ALinkWorksForItsPurposeUntilItsTimeIsOver` |
| Works once (002 FR-005) | confirm | `A/ConfirmEmailTests.cs: US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce` | |
| Expires after 1 hour (002 FR-013) | reset | `A/PasswordResetTests.cs: US3AS2ALinkExpiresAfterAnHour` | |
| Works once (002 FR-013) | reset | `A/PasswordResetTests.cs: US3AS2AUsedLinkSaysThatItIsUsed` | |
| Only the newest link works (002 edge case) | confirm | `A/ConfirmEmailTests.cs: US1AS4ALinkThatANewerOneReplacedSaysSo` | |
| Only the newest link works (002 edge case) | reset | `A/PasswordResetTests.cs: US3AS2OnlyTheNewestLinkWorks` | |
| Only for its own purpose (002 FR-013) | reset | `A/PasswordResetTests.cs: US3AS2ALinkWorksOnlyForItsOwnPurpose` | |
| Opening a link does nothing (002 edge case) | confirm, reset | `A/ConfirmEmailTests.cs: US1AS2CheckingALinkDoesNotUseIt`<br>`A/PasswordResetTests.cs: US3AS2CheckingALinkDoesNotUseIt` | |
| Only the hash of a token is stored | confirm, reset | `U/Accounts/EmailLinksTests.cs: TheDatabaseHasOnlyTheHashOfAToken` | |
| A password change stops reset links (003 FR-005) | change password | `A/PasswordChangeTests.cs: US2AS1FR005AnUnusedResetLinkStopsWorking` | |
| The owner is told (002 US3-AS3, 003 FR-005) | reset, change password | `A/PasswordResetTests.cs: US3AS3TheNoticeFollowsAReset`<br>`A/PasswordChangeTests.cs: US2AS1FR005TheNotice` | |

## Security records

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Recorded (002 FR-020) | sign up | `A/LimitTests.cs: ASignUpIsRecorded` | |
| Recorded (002 FR-020) | confirm | `A/LimitTests.cs: RecordsHoldNoSecretsAndNoAddresses` | |
| Recorded (002 FR-020) | log in | `A/SessionTests.cs: US2AS1TheRightDetailsLogIn` | |
| Recorded (002 FR-020) | failed login, lock | `A/LoginLockTests.cs: FR020FailedLoginsAndTheLockAreRecorded` | |
| Recorded (002 FR-020) | log out | `A/SessionTests.cs: FR012TheKeyStaysInTheCookie` | |
| Recorded (002 FR-020) | reset | `A/PasswordResetTests.cs: FR020AResetIsRecorded` | |
| Recorded once per period (002 FR-020) | reached limits | `A/LimitTests.cs: AConnectionLimitIsRecordedOnceForEachWindow`<br>`A/LimitTests.cs: AnAddressLimitIsRecordedOnceForEachWindow` | `A/PasswordResetTests.cs: FR020TheLimitOfResetEmailsIsRecordedOnce` |
| Recorded (003 FR-010) | change name, reached limit | `A/DisplayNameTests.cs: FR010AChangeIsRecorded`<br>`A/DisplayNameTests.cs: FR010AReachedLimitIsRecorded` | |
| Recorded, also wrong passwords (003 FR-010) | change password | `A/PasswordChangeTests.cs: FR010AChangeIsRecorded`<br>`A/PasswordChangeTests.cs: FR010WrongPasswordsAndTheLockAreRecorded` | |
| Recorded, also wrong passwords (003 FR-010) | delete | `A/AccountDeletionTests.cs: FR010ADeletionIsRecorded`<br>`A/AccountDeletionTests.cs: FR010WrongPasswordsAndTheLockAreRecorded` | |
| No passwords, links, keys or addresses in them (002 FR-020) | every record | `A/LimitTests.cs: RecordsHoldNoSecretsAndNoAddresses` (sign-up, confirm, limits); for reset, password change, deletion and name change, the assertions in the tests named above for those records | |
| Deleted after 90 days (002 FR-020) | cleanup | `A/LimitTests.cs: RecordsAreDeletedAfter90Days` | `U/Cleanup/CleanupTests.cs: ARecordOutlivesItsAccountAndGoesAfter90Days` |

## Deletion of data

| Rule (spec) | Action | Stays | Also at |
|---|---|---|---|
| Nothing of the account is left (003 FR-007, SC-002) | delete | `A/DeletedDataTests.cs: SC002NothingOfTheAccountIsLeft`<br>`A/DeletedDataTests.cs: SC002NoNameOfARenamedAccountIsLeft` | `U/Accounts/AccountDeletionTests.cs: ADeletionRemovesEverythingAndSendsOneEmailToTheAddressAsItWasWritten` |
| All or nothing (003 FR-007, 004 FR-007) | every action that changes several tables | `A/AllOrNothingTests.cs: AFailedActionChangesNothing` | `A/AccountDeletionTests.cs: US1AS2FR007AFailedDeletionChangesNothing`<br>`E/browser/account-deletion.spec.ts: US1-AS2 a deletion that fails part way deletes nothing, sends nothing and can be tried again` |
| The password is required (003 FR-002) | delete | `A/AccountDeletionTests.cs: US1AS3AWrongPasswordDeletesNothing` | |
| Email links stop working (003 FR-007) | delete | `A/AccountDeletionTests.cs: US1AS4OldEmailLinksDoNotWork`<br>`A/AccountDeletionTests.cs: US1AS4AWaitingResetEmailGivesNoLink` | |
| The final email (003 FR-007, FR-014) | delete | `A/AccountDeletionTests.cs: US1AS2FR007TheFinalEmail` | |
| Failed logins are cleared (003 FR-008) | delete | `A/AccountDeletionTests.cs: FR008FailedLoginsAreForgotten` | |
| Listed for 30 days, deleted again after a restore (003 FR-007) | delete | `A/DeletedDataTests.cs: FR007TheDeletedAccountIsListedFor30Days`<br>`U/Accounts/AccountDeletionTests.cs: AnAccountFromAnOlderBackupIsDeletedAgainAndNoOther` | |
| Records stay 90 days without the account (003 FR-009) | delete | `A/DeletedDataTests.cs: FR009SecurityRecordsStayWithoutTheAccountFor90Days` | |
| Unconfirmed accounts go after 7 days (002 FR-005) | cleanup | `A/ConfirmEmailTests.cs: US1AS4AnUnconfirmedAccountIsDeleted7DaysAfterSignUp` | |
| Old links, sessions and attempts go (002 data model) | cleanup | `A/ConfirmEmailTests.cs: US1AS4ALinkIsDeleted7DaysAfterItExpired`<br>`A/SessionTests.cs: FR008EndedSessionsAreDeleted`<br>`U/Cleanup/CleanupTests.cs: LoginAttemptsStayWhileThereIsALockOrARecentAttempt` | |
| The policy says what is kept (003 FR-012) | privacy page | `E/browser/account-deletion-accessibility.spec.ts: FR-012 the privacy policy says what a deletion removes, what is kept and for how long` | |

## Rules without a test

| Rule | Why it matters |
|---|---|
| Another website: sign-up, confirm, new link, ask for a reset, reset (002 research 11) | FR-010 asks for one test for each action that a protection guards |
