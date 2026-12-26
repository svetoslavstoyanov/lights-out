<script lang="ts">
  import PageTitle from "@lights-out/ui/page-title";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();
</script>

<svelte:head>
  <title>
    {m.layout_page_title({ title: m.check_email_title(), productName: data.productName })}
  </title>
</svelte:head>

<div class="mx-auto max-w-md">
  <PageTitle title={m.check_email_title()} text={m.sign_up_sent_text()} />
</div>
