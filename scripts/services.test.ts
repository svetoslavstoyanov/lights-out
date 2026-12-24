import { expect, it } from "vite-plus/test";
import { parsePublishedPorts } from "./services.ts";

it("reads the published ports from Compose, one service on each line", () => {
  const output = `{"Service":"mailpit","Publishers":[{"PublishedPort":8025},{"PublishedPort":10250}]}
{"Service":"postgres","Publishers":[{"PublishedPort":54320},{"PublishedPort":0}]}
`;

  expect(parsePublishedPorts(output)).toEqual(new Set([8025, 10250, 54320, 0]));
  expect(parsePublishedPorts("")).toEqual(new Set());
});
