import { render } from "svelte/server";
import { expect, it, vi } from "vite-plus/test";
import ErrorPage from "./+error.svelte";

vi.mock("$app/state", () => ({
  page: { data: { productName: "Test Product" } },
  navigating: { to: null },
}));

const traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
const message = "hidden7f3a";

/** The title and texts of the page as the server sends it. Unseen texts are left out. */
function show(error: Omit<App.Error, "message">) {
  const { head, body } = render(ErrorPage, { props: { error: { ...error, message } } });
  expect(head + body).not.toContain(message);
  const texts = body
    .replaceAll(/<!--.*?-->/g, "")
    .replaceAll(/<span aria-hidden="true".*?<\/span>/gs, "")
    .split(/<[^>]*>/)
    .map((text) => text.trim())
    .filter(Boolean);
  return { body, title: /<title>(.*)<\/title>/.exec(head)?.[1], texts };
}

it("leads from an unknown page to the start page, without a reference", () => {
  const { body, title, texts } = show({ status: 404, traceId });

  expect(title).toBe("Page not found - Test Product");
  expect(texts).toEqual([
    "Page not found",
    "We could not find what you are looking for.",
    "Go to the start page",
  ]);
  expect(body).toMatch(/<a href="\/"[^>]* class="[^"]*bg-primary/);
});

it("offers only to try again when the connection is lost", () => {
  const { title, texts } = show({ status: 500, code: "service_unavailable" });

  expect(title).toBe("No connection - Test Product");
  expect(texts).toEqual([
    "No connection",
    "We cannot be reached right now. Please check your internet connection and try again.",
    "Try again",
  ]);
});

const unexpected = [
  "This page cannot be shown",
  "Something went wrong on our side. Please try again in a moment.",
  "Try again",
  "Go to the start page",
];

it.each([
  ["with its reference", traceId, ["If you write to us, please add this reference:", traceId]],
  ["without a reference when it has none", undefined, []],
])("shows any other error %s", (_, id, reference) => {
  const { title, texts } = show({ status: 405, traceId: id });

  expect(title).toBe("This page cannot be shown - Test Product");
  expect(texts).toEqual([...unexpected, ...reference]);
});
