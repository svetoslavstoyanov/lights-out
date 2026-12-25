import { type Client, createClient } from "./generated/client/index.ts";

export * from "./errors.ts";
export * from "./generated/index.ts";

export interface ApiClientOptions {
  /** The address of the API, without a path. */
  baseUrl: string;
  /** Sent with every request of this client. */
  headers?: Record<string, string>;
  /** Milliseconds until a request is given up, including the time to read its answer. */
  timeout: number;
}

/**
 * Makes a client to pass to the generated functions: `toResult(getStatus({ client }))`. The web
 * server makes a new one for each request that it handles, so that visitors never share headers.
 */
export const createApiClient = ({ baseUrl, headers, timeout }: ApiClientOptions): Client => {
  const client = createClient({
    baseUrl,
    headers,
    // Whatever type an answer has. Otherwise, the rules would not check a text or a web page.
    parseAs: "json",
    fetch: (input, init) => {
      const request = new Request(input, init);
      return fetch(request, {
        signal: AbortSignal.any([request.signal, AbortSignal.timeout(timeout)]),
      });
    },
  });
  // Without content, the generated client skips the rules and returns an empty object.
  client.interceptors.response.use(async (response, _, { responseValidator }) => {
    const isEmpty = response.status === 204 || response.headers.get("content-length") === "0";
    if (response.ok && isEmpty) await responseValidator?.(undefined);
    return response;
  });
  return client;
};
