import { refreshAll } from "$app/navigation";
import { navigating, page } from "$app/state";
import { sessionLink } from "#lib/session-link.svelte.ts";

/**
 * What the pages share with the layout. Change it only in the browser, never while a page is
 * rendered: on the server, all visitors would share it.
 */
export const live = $state({
  /** What screen readers say, in the one element with `role="status"`. */
  announcement: "",
  /** Whether the data of the page is loaded again. Also true while an error page replaces it. */
  refreshing: false,
});

/**
 * Announces `busyText` and loads the data of the page again. SvelteKit does not say how that ended:
 * - `shown`: the page has its new data.
 * - `failed`: an error page is shown.
 * - `left`: the visitor has gone to another page, so there is nothing to announce any more.
 */
export async function refreshPage(busyText: string): Promise<"shown" | "failed" | "left"> {
  const { href } = page.url;
  live.announcement = busyText;
  live.refreshing = true;
  try {
    await refreshAll();
  } finally {
    live.refreshing = false;
  }
  // This is no navigation, so the layout does not ask by itself.
  void sessionLink.check();
  if (navigating.to || page.url.href !== href) return "left";
  return page.error ? "failed" : "shown";
}
