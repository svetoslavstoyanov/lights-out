import { zSignUpRequest } from "@lights-out/api-client/rules";
import { z } from "zod";
import { displayName, email, newPassword } from "#lib/rules.ts";

/**
 * What the browser and the web server check before the API does. The one checkbox for the terms and
 * the privacy policy is `termsVersion`: the accepted version, or empty.
 */
export const signUpRules = {
  email,
  password: newPassword,
  displayName,
  // The generated rule also allows `false`.
  isAtLeast16: z.literal(true),
  termsVersion: zSignUpRequest.shape.termsVersion,
};
