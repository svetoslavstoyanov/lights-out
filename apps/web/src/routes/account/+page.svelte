<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Card from "@lights-out/ui/card";
  import Link from "@lights-out/ui/link";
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

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  <PageTitle title={m.account_title()} />
  <div class="flex flex-col gap-6">
    {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
    <Card>
      <dl class="flex flex-col gap-4 wrap-anywhere">
        <div>
          <dt class="text-sm text-muted-foreground">{m.sign_up_display_name()}</dt>
          <dd>{data.account.displayName}</dd>
        </div>
        <div>
          <dt class="text-sm text-muted-foreground">{m.form_email()}</dt>
          <dd>{data.account.email}</dd>
        </div>
      </dl>
    </Card>
    <!-- As wide as its text, and on small screens as the column. -->
    <form method="POST" {@attach form.send} class="flex flex-col sm:flex-row">
      <Button type="submit" look="second" busy={form.busy} busyLabel={m.account_log_out_busy()}>
        {m.account_log_out()}
      </Button>
    </form>
    <!-- Last and behind a line, apart from everyday actions. Pointing at a link to a private page
         must not keep a session alive. -->
    <p class="border-t pt-6" data-sveltekit-preload-data="off">
      <Link href="/account/delete">{m.account_delete_link()}</Link>
    </p>
  </div>
</div>
