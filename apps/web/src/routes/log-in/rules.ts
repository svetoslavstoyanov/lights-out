import { zLogInRequest } from "@lights-out/api-client/rules";
import { email, password } from "#lib/rules.ts";

/** What the browser and the web server check before the API does. */
export const logInRules = { email, password, stayLoggedIn: zLogInRequest.shape.stayLoggedIn };
