<script lang="ts">
  import type { Snippet } from "svelte";

  interface Props {
    children: Snippet;
    /** Without space inside, for rows that bring their own and have lines from edge to edge. */
    flush?: boolean;
  }

  let { children, flush = false }: Props = $props();
</script>

<div class={["rounded-lg border bg-card text-card-foreground", !flush && "p-4"]}>
  {@render children()}
</div>
