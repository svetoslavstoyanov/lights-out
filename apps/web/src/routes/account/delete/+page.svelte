<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Card from "@lights-out/ui/card";
  import { Trash2 } from "@lights-out/ui/icons";
  import Link from "@lights-out/ui/link";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import PasswordField from "@lights-out/ui/password-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { deleteAccountRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: deleteAccountRules,
    values: { password: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.delete_account_busy(),
    failedText: m.delete_account_failed(),
    loggedInAfter: false,
  });

  const sections = [
    {
      title: m.delete_account_removed_title(),
      items: [
        m.delete_account_removed_details(),
        m.delete_account_removed_settings(),
        m.delete_account_removed_sessions(),
        m.delete_account_removed_links(),
      ],
    },
    {
      title: m.delete_account_kept_title(),
      items: [
        m.delete_account_kept_records(),
        m.delete_account_kept_id(),
        m.delete_account_kept_backups(),
        m.delete_account_kept_limits(),
      ],
    },
  ];
  const resetLink = { href: "/forgot-password", text: m.forgot_password_title() };
  const title = $derived({ title: m.delete_account_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-140 flex-col gap-6">
  <PageTitle title={m.delete_account_title()} />
  <Message kind="warning" text={m.delete_account_warning()} />
  <Card>
    <div class="flex flex-col gap-4 wrap-anywhere">
      {#each sections as { title, items } (title)}
        <div class="flex flex-col gap-2">
          <h2 class="text-lg font-semibold uppercase">{title}</h2>
          <ul class="flex list-disc flex-col gap-2 pl-4.5 marker:text-primary">
            {#each items as item (item)}
              <li>{item}</li>
            {/each}
          </ul>
        </div>
      {/each}
      <p><Link href="/privacy">{m.delete_account_privacy()}</Link></p>
    </div>
  </Card>
  <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
    {#if form.failure}
      <Message
        kind="error"
        text={form.failure.message}
        link={form.failure.code === "login_locked" ? resetLink : undefined}
      />
    {/if}
    <PasswordField
      name="password"
      autocomplete="current-password"
      showLabel={m.form_show_password()}
      label={m.form_password()}
      hint={m.delete_account_password_hint()}
      required
      bind:value={form.values.password}
      {...form.controls.password}
    />
    <!-- As wide as its text, and on small screens as the form. -->
    <div class="flex flex-col sm:flex-row">
      <Button type="submit" look="destructive" busy={form.busy} busyLabel={m.delete_account_busy()}>
        <Trash2 />
        {m.delete_account_submit()}
      </Button>
    </div>
  </form>
  <!-- Pointing at a link to a private page must not keep a session alive. -->
  <p data-sveltekit-preload-data="false">
    <Link href="/account">{m.delete_account_back()}</Link>
  </p>
</div>
