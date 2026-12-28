<script lang="ts">
  import TriangleAlert from "@lucide/svelte/icons/triangle-alert";

  interface Props {
    /** The control names it in `aria-describedby`. */
    id: string;
    errors: string[];
  }

  let { id, errors }: Props = $props();
</script>

{#if errors.length > 0}
  <div {id} class="flex flex-col gap-1 text-sm font-medium text-destructive">
    {#each errors as error (error)}
      <p class="flex gap-2">
        <TriangleAlert class="size-5 shrink-0" />
        <span class="min-w-0 wrap-anywhere">{error}</span>
      </p>
    {/each}
  </div>
{/if}
