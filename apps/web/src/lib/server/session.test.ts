import { beforeEach, expect, it, vi } from "vite-plus/test";
import { passSessionOn, removeSession } from "./session.ts";
import { createCookies } from "./test-cookies.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "" }));
vi.mock("$app/env/private", () => settings);

const https = "https://example.com";
// Not "localhost", for which SvelteKit treats cookies differently.
const http = "http://127.0.0.1:5173";
const key = "hidden_Key-7";

beforeEach(() => {
  settings.WEB_URL = https;
});

function answerWith(cookies: string[], status = 204) {
  const headers = new Headers(cookies.map((cookie) => ["set-cookie", cookie] as [string, string]));
  return { data: {}, response: new Response(null, { status, headers }) };
}

/** The parts of a cookie, whatever their order and case. */
const partsOf = (cookie: string) =>
  cookie
    .split("; ")
    .map((part, index) => (index === 0 ? part : part.toLowerCase()))
    .toSorted();

// As the API writes them.
it.each([
  [https, `__Host-session=${key}; path=/; secure; samesite=lax; httponly`],
  [https, `__Host-session=${key}; max-age=34560000; path=/; secure; samesite=lax; httponly`],
  [http, `session=${key}; path=/; samesite=lax; httponly`],
  [http, `session=${key}; max-age=34560000; path=/; samesite=lax; httponly`],
  [http, "session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; samesite=lax; httponly"],
])("passes the cookie on as the API set it, for %s: %s", async (webUrl, cookie) => {
  settings.WEB_URL = webUrl;
  const { cookies, readSent } = await createCookies(webUrl);
  const answer = answerWith([cookie]);

  expect(passSessionOn({ cookies }, answer)).toBe(answer);

  expect(readSent().map(partsOf)).toEqual([partsOf(cookie)]);
});

it("passes no other cookie on", async () => {
  const { cookies, readSent } = await createCookies(https);
  const session = `__Host-session=${key}; path=/; secure; samesite=lax; httponly`;

  passSessionOn({ cookies }, answerWith(["other=1; path=/", session, "session=2; path=/"]));

  expect(readSent().map(partsOf)).toEqual([partsOf(session)]);
});

it("leaves the browser's cookie alone after an answer that is no success", async () => {
  const { cookies, readSent } = await createCookies(https);

  passSessionOn({ cookies }, answerWith([`__Host-session=${key}; path=/; secure`], 401));
  passSessionOn({ cookies }, { error: new TypeError("fetch failed") });

  expect(readSent()).toEqual([]);
});

// Otherwise, the player would be sent on as logged in and then asked to log in, again and again.
it("fails when the session cookie is missing, and does not repeat what came", async () => {
  const { cookies } = await createCookies(https);

  expect(() => passSessionOn({ cookies }, answerWith([`session=${key}; path=/`]))).toThrow(
    new Error("The API sent no __Host-session cookie. Check that both have the same WEB_URL."),
  );
});

it.each([
  [https, "__Host-session=; max-age=0; path=/; httponly; secure; samesite=lax"],
  [http, "session=; max-age=0; path=/; httponly; samesite=lax"],
])("removes the cookie in the form that the browser accepts for %s", async (webUrl, expected) => {
  settings.WEB_URL = webUrl;
  const { cookies, readSent } = await createCookies(webUrl);

  removeSession({ cookies });

  expect(readSent().map(partsOf)).toEqual([partsOf(expected)]);
});
