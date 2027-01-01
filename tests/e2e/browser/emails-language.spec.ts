import { readFileSync } from "node:fs";
import { join } from "node:path";
import {
  button,
  emailField,
  heading,
  main,
  newDetails,
  open,
  productDomain,
} from "../support/accounts.ts";
import { chooseTestLanguage } from "../support/checks.ts";
import { repositoryRoot } from "../support/commands.ts";
import { connectionHeaders, expect, test } from "../support/connection.ts";
import { emailsTo, linkTo, waitForEmails } from "../support/mail.ts";
import { productName, supportEmail } from "../support/status.ts";

// The language of emails (002 FR-017, FR-018): that of the visitor who signs up, and from then on
// that of the account.

const messages: Record<string, string> = JSON.parse(
  readFileSync(join(repositoryRoot, "apps/web/messages/en-XA.json"), "utf8"),
);

/** A text of the test language, with its values filled in. */
const inTestLanguage = (key: string, values: Record<string, string> = {}) => {
  expect(messages[key], `${key} in en-XA.json`).toBeDefined();
  return Object.entries({ productName: productName(), ...values }).reduce(
    (text, [name, value]) => text.replaceAll(`{${name}}`, value),
    messages[key],
  );
};

const emailText = (key: string, values: Record<string, string>) => {
  const footer = inTestLanguage("email_footer", {
    productDomain: productDomain(),
    supportEmail: supportEmail(),
  });
  return `${inTestLanguage(key, values)}\n\n${footer}`;
};

const plain = (email: { text: string }) => email.text.replaceAll("\r\n", "\n").trim();

test("FR-017 FR-018 a sign-up email is in the language of the visitor, a reset email in that of the account", async ({
  page,
  browser,
  baseURL,
}) => {
  test.setTimeout(90_000);
  const details = newDetails();
  const visitor = await browser.newContext({ extraHTTPHeaders: connectionHeaders() });
  await chooseTestLanguage(visitor, baseURL!);
  const other = await visitor.newPage();
  const field = (key: string) => main(other).getByLabel(inTestLanguage(key), { exact: true });

  await open(other, "/sign-up", inTestLanguage("sign_up_title"));
  await field("form_email").fill(details.email);
  await field("form_password").fill(details.password);
  await field("sign_up_display_name").fill(details.displayName);
  for (const box of await main(other).getByRole("checkbox").all()) await box.check();
  await button(other, inTestLanguage("sign_up_submit")).click();
  await expect(heading(other)).toHaveText(inTestLanguage("check_email_title"));

  const [confirmation] = await waitForEmails(details.email);
  const confirmLink = linkTo(confirmation, "/confirm-email");
  expect(confirmation.subject).toBe(inTestLanguage("email_confirm_subject"));
  expect(plain(confirmation)).toBe(
    emailText("email_confirm_text", { displayName: details.displayName, link: confirmLink }),
  );
  await other.goto(confirmLink, { waitUntil: "networkidle" });
  await field("form_password").fill(details.password);
  await button(other, inTestLanguage("confirm_email_submit")).click();
  await expect(heading(other)).toHaveText(inTestLanguage("log_in_title"));
  await visitor.close();

  await open(page, "/forgot-password", "Reset your password");
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await emailField(page).fill(details.email);
  await button(page, "Send reset email").click();
  await expect(main(page)).toContainText("If an account uses this email address");

  await waitForEmails(details.email, 2);
  const [reset] = await emailsTo(details.email);
  expect(reset.subject).toBe(inTestLanguage("email_password_reset_subject"));
  expect(plain(reset)).toBe(
    emailText("email_password_reset_text", { link: linkTo(reset, "/reset-password") }),
  );
});
