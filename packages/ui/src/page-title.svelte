<script lang="ts">
  interface Props {
    title: string;
    /** What the page is about, in a sentence or two. */
    text?: string;
  }

  let { title, text }: Props = $props();
</script>

<!--
  The heading can take the focus when a page appears without a navigation.

  The stripe lies behind the lower part of the text. It is placed on the box of the text, which runs
  from the start of the first line to the end of the last one: under the whole of a title on one
  line, and under the last words of a wrapped one. It has no border, so it is gone when the
  visitor's own colours replace ours.
-->
<div class="wrap-anywhere">
  <h1
    tabindex="-1"
    class="isolate w-fit max-w-full text-3xl font-extrabold uppercase italic sm:text-4xl"
  >
    <span
      class="relative before:absolute before:-right-1 before:bottom-1 before:-left-2.5 before:-z-10 before:h-3 before:-skew-x-20 before:bg-primary/90 sm:before:h-4"
    >
      {title}
    </span>
  </h1>
  {#if text}<p class="mt-4 text-muted-foreground sm:text-lg">{text}</p>{/if}
</div>
