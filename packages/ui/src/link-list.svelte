<script lang="ts">
  import ChevronRight from "@lucide/svelte/icons/chevron-right";
  import Card from "./card.svelte";
  import { focusRing } from "./looks.ts";

  interface Props {
    /** Where each row leads, and what it says. */
    links: { href: string; text: string }[];
  }

  let { links }: Props = $props();
</script>

<Card flush>
  <ul class="divide-y">
    {#each links as { href, text } (href)}
      <li>
        <!-- The whole row is the link. The ring of its focus lies inside the card. -->
        <a
          {href}
          class={[
            "flex min-h-14 items-center justify-between gap-3 rounded-sm px-[min(--spacing(5),6.25vw)] py-3 font-bold wrap-anywhere hover:underline active:underline",
            focusRing,
            "focus-visible:-outline-offset-2",
          ]}
        >
          <span class="min-w-0">{text}</span>
          <ChevronRight class="size-5 shrink-0 text-link" aria-hidden="true" />
        </a>
      </li>
    {/each}
  </ul>
</Card>
