import { newPassword } from "#lib/rules.ts";

/** What the browser and the web server check before the API does. */
export const resetPasswordRules = { password: newPassword };
