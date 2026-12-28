import type { RequestError } from "@lights-out/api-client";
import { m } from "#lib/paraglide/messages.js";

/** A message for each code in contracts/errors.md of specs/001-project-setup and specs/002-accounts. */
export const messages = new Map<string, () => string>([
  ["bad_request", m.error_bad_request],
  ["validation_failed", m.error_validation_failed],
  ["not_found", m.error_not_found],
  ["method_not_allowed", m.error_method_not_allowed],
  ["unsupported_media_type", m.error_unsupported_media_type],
  ["internal_error", m.error_internal_error],
  ["request_failed", m.error_request_failed],
  ["service_unavailable", m.error_service_unavailable],
  ["unexpected_response", m.error_unexpected_response],
  ["invalid_credentials", m.error_invalid_credentials],
  ["not_logged_in", m.error_not_logged_in],
  ["login_locked", m.error_login_locked],
  ["too_many_requests", m.error_too_many_requests],
  ["wrong_password", m.error_wrong_password],
  ["link_unknown", m.error_link_unknown],
  ["link_used", m.error_link_used],
  ["link_replaced", m.error_link_replaced],
  ["link_expired", m.error_link_expired],
]);

/**
 * What a player reads about an error of `toResult`, in their language. A code without a message has
 * a general one.
 */
export function getErrorMessage({
  code,
  retryAfter,
}: Pick<RequestError, "code" | "retryAfter">): string {
  if (code === "too_many_requests" && retryAfter !== undefined) {
    return m.error_too_many_requests_minutes({ minutes: Math.ceil(retryAfter / 60) });
  }
  return (messages.get(code) ?? m.error_unknown)();
}

/**
 * A message for each field code in contracts/errors.md of specs/002-accounts and
 * specs/003-profile-account-deletion, or for one field with it.
 */
export const fieldMessages = new Map<string, () => string>([
  ["required", m.error_field_required],
  ["termsVersion.required", m.error_field_terms_required],
  ["privacyVersion.required", m.error_field_terms_required],
  ["too_short", m.error_field_too_short],
  ["password.too_short", m.error_field_password_too_short],
  ["newPassword.too_short", m.error_field_password_too_short],
  ["displayName.too_short", m.error_field_display_name_too_short],
  ["too_long", m.error_field_too_long],
  ["password.too_long", m.error_field_password_too_long],
  ["currentPassword.too_long", m.error_field_password_too_long],
  ["newPassword.too_long", m.error_field_password_too_long],
  ["displayName.too_long", m.error_field_display_name_too_long],
  ["invalid_email", m.error_field_invalid_email],
  ["password.invalid_characters", m.error_field_password_invalid_characters],
  ["newPassword.invalid_characters", m.error_field_password_invalid_characters],
  ["displayName.invalid_characters", m.error_field_display_name_invalid_characters],
  ["taken", m.error_field_taken],
  ["too_common", m.error_field_too_common],
  ["must_accept", m.error_field_must_accept],
  ["outdated", m.error_field_outdated],
]);

/** What a player reads next to a field, for one of its codes in the `errors` of an error. */
export const getFieldMessage = (field: string, code: string): string =>
  (fieldMessages.get(`${field}.${code}`) ?? fieldMessages.get(code) ?? m.error_field_unknown)();

/**
 * The text that SvelteKit wants in every error. Its own plain page shows it when not even the layout
 * can be shown. It is on purpose not from the translation files, because that page must work when
 * everything else fails. It is always the same, so that no text of an error can reach a visitor.
 */
export const errorMessage = "Something went wrong";
