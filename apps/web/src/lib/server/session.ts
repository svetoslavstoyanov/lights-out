import type { RequestEvent } from "@sveltejs/kit";
import { getSessionCookieName } from "./api.ts";

/**
 * Gives the browser the session cookie of an answer to `logIn`, `logOut`, `changePassword` or
 * `deleteAccount`, with the parts that the API chose, and returns the answer. The key goes nowhere
 * else.
 */
export function passSessionOn<Answer extends { error?: unknown; response?: Response }>(
  { cookies }: Pick<RequestEvent, "cookies">,
  answer: Answer,
): Answer {
  if (!answer.response?.ok) return answer;

  const name = getSessionCookieName();
  const sent = answer.response.headers
    .getSetCookie()
    .map((header) => cookies.parse(header))
    .find((cookie) => cookie.name === name);
  if (!sent) {
    throw new Error(`The API sent no ${name} cookie. Check that both have the same WEB_URL.`);
  }
  const { name: _, value = "", ...parts } = sent;
  // SvelteKit would add `secure`, and a browser ignores such a cookie without HTTPS.
  cookies.set(name, value, { secure: false, ...parts });
  return answer;
}

/** Removes the cookie of a session that has already ended, for which the API sends none. */
export function removeSession({ cookies }: Pick<RequestEvent, "cookies">): void {
  const name = getSessionCookieName();
  // The browser refuses a `__Host-` cookie without `secure`, also when it only removes it.
  cookies.delete(name, { path: "/", secure: name.startsWith("__Host-") });
}
