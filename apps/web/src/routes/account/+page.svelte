<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Card from "@lights-out/ui/card";
  import Link from "@lights-out/ui/link";
  import LinkList from "@lights-out/ui/link-list";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import { untrack } from "svelte";
  import { afterNavigate } from "$app/navigation";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import { live } from "#lib/refresh.svelte.ts";
  import type { PageProps } from "./$types";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: {},
    values: {},
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.account_log_out_busy(),
    failedText: m.account_log_out_failed(),
    loggedInAfter: false,
  });

  // The page shows one message only. A failed logout takes the place of a success message, also while
  // the logout is tried again.
  let logoutFailed = $state(untrack(() => !!answer));
  $effect(() => {
    if (form.failure) logoutFailed = true;
  });
  const success = $derived.by(() => {
    if (logoutFailed) return undefined;
    if (data.passwordChanged) return m.account_password_changed();
    if (data.nameChanged) return m.account_display_name_changed();
    return undefined;
  });

  // Without a new page, only an announcement says that the message has appeared. On the first page
  // that loads ("enter"), it is read with the rest of the page.
  afterNavigate(({ type }) => {
    if (type !== "enter" && success) live.announcement = success;
  });

  const details = $derived([
    { label: m.sign_up_display_name(), value: data.account.displayName },
    { label: m.form_email(), value: data.account.email },
  ]);
  const changes = [
    { href: "/account/display-name", text: m.account_display_name_link() },
    { href: "/account/password", text: m.account_password_link() },
  ];
  const title = $derived({ title: m.account_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-140 flex-col gap-6 sm:gap-8">
  <PageTitle title={m.account_title()} />
  <div class="flex flex-col gap-6">
    {#if form.failure}
      <Message kind="error" text={form.failure.message} />
    {:else if success}
      <Message kind="success" text={success} />
    {/if}
    <Card>
      <dl class="flex flex-col gap-4 wrap-anywhere">
        {#each details as { label, value } (label)}
          <div>
            <dt class="font-heading text-sm font-semibold uppercase text-muted-foreground">
              {label}
            </dt>
            <dd class="text-lg font-bold">{value}</dd>
          </div>
        {/each}
      </dl>
    </Card>
    <!-- The links to change something. Pointing at a link to a private page must not keep a
         session alive. -->
    <div data-sveltekit-preload-data="false">
      <LinkList links={changes} />
    </div>
    <!-- As wide as its text, and on small screens as the column. -->
    <form method="POST" {@attach form.send} class="flex flex-col sm:flex-row">
      <Button type="submit" look="second" busy={form.busy} busyLabel={m.account_log_out_busy()}>
        {m.account_log_out()}
      </Button>
    </form>
    <!-- Last and behind a line, apart from everyday actions. Pointing at a link to a private page
         must not keep a session alive. -->
    <p class="border-t pt-6" data-sveltekit-preload-data="false">
      <Link href="/account/delete">{m.account_delete_link()}</Link>
    </p>
  </div>
</div>
