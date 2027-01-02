// Whether the header shows "Account" or "Log in": specs/005-redesign/contracts/session-check.md.
// It changes only in the browser, never while a page is rendered: on the server, all visitors
// would share it.

/** `null` until the web server has answered, and when it cannot say. */
let loggedIn = $state<boolean | null>(null);
/** Only the answer to the latest check counts. */
let latest = 0;

export const sessionLink = {
  get loggedIn() {
    return loggedIn;
  },

  /** Asks the web server. Until it answers, the state stays. It never throws. */
  async check(): Promise<void> {
    const mine = ++latest;
    let answer: boolean | null = null;
    try {
      const response = await fetch("/session");
      const body = response.ok ? await response.json() : null;
      if (typeof body?.loggedIn === "boolean") answer = body.loggedIn;
    } catch {
      // No connection, or no JSON: nothing is known.
    }
    if (mine === latest) loggedIn = answer;
  },

  /** For a form whose redirect proves the state. */
  set(value: boolean): void {
    latest++;
    loggedIn = value;
  },
};
