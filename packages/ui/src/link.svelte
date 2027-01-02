<script lang="ts" module>
  import { buttonContent, buttonLooks, buttonShape, buttonSizes, focusRing } from "./looks.ts";

  // At least 24 px high, also with small text, so that it is easy to hit.
  const text = "rounded-sm decoration-1 underline-offset-2 hover:decoration-2 active:decoration-2";

  const looks = {
    text: `inline-block max-w-full leading-6 wrap-anywhere font-bold text-link hover:underline active:underline active:text-foreground ${text}`,
    inline: `wrap-anywhere text-link underline active:text-foreground ${text}`,
    quiet: `inline-flex min-h-6 items-center gap-2 py-1 hover:underline active:underline ${text}`,
  };
</script>

<script lang="ts">
  import type { Snippet } from "svelte";

  interface Props {
    href: string;
    children: Snippet;
    /**
     * `text` is for a link that stands alone: bold, and underlined only on hover. `inline` is for
     * a link inside a sentence, which is always underlined and wraps with the words around it.
     * `quiet` has the colour around it and is underlined only on hover, for the product name.
     * `main` and `second` look like the buttons. A link deletes nothing, so it
     * does not have that look.
     */
    look?: keyof typeof looks | Exclude<keyof typeof buttonLooks, "destructive">;
    /** For a link in a form, so that what was typed is not lost. Say it in the text around it. */
    newTab?: boolean;
    /** A lower button, for the skip link. Only with the look of a button. */
    small?: boolean;
  }

  let { href, children, look = "text", newTab = false, small = false }: Props = $props();

  const target = $derived(newTab ? "_blank" : undefined);
</script>

{#if look === "main" || look === "second"}
  <a
    {href}
    {target}
    class={[buttonShape, buttonSizes[small ? "small" : "normal"], buttonLooks[look]]}
  >
    <span class={buttonContent}>{@render children()}</span>
  </a>
{:else}
  <a {href} {target} class={[looks[look], focusRing]}>{@render children()}</a>
{/if}
