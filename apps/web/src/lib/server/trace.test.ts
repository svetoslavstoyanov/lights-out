import { expect, it } from "vite-plus/test";
import { createTrace } from "./trace.ts";

it("makes a W3C trace ID, and the header that passes it on", () => {
  const { traceId, traceparent } = createTrace();

  expect(traceId).toMatch(/^[0-9a-f]{32}$/);
  expect(traceparent).toMatch(new RegExp(`^00-${traceId}-[0-9a-f]{16}-01$`));
});

it("makes new IDs each time, never only zeros", () => {
  const traces = Array.from({ length: 1000 }, createTrace);

  expect(new Set(traces.map((trace) => trace.traceId)).size).toBe(1000);
  for (const { traceparent } of traces) expect(traceparent).not.toMatch(/-0+-/);
});
