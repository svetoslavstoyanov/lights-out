import { randomUUID } from "node:crypto";

/** The ID of one request, in the logs of the web server and the API. */
export interface Trace {
  traceId: string;
  /** The W3C header that passes the ID on. Send it with every call to the API. */
  traceparent: string;
}

// W3C forbids an ID with only zeros. The 13th digit of a random UUID is always 4, so that cannot
// happen here, also not in the first 16 digits.
const createId = () => randomUUID().replaceAll("-", "");

export function createTrace(): Trace {
  const traceId = createId();
  return { traceId, traceparent: `00-${traceId}-${createId().slice(0, 16)}-01` };
}
