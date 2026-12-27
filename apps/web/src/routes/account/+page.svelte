<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: {},
    values: {},
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.account_log_out_busy(),
    failedText: m.account_log_out_failed(),
  });

  const title = $derived({ title: m.account_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<PageTitle title={m.account_title()} />
{#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
<dl>
  <dt>{m.sign_up_display_name()}</dt>
  <dd>{data.account.displayName}</dd>
  <dt>{m.form_email()}</dt>
  <dd>{data.account.email}</dd>
</dl>
<form method="POST" {@attach form.send}>
  <Button type="submit" busy={form.busy} busyLabel={m.account_log_out_busy()}>
    {m.account_log_out()}
  </Button>
</form>
