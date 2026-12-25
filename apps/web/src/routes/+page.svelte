<script lang="ts">
  import Button from "@lights-out/ui/button";
  import { RefreshCw } from "@lights-out/ui/icons";
  import PageTitle from "@lights-out/ui/page-title";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();
</script>

<svelte:head>
  <title>{data.productName}</title>
</svelte:head>

<div class="mx-auto max-w-160">
  <PageTitle title={m.home_title({ productName: data.productName })} />
  <Button onclick={() => location.reload()}>
    <RefreshCw />
  </Button>
</div>
