import { APP_VERSION, PRODUCT_NAME, SUPPORT_EMAIL } from "$app/env/public";

/**
 * What the base page shows on every page. Never move this to `+layout.server.ts`: the error page of
 * a lost connection uses this layout, and must not need the server.
 */
export const load = () => ({
  productName: PRODUCT_NAME,
  supportEmail: SUPPORT_EMAIL,
  appVersion: APP_VERSION,
});
