import { API_INTERNAL_URL, APP_VERSION, PRODUCT_NAME } from "$app/env/private";
import { createApiClient, getStatus } from "@lights-out/api-client";
import type { PartState } from "@lights-out/ui/status";
import { formatDateTime } from "#lib/dates.ts";
import { getLocale } from "#lib/paraglide/runtime.js";
import { describeError } from "#lib/server/errors.ts";
import type { PageServerLoadEvent } from "./$types";

/** The three states in specs/001-project-setup/data-model.md, with what each says about the parts. */
interface StatusPage {
  productName: string;
  state: "working" | "databaseDown" | "serviceUnavailable";
  api: PartState;
  database: PartState;
  version: string;
  /** Missing when the service is unavailable, because no report arrived. */
  lastChecked?: { dateTime: string; value: string };
}

export async function load({ locals, setHeaders }: PageServerLoadEvent): Promise<StatusPage> {
  // An old report would say nothing about now.
  setHeaders({ "cache-control": "no-store" });

  const client = createApiClient({
    baseUrl: API_INTERNAL_URL,
    headers: { traceparent: locals.traceparent },
    timeout: 3000,
  });
  const { data: report, error, response } = await getStatus({ client });

  // The client passes on a success without content as an empty report.
  if (!report?.checkedAt) {
    // The visitor is not told why. The status of the API and the kind of error are safe to log.
    const reason = describeError(error ?? new Error("The report is empty"));
    const line = { traceId: locals.traceId, apiStatus: response?.status, errors: reason };
    console.log(JSON.stringify(line));
    return {
      productName: PRODUCT_NAME,
      state: "serviceUnavailable",
      api: "unavailable",
      database: "unknown",
      version: APP_VERSION,
    };
  }

  const isWorking = report.database === "ok";
  const checkedAt = new Date(report.checkedAt);
  return {
    productName: PRODUCT_NAME,
    state: isWorking ? "working" : "databaseDown",
    api: "working",
    database: isWorking ? "working" : "unavailable",
    version: report.version,
    lastChecked: {
      dateTime: checkedAt.toISOString(),
      // Only here and not in the browser, so that both show the same text.
      value: formatDateTime(checkedAt, getLocale()),
    },
  };
}
