import { ZodError } from "zod";
import type { ApiError } from "./generated/index.ts";
import { zApiError } from "./generated/zod.gen.ts";

/**
 * Every way in which a request can fail, as agreed in the last table of
 * specs/001-project-setup/contracts/errors.md. Without an answer, it has only a code.
 */
export type RequestError = Pick<ApiError, "code"> & Partial<ApiError>;

export type Result<Data> =
  | { data: Data; error?: undefined; reason?: undefined }
  /** `reason` is what was caught or received. Only for logs: it may contain an address or a token. */
  | { data?: undefined; error: RequestError; reason: unknown };

/** Whether the answer arrived completely, but not as the API promises it. */
const isWrongContent = (reason: unknown) =>
  !(reason instanceof Error) || reason instanceof SyntaxError || reason instanceof ZodError;

function toRequestError(reason: unknown, response?: Response): RequestError {
  // Anything else that is thrown comes from the connection, the time limit or the caller's signal.
  if (!response || !isWrongContent(reason)) return { code: "service_unavailable" };

  const { data } = zApiError.safeParse(reason);
  return data?.status === response.status
    ? data
    : { code: "unexpected_response", status: response.status };
}

/**
 * Waits for a generated function and returns either its data or the one error type:
 * `const { data, error } = await toResult(getStatus({ client }))`
 */
export async function toResult<Data>(
  call: Promise<{ data?: Data; error?: unknown; response?: Response }>,
): Promise<Result<Data>> {
  const { data, error: reason, response } = await call;
  // The client always sets an error when there is no data.
  return reason === undefined
    ? { data: data as Data }
    : { error: toRequestError(reason, response), reason };
}
