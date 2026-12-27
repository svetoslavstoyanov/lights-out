import { expect, it, vi } from "vite-plus/test";
import { load } from "./+page.server.ts";

function open(search: string) {
  const setHeaders = vi.fn<(headers: Record<string, string>) => void>();
  const url = new URL(`https://example.com/log-in${search}`);
  return { data: load({ setHeaders, url } as never), setHeaders };
}

it("keeps the page out of the browser's store", () => {
  expect(open("").setHeaders.mock.calls).toEqual([[{ "cache-control": "no-store" }]]);
});

it.each([
  ["?done=confirmed", true],
  ["", false],
  ["?done=", false],
  ["?done=reset", false],
  ["?done=<script>", false],
])("knows after %j whether the visitor has just confirmed", (search, confirmed) => {
  expect(open(search).data).toEqual({ confirmed });
});
