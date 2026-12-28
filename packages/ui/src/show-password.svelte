<script lang="ts">
  import Eye from "@lucide/svelte/icons/eye";
  import EyeOff from "@lucide/svelte/icons/eye-off";

  interface Props {
    /** Always the same, because `aria-pressed` tells the state. */
    label: string;
    shown: boolean;
  }

  let { label, shown = $bindable() }: Props = $props();
</script>

<!-- It lies over the border of the field, to be 44 px in both directions. -->
<button
  type="button"
  aria-pressed={shown}
  onclick={() => (shown = !shown)}
  class="-m-0.5 grid min-h-11 w-11 shrink-0 place-items-center rounded-lg text-foreground -outline-offset-4 focus-visible:outline-2 focus-visible:outline-ring"
>
  <span class="sr-only">{label}</span>
  {#if shown}<EyeOff class="size-5" />{:else}<Eye class="size-5" />{/if}
</button>
