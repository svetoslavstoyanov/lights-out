import { m } from "#lib/paraglide/messages.js";

/** A message for each code in specs/001-project-setup/contracts/errors.md. */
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
]);

/** What a player reads about an error, in their language. A code without a message has a general one. */
export const getErrorMessage = (code: string): string => (messages.get(code) ?? m.error_unknown)();

/**
 * The text that SvelteKit wants in every error. Its own plain page shows it when not even the layout
 * can be shown. It is on purpose not from the translation files, because that page must work when
 * everything else fails. It is always the same, so that no text of an error can reach a visitor.
 */
export const errorMessage = "Something went wrong";
