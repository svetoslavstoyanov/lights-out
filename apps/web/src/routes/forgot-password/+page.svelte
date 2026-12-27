<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import TextField from "@lights-out/ui/text-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { forgotPasswordRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: forgotPasswordRules,
    // Without JavaScript, the page opens again after sending, with the address still in it.
    values: { email: untrack(() => answer?.values.email ?? "") },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => (answer?.code ? answer : null)),
    busyText: m.confirm_email_new_busy(),
    doneText: m.forgot_password_sent(),
  });
  // Not while the next try is sent or after it failed, because then it is no longer true.
  const sent = $derived(answer?.sent && !form.busy && !form.failure);

  const title = $derived({
    title: sent ? m.check_email_title() : m.forgot_password_title(),
    productName: data.productName,
  });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<PageTitle title={m.forgot_password_title()} />
<form method="POST" novalidate {@attach form.send}>
  {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
  {#if sent}<Message kind="information" text={m.forgot_password_sent()} />{/if}
  <TextField
    name="email"
    type="email"
    autocomplete="email"
    label={m.form_email()}
    required
    bind:value={form.values.email}
    {...form.controls.email}
  />
  <Button type="submit" busy={form.busy} busyLabel={m.confirm_email_new_busy()}>
    {m.forgot_password_submit()}
  </Button>
</form>
