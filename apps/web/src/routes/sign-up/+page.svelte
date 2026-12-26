<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Checkbox from "@lights-out/ui/checkbox";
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
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6">
  <PageTitle title={m.sign_up_title()} />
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
      {...form.control("email")}
    />
    <PasswordField
      name="password"
      autocomplete="new-password"
      showLabel={m.form_show_password()}
      label={m.form_password()}
      hint={m.form_password_hint()}
      required
      bind:value={form.values.password}
      {...form.control("password")}
    />
    <TextField
      name="displayName"
      autocomplete="nickname"
      label={m.sign_up_display_name()}
      hint={m.sign_up_display_name_hint()}
      required
      bind:value={form.values.displayName}
      {...form.control("displayName")}
    />
    <Checkbox
      name="isAtLeast16"
      required
      bind:checked={form.values.isAtLeast16}
      {...form.control("isAtLeast16")}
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
      {...form.control("termsVersion")}
    >
      {m.sign_up_accept()}
    </Checkbox>
    <Button type="submit" busy={form.busy} busyLabel={m.sign_up_busy()}>
      {m.sign_up_submit()}
    </Button>
  </form>
</div>
