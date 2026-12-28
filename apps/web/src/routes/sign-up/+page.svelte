<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Checkbox from "@lights-out/ui/checkbox";
  import Link from "@lights-out/ui/link";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import PasswordField from "@lights-out/ui/password-field";
  import TextField from "@lights-out/ui/text-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { signUpRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: signUpRules,
    values: { email: "", password: "", displayName: "", isAtLeast16: false, termsVersion: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.sign_up_busy(),
  });
  // The versions that the visitor sees and accepts.
  const versions = $derived(answer?.versions ?? data.versions);

  const title = $derived({ title: m.sign_up_title(), productName: data.productName });

  // The sentence has its links where its language puts them. Each mark starts or ends one.
  const addresses: Record<string, string> = { terms: "/terms", privacy: "/privacy" };
  const sentence: { text: string; href?: string }[] = [];
  let href: string | undefined;
  for (const part of m.sign_up_accept.parts()) {
    if (part.type === "text") sentence.push({ text: part.value, href });
    else href = part.type === "markup-start" ? addresses[part.name] : undefined;
  }
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  <PageTitle title={m.sign_up_title()} />
  <div class="flex flex-col gap-6">
    <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
      {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
      <p class="text-muted-foreground">{m.form_all_required()}</p>
      <TextField
        name="email"
        type="email"
        autocomplete="email"
        label={m.form_email()}
        hint={m.sign_up_email_hint()}
        required
        bind:value={form.values.email}
        {...form.controls.email}
      />
      <PasswordField
        name="password"
        autocomplete="new-password"
        showLabel={m.form_show_password()}
        label={m.form_password()}
        hint={m.form_password_hint()}
        required
        bind:value={form.values.password}
        {...form.controls.password}
      />
      <TextField
        name="displayName"
        autocomplete="nickname"
        label={m.sign_up_display_name()}
        hint={m.sign_up_display_name_hint()}
        required
        bind:value={form.values.displayName}
        {...form.controls.displayName}
      />
      <Checkbox
        name="isAtLeast16"
        required
        bind:checked={form.values.isAtLeast16}
        {...form.controls.isAtLeast16}
      >
        {m.sign_up_age()}
      </Checkbox>
      <input type="hidden" name="termsVersion" value={versions.terms} />
      <input type="hidden" name="privacyVersion" value={versions.privacy} />
      <Checkbox
        name="accepted"
        hint={m.form_links_new_tab()}
        required
        bind:checked={
          () => form.values.termsVersion !== "",
          (checked) => (form.values.termsVersion = checked ? versions.terms : "")
        }
        {...form.controls.termsVersion}
      >
        <!-- On one line, so that no space comes between the parts. -->
        {#each sentence as { text, href }, index (index)}{#if href}<Link
              {href}
              look="inline"
              newTab
            >
              {text}
            </Link>{:else}{text}{/if}{/each}
      </Checkbox>
      <!-- As wide as its text, and on small screens as the form. -->
      <div class="flex flex-col sm:flex-row">
        <Button type="submit" busy={form.busy} busyLabel={m.sign_up_busy()}>
          {m.sign_up_submit()}
        </Button>
      </div>
    </form>
    <p class="flex flex-wrap items-center gap-x-2 wrap-anywhere">
      {m.sign_up_have_account()}
      <Link href="/log-in">{m.log_in_link()}</Link>
    </p>
  </div>
</div>
