import { createServer, type RequestListener, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { json } from "node:stream/consumers";
import { isRedirect } from "@sveltejs/kit";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import type { RequestEvent } from "./$types";
import { actions, load } from "./+page.server.ts";
import { legalVersions } from "#lib/legal.ts";
import { m } from "#lib/paraglide/messages.js";
import { missingApi } from "#lib/server/test-api.ts";
import { createTrace } from "#lib/server/trace.ts";

const settings = vi.hoisted(() => ({ API_INTERNAL_URL: "", WEB_URL: "https://example.com" }));
vi.mock("$app/env/private", () => settings);

const password = "hidden-password-7f3a";
const typed = {
  email: "name@example.com",
  password,
  displayName: "Max-1",
  isAtLeast16: "on",
  accepted: "on",
  termsVersion: legalVersions.terms,
  privacyVersion: legalVersions.privacy,
};
/** What a form that failed gets back when everything was right. */
const values = {
  email: "name@example.com",
  displayName: "Max-1",
  isAtLeast16: true,
  termsVersion: legalVersions.terms,
};
const passwordAgain = { password: [m.form_password_again()] };

let server: Server | undefined;
let received: unknown[] = [];
let log = vi.spyOn(console, "log");
beforeEach(() => {
  received = [];
  log = vi.spyOn(console, "log").mockImplementation(() => {});
});
afterEach(() => {
  vi.restoreAllMocks();
  server?.close();
  server?.closeAllConnections();
});

/** Starts an API that keeps what it gets and answers like this. */
async function answer(status: number, body?: object | RequestListener): Promise<void> {
  const started = createServer(async (request, response) => {
    received.push(await json(request));
    if (typeof body === "function") return body(request, response);
    response.writeHead(status, { "content-type": "application/problem+json" });
    response.end(JSON.stringify(body && { status, traceId: "0".repeat(32), ...body }));
  });
  server = started;
  await new Promise<void>((done) => started.listen(0, "127.0.0.1", done));
  settings.API_INTERNAL_URL = `http://127.0.0.1:${(started.address() as AddressInfo).port}`;
}

/** Sends the form with these fields. `undefined` leaves one out, as for an empty checkbox. */
async function send(changes: Record<string, string | undefined> = {}) {
  const body = new URLSearchParams();
  for (const [name, value] of Object.entries({ ...typed, ...changes })) {
    if (value !== undefined) body.set(name, value);
  }
  const event = {
    request: new Request("https://example.com/sign-up", { method: "POST", body }),
    cookies: { get: () => undefined },
    getClientAddress: () => "192.0.2.1",
    locals: createTrace(),
  } as unknown as RequestEvent;
  const result = await Promise.resolve(actions.default(event)).catch((thrown: unknown) => thrown);
  // Whatever happens, the password must not come back or be logged.
  const written = JSON.stringify([result, log.mock.calls]);
  expect(written).not.toContain(changes.password || password);
  return result as { status: number; data: Record<string, unknown> };
}

it("gives the page the current versions, and keeps it out of the browser's store", () => {
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  expect(load({ setHeaders } as never)).toEqual({ versions: legalVersions });
  expect(setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
});

it("sends what was typed to the API, and leads to the next page", async () => {
  await answer(202);

  const result = await send();

  expect(isRedirect(result)).toBe(true);
  expect(result).toMatchObject({ status: 303, location: "/sign-up/sent" });
  expect(received).toEqual([
    {
      email: "name@example.com",
      password,
      displayName: "Max-1",
      isAtLeast16: true,
      termsVersion: legalVersions.terms,
      privacyVersion: legalVersions.privacy,
      language: "en",
    },
  ]);
});

it("finds wrong details without the API, and keeps what was typed", async () => {
  await answer(202);

  const result = await send({
    email: "name@example",
    password: "short-é",
    displayName: "ab",
    isAtLeast16: undefined,
    accepted: undefined,
  });

  expect(result).toMatchObject({
    status: 400,
    data: {
      code: "validation_failed",
      message: m.error_validation_failed(),
      errors: {
        email: [m.error_field_invalid_email()],
        password: [m.error_field_password_too_short(), m.error_field_password_invalid_characters()],
        displayName: [m.error_field_display_name_too_short()],
        isAtLeast16: [m.error_field_must_accept()],
        termsVersion: [m.error_field_terms_required()],
      },
      values: { email: "name@example", displayName: "ab", isAtLeast16: false, termsVersion: "" },
      versions: legalVersions,
    },
  });
  expect(received).toEqual([]);
});

it("asks for everything when nothing was sent, also for fields that are missing", async () => {
  const nothing = Object.fromEntries(Object.keys(typed).map((name) => [name, undefined]));

  expect((await send(nothing)).data.errors).toEqual({
    email: [m.error_field_required()],
    password: [m.error_field_required()],
    displayName: [m.error_field_required()],
    isAtLeast16: [m.error_field_must_accept()],
    termsVersion: [m.error_field_terms_required()],
  });
});

it("shows a taken name, and asks for the password again", async () => {
  await answer(400, { code: "validation_failed", errors: { displayName: ["taken"] } });

  expect(await send()).toMatchObject({
    status: 400,
    data: {
      code: "validation_failed",
      message: m.error_validation_failed(),
      errors: { ...passwordAgain, displayName: [m.error_field_taken()] },
      values,
      versions: legalVersions,
    },
  });
});

it("shows only the password's own error when it has one", async () => {
  await answer(400, { code: "validation_failed", errors: { password: ["too_common"] } });

  expect((await send()).data.errors).toEqual({ password: [m.error_field_too_common()] });
});

it("sends the versions that the visitor saw, and asks to accept the new ones", async () => {
  const errors = { termsVersion: ["outdated"], privacyVersion: ["outdated"] };
  await answer(400, { code: "validation_failed", errors });

  const { data } = await send({ termsVersion: "2000-01-01", privacyVersion: "2000-01-02" });

  expect(received).toEqual([
    expect.objectContaining({ termsVersion: "2000-01-01", privacyVersion: "2000-01-02" }),
  ]);
  expect(data).toMatchObject({
    // Both documents have the same text and one checkbox, so it is there once.
    errors: { ...passwordAgain, termsVersion: [m.error_field_outdated()] },
    values: { ...values, termsVersion: "" },
    versions: legalVersions,
  });
});

it("asks to accept again when only the privacy policy is outdated", async () => {
  await answer(400, { code: "validation_failed", errors: { privacyVersion: ["outdated"] } });

  expect((await send()).data).toMatchObject({
    errors: { ...passwordAgain, termsVersion: [m.error_field_outdated()] },
    values: { ...values, termsVersion: "" },
  });
});

// Otherwise, a check mark for the old versions would accept new ones that the visitor never saw.
it("keeps the versions that the visitor accepted when something else is wrong", async () => {
  await answer(400, { code: "validation_failed", errors: { displayName: ["taken"] } });

  const { data } = await send({ termsVersion: "2000-01-01", privacyVersion: "2000-01-02" });

  expect(data.versions).toEqual({ terms: "2000-01-01", privacy: "2000-01-02" });
  expect(data.values).toEqual({ ...values, termsVersion: "2000-01-01" });
});

it("says when to try again after too many sign-ups", async () => {
  await answer(429, { code: "too_many_requests", retryAfter: 90 });

  expect(await send()).toMatchObject({
    status: 429,
    data: {
      code: "too_many_requests",
      message: "Too many attempts. Please try again in 2 minutes.",
      errors: passwordAgain,
      values,
    },
  });
  expect(log).not.toHaveBeenCalled();
});

it("keeps what was typed when the API fails, and logs it", async () => {
  await answer(500, { code: "internal_error" });

  expect(await send()).toMatchObject({
    status: 500,
    data: { message: m.error_internal_error(), errors: passwordAgain, values },
  });
  expect(log.mock.calls.map(([line]) => JSON.parse(line as string))).toEqual([
    { traceId: expect.any(String), apiStatus: 500, errors: [{ name: "object", stack: [] }] },
  ]);
});

const unreachable = {
  status: 503,
  data: { code: "service_unavailable", message: m.error_service_unavailable() },
};

it("keeps what was typed when nothing listens at the address of the API", async () => {
  settings.API_INTERNAL_URL = missingApi;

  expect(await send()).toMatchObject({
    ...unreachable,
    data: { ...unreachable.data, errors: passwordAgain, values, versions: legalVersions },
  });
  expect(log).toHaveBeenCalledOnce();
});

it("gives up after 10 seconds when the API does not answer", async () => {
  await answer(202, () => {});
  // The clock of a signal cannot be faked, so the test makes the limit shorter.
  const createSignal = AbortSignal.timeout.bind(AbortSignal);
  const limit = vi.spyOn(AbortSignal, "timeout").mockImplementation(() => createSignal(100));

  expect(await send()).toMatchObject(unreachable);
  expect(limit.mock.calls).toEqual([[10_000]]);
});
