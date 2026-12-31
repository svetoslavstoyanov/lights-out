import { zDeleteAccountRequest } from "@lights-out/api-client/rules";

/** What the browser checks before the API does. */
export const deleteAccountRules = { password: zDeleteAccountRequest.shape.password };
