import { goto, type NavigationType } from "$app/navigation";
import { page } from "$app/state";

/**
 * Corrects the address after the back or forward button led to a page that redirects, such as
 * `/account` after logging out. SvelteKit 3.7.0 then shows the other page, but leaves the old
 * address. A form without an `action` would go to that address, so logging in would log out.
 */
export async function correctAddress(type: NavigationType): Promise<void> {
  if (type === "popstate" && location.href !== page.url.href) {
    await goto(page.url.href, { replace: true });
  }
}
