import type { Trace } from "#lib/server/trace.ts";

declare global {
  namespace App {
    /** What an error page knows, apart from the `status` and `message` of SvelteKit. */
    interface Error {
      /** The request in our logs. Missing when the error did not come from our server. */
      traceId?: string;
      /** Set when the browser could not reach the web app, or the web app the API. */
      code?: "service_unavailable";
    }
    /** Set for each request in hooks.server.ts. */
    interface Locals extends Trace {}
  }
}
