import { beforeEach, expect, it, vi } from "vite-plus/test";
import { protect } from "./headers.ts";

const settings = vi.hoisted(() => ({ WEB_URL: "" }));
vi.mock("$app/env/private", () => settings);
beforeEach(() => {
  settings.WEB_URL = "http://localhost:5173";
});

// The values of "Headers of every page" in specs/002-accounts/contracts/web.md.
const strictPolicy =
  "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
const protection = {
  "permissions-policy":
    "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=(), hid=(), midi=(), display-capture=()",
  "referrer-policy": "same-origin",
  "x-content-type-options": "nosniff",
};

it("keeps the policy that SvelteKit gave a page, and adds the other headers", () => {
  const policy = "script-src 'self' 'nonce-abc'";
  const page = new Response("page", { headers: { "content-security-policy": policy } });

  expect(Object.fromEntries(protect(page).headers)).toEqual({
    ...protection,
    "content-security-policy": policy,
    "content-type": "text/plain;charset=UTF-8",
  });
});

it("gives SvelteKit's plain error page the strict policy, and changes nothing else", async () => {
  const headers = { "content-type": "text/html; charset=utf-8" };
  const answer = protect(new Response("<h1>500</h1>", { status: 500, headers }));

  expect(answer.status).toBe(500);
  expect(await answer.text()).toBe("<h1>500</h1>");
  expect(Object.fromEntries(answer.headers)).toEqual({
    ...protection,
    ...headers,
    "content-security-policy": strictPolicy,
  });
});

it("protects a redirect, whose own headers cannot be changed", () => {
  const redirect = Response.redirect("http://localhost:5173/log-in", 303);
  expect(() => redirect.headers.set("x-test", "1")).toThrow(TypeError);
  const answer = protect(redirect);

  expect(answer.status).toBe(303);
  expect(Object.fromEntries(answer.headers)).toEqual({
    ...protection,
    location: "http://localhost:5173/log-in",
    "content-security-policy": strictPolicy,
  });
});

it("keeps every cookie of an answer", () => {
  const cookies = ["a=1; Path=/", "b=2; Path=/"];
  const headers = cookies.map((cookie): [string, string] => ["set-cookie", cookie]);

  expect(protect(new Response(null, { headers })).headers.getSetCookie()).toEqual(cookies);
});

it.each([
  ["https://example.com", "max-age=31536000"],
  ["http://localhost:5173", null],
])("on %s, sends Strict-Transport-Security: %s", (webUrl, expected) => {
  settings.WEB_URL = webUrl;

  expect(protect(new Response()).headers.get("strict-transport-security")).toBe(expected);
});
