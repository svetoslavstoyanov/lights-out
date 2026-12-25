import { dev } from "$app/env";
import type { HandleClientError } from "@sveltejs/kit/hooks";
import { errorMessage } from "#lib/errors.ts";

// A browser gives no other sign of a lost connection than its own text. In this order: Chrome,
// Firefox and Safari, each for data and for parts of the app that are loaded later.
const lostConnection = new RegExp(
  [
    "^Failed to fetch",
    "^network error$",
    "^NetworkError when attempting to fetch",
    "^error loading dynamically imported module",
    "^Error in input stream$",
    "^Load failed",
    "^The Internet connection appears to be offline",
    "^The network connection was lost",
    "^Importing a module script failed",
  ].join("|"),
);

/** Tells the error page whether the web app could be reached. Errors of the server do not come here. */
export const handleError: HandleClientError = ({ kind, error }) => {
  if (dev && kind === "unknown") console.error(error);
  const isLost = error instanceof TypeError && lostConnection.test(error.message);
  return { message: errorMessage, ...(isLost && { code: "service_unavailable" }) };
};
