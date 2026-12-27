<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Link from "@lights-out/ui/link";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import PasswordField from "@lights-out/ui/password-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { resetPasswordRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: resetPasswordRules,
    values: { password: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => (answer?.code ? answer : null)),
    busyText: m.reset_password_busy(),
  });

  const askNew = { href: "/forgot-password", text: m.confirm_email_ask_new() };
  const reasons = {
    used: {
      text: m.reset_password_link_used(),
      links: [{ href: "/log-in", text: m.log_in_link() }, askNew],
    },
    replaced: { text: m.error_link_replaced(), links: [askNew] },
    expired: { text: m.error_link_expired(), links: [askNew] },
    unknown: { text: m.reset_password_link_unknown(), links: [askNew] },
  };

  // A link can also stop working while the page is open. Then only the answer knows it.
  const link = $derived(answer?.link ?? data.link);
  /** Why the link does not work, or nothing when it does. */
  const reason = $derived(link === "valid" ? undefined : reasons[link]);

  const isFailedTry = $derived(!reason && !!form.failure);
  const title = $derived({
    title: reason ? m.confirm_email_failed_title() : m.reset_password_title(),
    productName: data.productName,
  });
</script>

<svelte:head>
  <title>{isFailedTry ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

{#if reason}
  <PageTitle title={m.confirm_email_failed_title()} text={reason.text} />
  {#each reason.links as { href, text } (href)}
    <Link {href}>{text}</Link>
  {/each}
{:else}
  <PageTitle title={m.reset_password_title()} />
  <form method="POST" novalidate {@attach form.send}>
    {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
    <PasswordField
      name="password"
      autocomplete="new-password"
      showLabel={m.form_show_password()}
      label={m.reset_password_new()}
      hint={m.form_password_hint()}
      required
      bind:value={form.values.password}
      {...form.controls.password}
    />
    <Button type="submit" busy={form.busy} busyLabel={m.reset_password_busy()}>
      {m.reset_password_submit()}
    </Button>
  </form>
{/if}
