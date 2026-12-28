<script lang="ts">
  import Link from "@lights-out/ui/link";
  import PageTitle from "@lights-out/ui/page-title";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  const title = $derived(
    m.layout_page_title({ title: m.account_deleted_title(), productName: data.productName }),
  );
</script>

<svelte:head>
  <title>{title}</title>
</svelte:head>

<!-- Only what the page must say. The design comes with T016 of specs/003. -->
<div class="mx-auto flex max-w-md flex-col gap-6">
  <PageTitle title={m.account_deleted_title()} text={m.account_deleted_text()} />
  <div class="flex flex-col sm:flex-row">
    <Link href="/" look="second">{m.error_page_home()}</Link>
  </div>
</div>
