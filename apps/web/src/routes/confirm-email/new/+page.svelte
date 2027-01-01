<script lang="ts">
  import Button from "@lights-out/ui/button";
  import HintList from "@lights-out/ui/hint-list";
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
    // If it was sent before the scripts had loaded, the page opens again with the address still in it.
    values: { email: untrack(() => answer?.values.email ?? "") },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => (answer?.code ? answer : null)),
    busyText: m.confirm_email_new_busy(),
    doneText: m.confirm_email_new_sent(),
  });
  // Not while the next try is sent or after it failed, because then it is no longer true.
  const sent = $derived(answer?.sent && !form.busy && !form.failure);

  const hints = [
    { text: m.no_email_spam() },
    { text: m.no_email_limit() },
    { text: m.no_email_confirmed(), link: { href: "/log-in", text: m.log_in_link() } },
    { text: m.no_email_week(), link: { href: "/sign-up", text: m.sign_up_again() } },
  ];

  const title = $derived({
    title: sent ? m.check_email_title() : m.confirm_email_new_title(),
    productName: data.productName,
  });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  <PageTitle title={m.confirm_email_new_title()} text={m.confirm_email_new_text()} />
  <div class="flex flex-col gap-6">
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
      <!-- As wide as its text, and on small screens as the form. -->
      <div class="flex flex-col sm:flex-row">
        <Button type="submit" busy={form.busy} busyLabel={m.confirm_email_new_busy()}>
          {m.confirm_email_new_submit()}
        </Button>
      </div>
    </form>
    {#if sent}<HintList title={m.no_email_title()} items={hints} />{/if}
  </div>
</div>
