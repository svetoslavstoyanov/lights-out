<script lang="ts">
  import LegalPage from "@lights-out/ui/legal-page";
  import { privacySections } from "#lib/legal-sections.ts";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  const title = $derived(
    m.layout_page_title({ title: m.privacy_title(), productName: data.productName }),
  );
  const sections = $derived(
    privacySections.map((section) => ({ title: section.title(data), text: section.text(data) })),
  );
</script>

<svelte:head>
  <title>{title}</title>
</svelte:head>

<LegalPage
  title={m.privacy_title()}
  version={m.legal_version({ version: data.version })}
  notice={m.legal_draft()}
  {sections}
/>
