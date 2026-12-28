import { WEB_URL } from "$app/env/private";

// The values are agreed in specs/002-accounts/contracts/web.md. The policy of a normal page is in
// vite.config.ts, because SvelteKit adds a new nonce to it for each page.
const protection = {
  "x-content-type-options": "nosniff",
  // Not `no-referrer`: browsers would send forms with `Origin: null`, which SvelteKit refuses.
  "referrer-policy": "same-origin",
  "permissions-policy":
    "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=(), hid=(), midi=(), display-capture=()",
};

// For answers that need nothing: SvelteKit's plain error page, which has a style element,
// redirects and data.
const strictPolicy =
  "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

/** The same answer with the headers that protect the player in the browser. */
export function protect(response: Response): Response {
  // A copy, because the headers of some answers cannot be changed, such as those of a fetch.
  const answer = new Response(response.body, response);
  for (const [name, value] of Object.entries(protection)) answer.headers.set(name, value);
  if (!answer.headers.has("content-security-policy")) {
    answer.headers.set("content-security-policy", strictPolicy);
  }
  if (WEB_URL.startsWith("https:")) {
    answer.headers.set("strict-transport-security", "max-age=31536000");
  }
  return answer;
}
