import { defineConfig } from "@hey-api/openapi-ts";

// Makes src/generated/ from the OpenAPI file of the API: vp run generate
export default defineConfig({
  input: "../../apps/api/openapi/v1.json",
  output: { path: "src/generated", module: { extension: ".ts" } },
  plugins: [
    "@hey-api/client-fetch",
    "@hey-api/typescript",
    // The API writes times with an offset: "+00:00".
    { name: "zod", dates: { offset: true } },
    {
      name: "@hey-api/sdk",
      // Every function needs a client, so that visitors never share one on the web server.
      client: false,
      validator: { response: "zod" },
    },
  ],
  logs: { file: false },
});
