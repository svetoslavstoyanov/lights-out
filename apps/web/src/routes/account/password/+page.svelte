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
  import { changePasswordRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: changePasswordRules,
    values: { currentPassword: "", newPassword: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.reset_password_busy(),
    failedText: m.change_password_failed(),
  });

  const resetLink = { href: "/forgot-password", text: m.forgot_password_title() };
  const title = $derived({ title: m.change_password_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-140 flex-col gap-6">
  <PageTitle title={m.change_password_title()} text={m.change_password_text()} />
  <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
    {#if form.failure}
      <Message
        kind="error"
        text={form.failure.message}
        link={form.failure.code === "login_locked" ? resetLink : undefined}
      />
    {/if}
    <p class="text-muted-foreground">{m.form_all_required()}</p>
    <!-- Only for password managers, so that they know which account gets the new password. -->
    {#if data.email}
      <input type="email" autocomplete="username" value={data.email} hidden readonly />
    {/if}
    <PasswordField
      name="currentPassword"
      autocomplete="current-password"
      showLabel={m.change_password_show_current()}
      label={m.change_password_current()}
      required
      bind:value={form.values.currentPassword}
      {...form.controls.currentPassword}
    />
    <PasswordField
      name="newPassword"
      autocomplete="new-password"
      showLabel={m.change_password_show_new()}
      label={m.reset_password_new()}
      hint={m.form_password_hint()}
      required
      bind:value={form.values.newPassword}
      {...form.controls.newPassword}
    />
    <!-- As wide as its text, and on small screens as the column. -->
    <div class="flex flex-col sm:flex-row">
      <Button type="submit" busy={form.busy} busyLabel={m.reset_password_busy()}>
        {m.reset_password_submit()}
      </Button>
    </div>
  </form>
  <!-- Pointing at a link to a private page must not keep a session alive. -->
  <p data-sveltekit-preload-data="false"><Link href="/account">{m.delete_account_back()}</Link></p>
</div>
