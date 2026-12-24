import type { Locale } from "#lib/paraglide/runtime.js";

/**
 * Writes a date and time for a visitor, such as `Dec 24, 2026, 14:32:05 UTC`. Always in UTC, because
 * the web server does not know the visitor's time zone.
 */
export const formatDateTime = (date: Date, locale: Locale): string =>
  new Intl.DateTimeFormat(locale, {
    dateStyle: "medium",
    timeStyle: "long",
    timeZone: "UTC",
    // A 24-hour clock that starts the day with 00, not 24.
    hourCycle: "h23",
  }).format(date);
