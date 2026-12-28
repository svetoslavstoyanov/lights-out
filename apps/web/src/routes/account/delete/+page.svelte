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
  import { deleteAccountRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: deleteAccountRules,
    values: { password: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.delete_account_busy(),
    failedText: m.delete_account_failed(),
  });

  const resetLink = { href: "/forgot-password", text: m.forgot_password_title() };
  const title = $derived({ title: m.delete_account_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<!-- Only what the form needs to work. The design comes with T016 of specs/003. -->
<div class="mx-auto flex max-w-md flex-col gap-6">
  <PageTitle title={m.delete_account_title()} />
  <Message kind="warning" text={m.delete_account_warning()} />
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
    <div class="flex flex-col sm:flex-row">
      <Button type="submit" look="destructive" busy={form.busy} busyLabel={m.delete_account_busy()}>
        {m.delete_account_submit()}
      </Button>
    </div>
  </form>
  <!-- Pointing at a link to a private page must not keep a session alive. -->
  <p data-sveltekit-preload-data="off">
    <Link href="/account">{m.delete_account_back()}</Link>
  </p>
</div>
