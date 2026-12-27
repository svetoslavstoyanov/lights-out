import type { Cookies } from "@sveltejs/kit";

// Not public, but only the real one shows which header reaches the browser. SvelteKit adds parts to
// a cookie that nobody asked for.
const file = new URL(
  "../../../node_modules/@sveltejs/kit/src/runtime/server/cookie.js",
  import.meta.url,
).href;
Object.assign(globalThis, { __SVELTEKIT_DEV__: false });

interface Inside {
  cookies: Cookies;
  new_cookies: Map<string, unknown>;
  set_trailing_slash: (value: "never") => void;
}

/** For tests: the cookies of a request to `url`, and the `Set-Cookie` headers of its answer. */
export async function createCookies(url: string | URL, cookie = "") {
  const kit = (await import(/* @vite-ignore */ file)) as {
    get_cookies: (request: Request, url: URL) => Inside;
    add_cookies_to_headers: (headers: Headers, cookies: Iterable<unknown>) => void;
  };
  const inside = kit.get_cookies(new Request(url, { headers: { cookie } }), new URL(url));
  inside.set_trailing_slash("never");
  return {
    cookies: inside.cookies,
    readSent(): string[] {
      const headers = new Headers();
      kit.add_cookies_to_headers(headers, inside.new_cookies.values());
      return headers.getSetCookie();
    },
  };
}
