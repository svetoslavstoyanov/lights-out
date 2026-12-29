<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import TextField from "@lights-out/ui/text-field";
  import { untrack } from "svelte";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";
  import { changeDisplayNameRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: changeDisplayNameRules,
    // The current name. What was typed in a failed try takes its place, also when that is empty.
    values: { displayName: untrack(() => data.displayName) ?? "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => answer),
    busyText: m.reset_password_busy(),
    failedText: m.change_display_name_failed(),
  });

  const title = $derived({ title: m.change_display_name_title(), productName: data.productName });
</script>

<svelte:head>
  <title>{form.failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6">
  <PageTitle title={m.change_display_name_title()} />
  <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
    {#if form.failure}<Message kind="error" text={form.failure.message} />{/if}
    <TextField
      name="displayName"
      autocomplete="nickname"
      label={m.sign_up_display_name()}
      hint={m.sign_up_display_name_hint()}
      required
      bind:value={form.values.displayName}
      {...form.controls.displayName}
    />
    <Button type="submit" busy={form.busy} busyLabel={m.reset_password_busy()}>
      {m.change_display_name_submit()}
    </Button>
  </form>
</div>
