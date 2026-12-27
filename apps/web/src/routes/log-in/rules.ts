import { zLogInRequest } from "@lights-out/api-client/rules";

const { email, password, stayLoggedIn } = zLogInRequest.shape;

/** What the browser and the web server check before the API does. */
export const logInRules = { email, password, stayLoggedIn };
