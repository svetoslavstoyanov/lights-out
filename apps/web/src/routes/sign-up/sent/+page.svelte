<script lang="ts">
  import HintList from "@lights-out/ui/hint-list";
  import PageTitle from "@lights-out/ui/page-title";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  const title = $derived(
    m.layout_page_title({ title: m.check_email_title(), productName: data.productName }),
  );

  const hints = [
    { text: m.no_email_spam() },
    { text: m.no_email_wrong_address(), link: { href: "/sign-up", text: m.sign_up_again() } },
    {
      text: m.no_email_ask_new(),
      link: { href: "/confirm-email/new", text: m.confirm_email_ask_new() },
    },
    { text: m.no_email_limit() },
  ];
</script>

<svelte:head>
  <title>{title}</title>
</svelte:head>

<div class="mx-auto flex max-w-105 flex-col gap-6 sm:gap-8">
  <PageTitle title={m.check_email_title()} />
  <div class="flex flex-col gap-6 wrap-anywhere">
    <p>{m.sign_up_sent_text()}</p>
    <p>{m.sign_up_sent_password()}</p>
    <HintList title={m.no_email_title()} items={hints} />
  </div>
</div>
