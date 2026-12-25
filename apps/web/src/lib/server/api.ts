import { isIP } from "node:net";
import { API_INTERNAL_URL, WEB_URL } from "$app/env/private";
import { createApiClient } from "@lights-out/api-client";
import type { RequestEvent } from "@sveltejs/kit";

/** The cookie in specs/002-accounts/contracts/web.md. A browser refuses `__Host-` without HTTPS. */
export const getSessionCookieName = () =>
  WEB_URL.startsWith("https:") ? "__Host-session" : "session";

/**
 * The API limits requests by this address. Without a usable one, it would count the web server
 * instead, and all visitors would share one limit. So this fails, and the visitor gets the error page.
 */
function getAddress(event: Pick<RequestEvent, "getClientAddress">): string {
  // Without the network card in `fe80::1%eth0`, which the API may not be able to read.
  const address = event.getClientAddress()?.replace(/%.*/, "");
  if (!isIP(address)) {
    throw new Error("The visitor has no usable address. Check ADDRESS_HEADER and XFF_DEPTH.");
  }
  return address;
}

/**
 * Makes the API client for one request of a visitor. Never keep it for another one. Nothing that the
 * browser sent reaches the API by itself: only the session cookie is passed on.
 * `timeout` is in milliseconds.
 */
export function createRequestClient(
  event: Pick<RequestEvent, "cookies" | "getClientAddress" | "locals">,
  timeout: number,
) {
  const name = getSessionCookieName();
  const session = event.cookies.get(name);
  return createApiClient({
    baseUrl: API_INTERNAL_URL,
    headers: {
      traceparent: event.locals.traceparent,
      "x-forwarded-for": getAddress(event),
      // SvelteKit has decoded the value. Without encoding, a ";" in it would begin another cookie.
      ...(session && { cookie: `${name}=${encodeURIComponent(session)}` }),
    },
    timeout,
  });
}
