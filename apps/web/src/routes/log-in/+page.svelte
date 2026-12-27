<script lang="ts">
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import { afterNavigate } from "$app/navigation";
  import { m } from "#lib/paraglide/messages.js";
  import { live } from "#lib/refresh.svelte.ts";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  const title = $derived(
    m.layout_page_title({ title: m.log_in_title(), productName: data.productName }),
  );

  // Confirming leads here without a new page, so the message has to be announced. The layout has
  // emptied the announcement just before.
  afterNavigate(() => {
    if (data.confirmed) live.announcement = m.log_in_confirmed();
  });
</script>

<svelte:head>
  <title>{title}</title>
</svelte:head>

<div class="mx-auto flex max-w-md flex-col gap-6 sm:gap-8">
  <PageTitle title={m.log_in_title()} />
  {#if data.confirmed}<Message kind="success" text={m.log_in_confirmed()} />{/if}
</div>
