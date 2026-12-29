import { zChangeDisplayNameRequest } from "@lights-out/api-client/rules";

/** What the browser checks before the API does. The web server passes the name on unchecked. */
export const changeDisplayNameRules = {
  displayName: zChangeDisplayNameRequest.shape.displayName,
};
