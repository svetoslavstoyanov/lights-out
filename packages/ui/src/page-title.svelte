<script lang="ts">
  interface Props {
    title: string;
    /** What the page is about, in a sentence or two. */
    text?: string;
  }

  let { title, text }: Props = $props();
</script>

<!-- The heading can take the focus when a page appears without a navigation. -->
<div class="wrap-anywhere">
  <h1 tabindex="-1" class="text-3xl font-bold sm:text-4xl">{title}</h1>
  {#if text}<p class="mt-3 text-muted-foreground sm:text-lg">{text}</p>{/if}
</div>
