<script lang="ts">
  import Link from "./link.svelte";

  interface Props {
    /** Unknown until the server has answered: then there is neither link. */
    loggedIn: boolean | null;
    accountLabel: string;
    logInLabel: string;
  }

  let { loggedIn, accountLabel, logInLabel }: Props = $props();

  const link = $derived(
    loggedIn ? { href: "/account", label: accountLabel } : { href: "/log-in", label: logInLabel },
  );
</script>

<!-- Both labels, unseen, share one place with the link, so that the header keeps room for the longer
     one from the start. They are drawn by the styles, so they are no text of the page. -->
<span class="grid justify-items-end font-heading text-lg font-semibold uppercase">
  {#each [accountLabel, logInLabel] as label (label)}
    <span
      aria-hidden="true"
      data-label={label}
      class="invisible col-start-1 row-start-1 py-1 before:content-[attr(data-label)]"
    ></span>
  {/each}
  {#if loggedIn !== null}
    <span class="col-start-1 row-start-1 flex">
      <Link href={link.href} look="quiet">{link.label}</Link>
    </span>
  {/if}
</span>
