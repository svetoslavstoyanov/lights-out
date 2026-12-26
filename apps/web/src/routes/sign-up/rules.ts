import { zSignUpRequest } from "@lights-out/api-client/rules";
import { z } from "zod";

const { email, password, displayName, termsVersion } = zSignUpRequest.shape;

/**
 * What the browser and the web server check before the API does. The one checkbox for the terms and
 * the privacy policy is `termsVersion`: the accepted version, or empty.
 */
export const signUpRules = {
  email,
  password,
  displayName,
  // The generated rule also allows `false`.
  isAtLeast16: z.literal(true),
  termsVersion,
};
