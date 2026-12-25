<script lang="ts">
  import "@lights-out/ui/styles.css";
  import { afterNavigate } from "$app/navigation";
  import { live } from "#lib/refresh.svelte.ts";
  import type { LayoutProps } from "./$types";

  let { children }: LayoutProps = $props();

  // What was said about the page before does not belong to this one.
  afterNavigate(() => {
    live.announcement = "";
  });
</script>

{@render children()}
