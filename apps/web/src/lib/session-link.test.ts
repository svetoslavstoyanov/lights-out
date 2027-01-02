import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";

let sessionLink: typeof import("./session-link.svelte.ts").sessionLink;
// One promise for each check, to answer in any order.
let checks: PromiseWithResolvers<Response>[] = [];
const request = vi.fn<(address: string) => Promise<Response>>(() => {
  const check = Promise.withResolvers<Response>();
  checks.push(check);
  return check.promise;
});

beforeEach(async () => {
  vi.stubGlobal("fetch", request);
  checks = [];
  request.mockClear();
  // The state belongs to the module, so each test gets a new one.
  vi.resetModules();
  ({ sessionLink } = await import("./session-link.svelte.ts"));
});
afterEach(() => void vi.unstubAllGlobals());

const answer = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

/** One check that gets this answer. */
async function checkWith(response: Response) {
  const done = sessionLink.check();
  checks.at(-1)!.resolve(response);
  await done;
}

it("knows nothing before the first answer, and then what the web server says", async () => {
  expect(sessionLink.loggedIn).toBeNull();

  await checkWith(answer({ loggedIn: true }));
  expect(sessionLink.loggedIn).toBe(true);
  await checkWith(answer({ loggedIn: false }));
  expect(sessionLink.loggedIn).toBe(false);
  expect(request.mock.calls).toEqual([["/session"], ["/session"]]);
});

it("keeps the old state until the new answer arrives", async () => {
  await checkWith(answer({ loggedIn: true }));

  const done = sessionLink.check();
  expect(sessionLink.loggedIn).toBe(true);
  checks.at(-1)!.resolve(answer({ loggedIn: false }));
  await done;
  expect(sessionLink.loggedIn).toBe(false);
});

it.each<[string, () => Response]>([
  ["503", () => answer({ loggedIn: true }, 503)],
  ["a web page", () => new Response("<h1>No</h1>")],
  ["another type", () => answer({ loggedIn: "yes" })],
  ["nothing", () => answer(null)],
])("knows nothing after an answer with %s", async (_, response) => {
  await checkWith(answer({ loggedIn: true }));
  await checkWith(response());

  expect(sessionLink.loggedIn).toBeNull();
});

it("knows nothing when there is no answer, and does not throw", async () => {
  await checkWith(answer({ loggedIn: true }));

  const done = sessionLink.check();
  checks.at(-1)!.reject(new TypeError("offline"));
  await done;

  expect(sessionLink.loggedIn).toBeNull();
});

it("counts only the answer to the latest check", async () => {
  const first = sessionLink.check();
  const second = sessionLink.check();

  checks[1]!.resolve(answer({ loggedIn: false }));
  await second;
  checks[0]!.resolve(answer({ loggedIn: true }));
  await first;

  expect(sessionLink.loggedIn).toBe(false);
});

it("takes what a form proves, and no earlier check after that", async () => {
  const earlier = sessionLink.check();
  sessionLink.set(true);
  expect(sessionLink.loggedIn).toBe(true);

  checks[0]!.resolve(answer({ loggedIn: false }));
  await earlier;
  expect(sessionLink.loggedIn).toBe(true);

  await checkWith(answer({ loggedIn: false }));
  expect(sessionLink.loggedIn).toBe(false);
});
