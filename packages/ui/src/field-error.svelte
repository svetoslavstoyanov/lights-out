<script lang="ts">
  import KindIcon from "./kind-icon.svelte";

  interface Props {
    /** The control names it in `aria-describedby`. */
    id: string;
    errors: string[];
  }

  let { id, errors }: Props = $props();
</script>

{#if errors.length > 0}
  <div {id} class="flex flex-col gap-1 font-bold text-destructive">
    {#each errors as error (error)}
      <p class="flex gap-2">
        <KindIcon kind="error" class="mt-0.5" />
        <span class="min-w-0 wrap-anywhere underline underline-offset-2">{error}</span>
      </p>
    {/each}
  </div>
{/if}
