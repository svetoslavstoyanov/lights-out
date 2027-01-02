<script lang="ts">
  interface Props {
    title: string;
    /** What the page is about, in a sentence or two. */
    text?: string;
  }

  let { title, text }: Props = $props();
</script>

<!-- The heading can take the focus when a page appears without a navigation. The stripe behind
     its lower part is as wide as the heading, which is only as wide as its text. -->
<div class="wrap-anywhere">
  <h1
    tabindex="-1"
    class="relative isolate w-fit max-w-full text-3xl font-extrabold uppercase italic before:absolute before:-right-1 before:bottom-1 before:-left-2.5 before:-z-10 before:h-3 before:-skew-x-20 before:border before:border-transparent before:bg-primary/90 sm:text-4xl sm:before:h-4"
  >
    {title}
  </h1>
  {#if text}<p class="mt-4 text-muted-foreground sm:text-lg">{text}</p>{/if}
</div>
