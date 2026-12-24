<script lang="ts">
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();
</script>

<main>
  <h1>{m.home_title({ productName: data.productName })}</h1>
</main>
