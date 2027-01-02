<script lang="ts">
  import type { Snippet } from "svelte";
  import StartLights from "./start-lights.svelte";

  interface Props {
    /** From `lg`, the start lights, name and tagline beside the content. Below, only the content. */
    split: boolean;
    productName: string;
    tagline: string;
    /** The page's main part. It stays the same element when `split` changes. */
    children: Snippet;
  }

  let { split, productName, tagline, children }: Props = $props();
</script>

<div class={["flex grow flex-col", split && "lg:grid lg:grid-cols-2"]}>
  {#if split}
    <!-- Decoration for the eye: screen readers get the name and the tagline from the header. -->
    <div
      aria-hidden="true"
      class="relative isolate hidden min-w-0 flex-col items-start gap-10 pt-40 pr-24 pb-16 pl-16 wrap-anywhere lg:flex"
    >
      <!-- Stretched to the height of the page, so the slant never reaches the content beside it. -->
      <svg
        viewBox="0 0 100 100"
        preserveAspectRatio="none"
        class="absolute inset-0 -z-10 size-full"
      >
        <polygon points="0,0 96,0 80,100 0,100" class="fill-card forced-colors:hidden" />
        <polygon points="96,0 100,0 84,100 80,100" class="fill-primary" />
      </svg>
      <StartLights size="large" />
      <div class="max-w-full">
        <p class="font-heading text-5xl font-extrabold uppercase italic">{productName}</p>
        <p class="mt-2 text-2xl text-muted-foreground">{tagline}</p>
      </div>
    </div>
  {/if}
  {@render children()}
</div>
