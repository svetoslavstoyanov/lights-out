<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Link from "@lights-out/ui/link";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import TextField from "@lights-out/ui/text-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { newLinkRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: newLinkRules,
    // Without JavaScript, the page opens again after sending, with the address still in it.
    values: { email: untrack(() => answer?.values.email ?? "") },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => (answer?.code ? answer : null)),
    busyText: m.confirm_email_new_busy(),
    doneText: m.confirm_email_new_sent(),
  });
  // Not while the next try is sent or after it failed, because then it is no longer true.
  const sent = $derived(answer?.sent && !form.busy && !form.failure);

  const title = $derived({
    title: sent ? m.check_email_title() : m.confirm_email_new_title(),
    productName: data.productName,
  });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6">
  <PageTitle title={m.confirm_email_new_title()} text={m.confirm_email_new_text()} />
  <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
    {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
    {#if sent}<Message kind="information" text={m.confirm_email_new_sent()} />{/if}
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
      {m.confirm_email_new_submit()}
    </Button>
  </form>
  {#if sent}
    <h2>{m.no_email_title()}</h2>
    <ul>
      <li>{m.no_email_spam()}</li>
      <li>{m.no_email_limit()}</li>
      <li>{m.no_email_confirmed()} <Link href="/log-in">{m.log_in_link()}</Link></li>
      <li>{m.no_email_week()} <Link href="/sign-up">{m.sign_up_again()}</Link></li>
    </ul>
  {/if}
</div>
