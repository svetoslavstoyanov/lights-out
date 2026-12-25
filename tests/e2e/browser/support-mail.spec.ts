import { expect, test } from "../support/connection.ts";
import { emailsTo, linkTo, mailUrl, newEmail, waitForEmails } from "../support/mail.ts";

// An example for the tests of emails. The app sends none yet, so this hands them to Mailpit itself.
async function send(to: string, subject: string, text: string): Promise<void> {
  const response = await fetch(`${mailUrl()}/api/v1/send`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({
      From: { Name: "Example", Email: "support@test.example" },
      To: [{ Email: to }],
      Subject: subject,
      Text: text,
    }),
  });
  expect(response.status).toBe(200);
}

test("the emails to one address are read with their links, the newest first", async ({
  baseURL,
}) => {
  const address = newEmail();
  await send(address, "First", "No link here.");
  await send(address, "Second", `Open ${baseURL}/confirm-email?token=abc_-1\r\nor not.`);
  await send(newEmail(), "Of another player", `${baseURL}/confirm-email?token=other`);

  const emails = await waitForEmails(address, 2);

  expect(emails.map((email) => email.subject)).toEqual(["Second", "First"]);
  expect(emails[0].from).toEqual({ name: "Example", address: "support@test.example" });
  expect(linkTo(emails[0], "/confirm-email")).toBe(`${baseURL}/confirm-email?token=abc_-1`);
  expect(await emailsTo(newEmail())).toEqual([]);
});
