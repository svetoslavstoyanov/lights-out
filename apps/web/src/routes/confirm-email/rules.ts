import { zConfirmEmailRequest } from "@lights-out/api-client/rules";

/** What the browser and the web server check before the API does. */
export const confirmEmailRules = { password: zConfirmEmailRequest.shape.password };
