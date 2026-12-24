import type { Trace } from "#lib/server/trace.ts";

declare global {
  namespace App {
    /** Set for each request in hooks.server.ts. */
    interface Locals extends Trace {}
  }
}
