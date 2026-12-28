<script lang="ts">
  import Button from "@lights-out/ui/button";
  import Checkbox from "@lights-out/ui/checkbox";
  import Link from "@lights-out/ui/link";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import PasswordField from "@lights-out/ui/password-field";
  import TextField from "@lights-out/ui/text-field";
  import { untrack } from "svelte";
  import { afterNavigate, onNavigate } from "$app/navigation";
  import { createActionForm } from "#lib/action-form.svelte.ts";
  import { m } from "#lib/paraglide/messages.js";
  import { live } from "#lib/refresh.svelte.ts";
  import type { PageProps } from "./$types";
  import { logInRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();
  const form = createActionForm({
    rules: logInRules,
    values: { email: "", password: "", stayLoggedIn: false },
    answer: untrack(() => answer),
    busyText: m.log_in_busy(),
  });
  /*
   * The visitor has sent the form since they arrived. `form.failure` alone cannot say it: it is
   * empty while the form is sent, and it stays when a link leads to this page again.
   */
  let tried = $state(untrack(() => !!answer));
  const failure = $derived(tried ? form.failure : undefined);
  /** Why the visitor is here, until their first try. */
  const arrival = $derived.by(() => {
    if (tried) return undefined;
    if (data.confirmed) return { kind: "success" as const, text: m.log_in_confirmed() };
    if (data.reset) return { kind: "success" as const, text: m.log_in_reset() };
    return data.needed ? { kind: "information" as const, text: m.log_in_needed() } : undefined;
  });
  /** What helps after a failed try, by its code. */
  const ways: Record<string, { href: string; text: string }> = {
    invalid_credentials: { href: "/confirm-email/new", text: m.log_in_new_confirmation() },
    login_locked: { href: "/forgot-password", text: m.forgot_password_title() },
  };
  const title = $derived({ title: m.log_in_title(), productName: data.productName });

  // Confirming and the header link lead here without a new page. It is reset before the page
  // changes, so that SvelteKit does not announce the old title.
  onNavigate(({ to }) => {
    if (to?.route.id === "/log-in") tried = false;
  });
  // Without a new page, only an announcement says that the message has appeared. On the first page
  // that loads ("enter"), it is read with the rest of the page.
  afterNavigate(({ type }) => {
    if (type !== "enter" && arrival) live.announcement = arrival.text;
  });
</script>

<svelte:head>
  <title>{failure ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  <PageTitle title={m.log_in_title()} />
  <div class="flex flex-col gap-6">
    <form
      method="POST"
      novalidate
      onsubmit={() => (tried = true)}
      {@attach form.send}
      class="flex flex-col gap-6"
    >
      {#if failure}
        <Message kind="error" text={failure.message} link={ways[failure.code]} />
      {:else if arrival}
        <Message kind={arrival.kind} text={arrival.text} />
      {/if}
      <TextField
        name="email"
        type="email"
        autocomplete="username"
        label={m.form_email()}
        required
        bind:value={form.values.email}
        {...form.controls.email}
      />
      <PasswordField
        name="password"
        autocomplete="current-password"
        showLabel={m.form_show_password()}
        label={m.form_password()}
        required
        bind:value={form.values.password}
        {...form.controls.password}
      />
      <Checkbox
        name="stayLoggedIn"
        bind:checked={form.values.stayLoggedIn}
        {...form.controls.stayLoggedIn}
      >
        {m.log_in_stay()}
      </Checkbox>
      <!-- As wide as its text, and on small screens as the form. -->
      <div class="flex flex-col sm:flex-row">
        <Button type="submit" busy={form.busy} busyLabel={m.log_in_busy()}>
          {m.log_in_submit()}
        </Button>
      </div>
    </form>
    <div class="flex flex-col gap-3">
      <p><Link href="/forgot-password">{m.log_in_forgot()}</Link></p>
      <p class="flex flex-wrap items-center gap-x-2 wrap-anywhere">
        {m.log_in_no_account()}
        <Link href="/sign-up">{m.sign_up_link()}</Link>
      </p>
    </div>
  </div>
</div>
