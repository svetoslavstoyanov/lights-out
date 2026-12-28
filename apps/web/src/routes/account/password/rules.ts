import { zChangePasswordRequest } from "@lights-out/api-client/rules";

/** What the browser and the web server check before the API does. */
export const changePasswordRules = {
  currentPassword: zChangePasswordRequest.shape.currentPassword,
  newPassword: zChangePasswordRequest.shape.newPassword,
};
