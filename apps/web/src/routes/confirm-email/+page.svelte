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
  import { confirmEmailRules } from "./rules.ts";

  let { data, form: answer }: PageProps = $props();

  const form = createActionForm({
    rules: confirmEmailRules,
    values: { password: "" },
    // Only the answer that the page opens with. Later ones come through the form.
    answer: untrack(() => (answer?.code ? answer : null)),
    busyText: m.confirm_email_busy(),
  });

  const askNew = { href: "/confirm-email/new", text: m.confirm_email_ask_new() };
  const signUpAgain = { href: "/sign-up", text: m.sign_up_again() };
  const reasons = {
    used: {
      text: m.confirm_email_link_used(),
      links: [{ href: "/log-in", text: m.log_in_link() }, askNew],
    },
    replaced: { text: m.error_link_replaced(), links: [askNew] },
    expired: { text: m.error_link_expired(), links: [askNew] },
    unknown: { text: m.confirm_email_link_unknown(), links: [askNew, signUpAgain] },
  };

  // A link can also stop working while the page is open. Then only the answer knows it.
  const link = $derived(answer?.link ?? data.link);
  /** Why the link does not work, or nothing when it does. */
  const reason = $derived(link === "valid" ? undefined : reasons[link]);

  const needsSignUp = $derived(
    form.failure?.code === "wrong_password" || form.failure?.code === "login_locked",
  );
  const isFailedTry = $derived(!reason && !!form.failure);
  const title = $derived({
    title: reason ? m.confirm_email_failed_title() : m.confirm_email_title(),
    productName: data.productName,
  });
</script>

<svelte:head>
  <title>{isFailedTry ? m.layout_page_title_error(title) : m.layout_page_title(title)}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  {#if reason}
    <PageTitle title={m.confirm_email_failed_title()} text={reason.text} />
    <div class="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
      {#each reason.links as { href, text }, index (href)}
        <Link {href} look={index === 0 ? "main" : "second"}>{text}</Link>
      {/each}
    </div>
  {:else}
    <PageTitle title={m.confirm_email_title()} text={m.confirm_email_text()} />
    <form method="POST" novalidate {@attach form.send} class="flex flex-col gap-6">
      {#if form.failure}
        <Message
          kind="error"
          text={form.failure.message}
          link={needsSignUp ? signUpAgain : undefined}
        />
      {/if}
      <PasswordField
        name="password"
        autocomplete="current-password"
        showLabel={m.form_show_password()}
        label={m.form_password()}
        required
        bind:value={form.values.password}
        {...form.controls.password}
      />
      <!-- As wide as its text, and on small screens as the form. -->
      <div class="flex flex-col sm:flex-row">
        <Button type="submit" busy={form.busy} busyLabel={m.confirm_email_busy()}>
          {m.confirm_email_submit()}
        </Button>
      </div>
    </form>
  {/if}
</div>
