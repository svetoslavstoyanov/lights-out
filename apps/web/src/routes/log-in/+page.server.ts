import type { PageServerLoadEvent } from "./$types";

export function load({ setHeaders, url }: PageServerLoadEvent) {
  setHeaders({ "cache-control": "no-store" });
  return { confirmed: url.searchParams.get("done") === "confirmed" };
}
