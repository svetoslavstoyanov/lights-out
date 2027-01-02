<script lang="ts">
  import type { Snippet } from "svelte";

  interface Props {
    children: Snippet;
    /** Without space inside, for rows that bring their own and have lines from edge to edge. */
    flush?: boolean;
  }

  let { children, flush = false }: Props = $props();
</script>

<!-- On a very narrow screen there is less space inside, so that large text does not break words. -->
<div
  class={[
    "rounded-sm border bg-card text-card-foreground",
    !flush && "p-[min(--spacing(5),6.25vw)]",
  ]}
>
  {@render children()}
</div>
