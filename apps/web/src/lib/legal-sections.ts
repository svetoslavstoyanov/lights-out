import { m } from "#lib/paraglide/messages.js";

// Apart from legal.ts, so that only the two pages that show these texts load them.

/** What the texts of the sections name. Each comes from the settings. */
interface LegalValues {
  productName: string;
  productDomain: string;
  supportEmail: string;
}

/**
 * A section of the terms or privacy policy: an `h2` and its text. A blank line in a text, `\n\n`,
 * starts a new paragraph. There are no other marks in a text.
 */
interface LegalSection {
  title: (values: LegalValues) => string;
  text: (values: LegalValues) => string;
}

/** The sections of the terms of use, in their order. */
export const termsSections: LegalSection[] = [
  { title: m.terms_service_title, text: m.terms_service_text },
  { title: m.terms_development_title, text: m.terms_development_text },
  { title: m.terms_account_title, text: m.terms_account_text },
  { title: m.terms_names_title, text: m.terms_names_text },
  { title: m.terms_use_title, text: m.terms_use_text },
  { title: m.terms_guarantee_title, text: m.terms_guarantee_text },
  { title: m.terms_changes_title, text: m.terms_changes_text },
  { title: m.terms_contact_title, text: m.terms_contact_text },
];

/** The sections of the privacy policy, in their order. */
export const privacySections: LegalSection[] = [
  { title: m.privacy_contact_title, text: m.privacy_contact_text },
  { title: m.privacy_account_title, text: m.privacy_account_text },
  { title: m.privacy_age_title, text: m.privacy_age_text },
  { title: m.privacy_deletion_title, text: m.privacy_deletion_text },
  { title: m.privacy_sessions_title, text: m.privacy_sessions_text },
  { title: m.privacy_cookies_title, text: m.privacy_cookies_text },
  { title: m.privacy_records_title, text: m.privacy_records_text },
  { title: m.privacy_limits_title, text: m.privacy_limits_text },
  { title: m.privacy_emails_title, text: m.privacy_emails_text },
  { title: m.privacy_tracking_title, text: m.privacy_tracking_text },
  { title: m.privacy_logs_title, text: m.privacy_logs_text },
  { title: m.privacy_rights_title, text: m.privacy_rights_text },
];
