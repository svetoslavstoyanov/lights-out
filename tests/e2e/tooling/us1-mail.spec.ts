import { connect } from "node:net";
import { createInterface } from "node:readline";
import { expect } from "@playwright/test";
import { withApp } from "../support/app.ts";
import { container, docker, instanceName, port } from "../support/instance.ts";
import { test } from "../support/prepared.ts";

/** Sends one message the way any mail program would, without encryption or login. */
async function sendMail(smtpPort: number, subject: string): Promise<void> {
  const socket = connect({ port: smtpPort, host: "127.0.0.1" });
  socket.setTimeout(20_000, () => socket.destroy(new Error("The mail server is silent")));
  const failed = new Promise<never>((_, reject) => socket.once("error", reject));
  const lines = createInterface({ input: socket, crlfDelay: Infinity })[Symbol.asyncIterator]();

  const reply = async (code: number) => {
    for (;;) {
      const next = await Promise.race([lines.next(), failed]);
      if (next.done) throw new Error(`The mail server closed, ${code} expected`);
      // "250-..." is followed by more lines of the same reply.
      if (next.value[3] === "-") continue;
      expect(next.value.slice(0, 3), next.value).toBe(String(code));
      return;
    }
  };
  const say = async (text: string, code: number) => {
    socket.write(`${text}\r\n`);
    await reply(code);
  };

  try {
    await reply(220);
    await say("EHLO localhost", 250);
    await say("MAIL FROM:<sender@example.com>", 250);
    await say("RCPT TO:<player@example.com>", 250);
    await say("DATA", 354);
    await say(
      `From: sender@example.com\r\nTo: player@example.com\r\nSubject: ${subject}\r\n\r\nA test.\r\n.`,
      250,
    );
    await say("QUIT", 221);
  } finally {
    socket.destroy();
  }
}

test("FR-012 a message is caught by the local mail server, which cannot pass it on", async ({
  prepared,
}) => {
  test.setTimeout(15 * 60_000);
  await withApp(prepared.path, async () => {
    const id = container(instanceName(prepared.path), "mailpit");
    const [details] = JSON.parse(docker("inspect", id));
    const web = `http://127.0.0.1:${port(prepared.path, "MAIL_WEB_PORT")}`;

    expect(details.Config.Labels["com.docker.compose.project.config_files"]).toMatch(
      /[/\\]compose\.yaml$/,
    );
    // Checked before anything is sent.
    const settings: string[] = [
      ...(details.Config.Env ?? []),
      ...(details.Config.Entrypoint ?? []),
      ...(details.Config.Cmd ?? []),
    ];
    expect(
      settings.filter((one) => /^MP_SMTP_(RELAY|FORWARD)|^--smtp-(relay|forward)/.test(one)),
      "settings for onward delivery",
    ).toEqual([]);
    const { MessageRelay } = await (await fetch(`${web}/api/v1/webui`)).json();
    expect(MessageRelay.Enabled, "Mailpit's relay").toBe(false);

    const subject = `qa-mail-${Date.now()}`;
    await sendMail(port(prepared.path, "SMTP_PORT"), subject);

    await expect
      .poll(async () => {
        const { messages } = await (await fetch(`${web}/api/v1/messages`)).json();
        return messages.map((message: { Subject: string }) => message.Subject);
      })
      .toContain(subject);
  });
});
