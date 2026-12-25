import { expect } from "@playwright/test";

// The emails of the test copy of the app, read from its Mailpit. All tests share one mailbox, so
// each test uses addresses of its own, from `newEmail`.

export interface Email {
  from: { name: string; address: string };
  subject: string;
  text: string;
}

/** An address that no other test uses. */
export const newEmail = () => `player-${crypto.randomUUID()}@test.example`;

/** The address of Mailpit, which `vp run test:e2e` sets. */
export function mailUrl(): string {
  const url = process.env.TEST_MAIL_URL;
  if (!url) throw new Error("TEST_MAIL_URL is not set, so no test app is running");
  return url;
}

async function read(path: string) {
  const response = await fetch(`${mailUrl()}${path}`, { signal: AbortSignal.timeout(10_000) });
  if (!response.ok) throw new Error(`Mailpit answered ${response.status} to ${path}`);
  return response.json();
}

/** The emails to this address that have arrived by now, the newest first. */
export async function emailsTo(address: string): Promise<Email[]> {
  const query = encodeURIComponent(`to:"${address}"`);
  const { messages } = await read(`/api/v1/search?limit=200&query=${query}`);
  return Promise.all(
    messages.map(async ({ ID }: { ID: string }) => {
      const message = await read(`/api/v1/message/${ID}`);
      return {
        from: { name: message.From.Name, address: message.From.Address },
        subject: message.Subject,
        text: message.Text,
      };
    }),
  );
}

/**
 * Waits until this many emails to the address have arrived, at most 30 seconds (SC-003), and
 * returns them, the newest first.
 */
export async function waitForEmails(address: string, count = 1): Promise<Email[]> {
  let emails: Email[] = [];
  await expect
    .poll(async () => (emails = await emailsTo(address)).length, {
      message: `emails to ${address}`,
      timeout: 30_000,
    })
    .toBeGreaterThanOrEqual(count);
  return emails;
}

/** Every web address in the text of an email, in its order. */
export const linksIn = (email: Email): URL[] =>
  [...email.text.matchAll(/https?:\/\/[^\s<>"]+/g)].map(([link]) => new URL(link));

/** The one link of an email to this page, such as "/confirm-email", ready for `page.goto`. */
export function linkTo(email: Email, path: string): string {
  const found = linksIn(email).filter((link) => link.pathname === path);
  expect(found, `links to ${path} in "${email.subject}"`).toHaveLength(1);
  return found[0].href;
}
