import type { RequestEvent } from "@sveltejs/kit";
import type { ResolveOptions } from "@sveltejs/kit/hooks";
import { expect, it } from "vite-plus/test";
import { handle } from "./hooks.server.ts";

async function resolve(_event: RequestEvent, options?: ResolveOptions): Promise<Response> {
  const html = '<html lang="%lang%">';
  return new Response(await options?.transformPageChunk?.({ html, done: true }));
}

async function pageFor(cookie?: string): Promise<string> {
  const request = new Request("http://localhost/", { headers: cookie ? { cookie } : {} });
  const response = await handle({ event: { request } as RequestEvent, resolve });
  return response.text();
}

it("uses English without a chosen language", async () => {
  expect(await pageFor()).toBe('<html lang="en">');
});

it("uses the language from the cookie of each request", async () => {
  const pages = await Promise.all([pageFor("PARAGLIDE_LOCALE=en-XA"), pageFor()]);
  expect(pages).toEqual(['<html lang="en-XA">', '<html lang="en">']);
});
