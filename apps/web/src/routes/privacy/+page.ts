import { PRODUCT_DOMAIN } from "$app/env/public";
import { legalVersions } from "#lib/legal.ts";

/** What the page shows, besides what every page has. It must not need the server. */
export const load = () => ({ productDomain: PRODUCT_DOMAIN, version: legalVersions.privacy });
