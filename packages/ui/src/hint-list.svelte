<script lang="ts">
  import Link from "./link.svelte";

  interface Props {
    title: string;
    /** What to try, one thing each, with the page that helps. */
    items: { text: string; link?: { href: string; text: string } }[];
  }

  let { title, items }: Props = $props();
</script>

<div class="flex flex-col gap-3 wrap-anywhere">
  <h2 class="text-2xl font-semibold uppercase">{title}</h2>
  <ul class="flex list-disc flex-col gap-3 pl-4.5 marker:text-primary">
    {#each items as { text, link } (text)}
      <li>
        <p>{text}</p>
        {#if link}<p class="mt-1"><Link href={link.href}>{link.text}</Link></p>{/if}
      </li>
    {/each}
  </ul>
</div>
