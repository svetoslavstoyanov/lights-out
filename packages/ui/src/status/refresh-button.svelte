<script lang="ts">
  import LoaderCircle from "@lucide/svelte/icons/loader-circle";
  import RefreshCw from "@lucide/svelte/icons/refresh-cw";

  interface Props {
    label: string;
    busyLabel: string;
    busy: boolean;
    onrefresh: () => void;
  }

  let { label, busyLabel, busy, onrefresh }: Props = $props();

  const content = "col-start-1 row-start-1 inline-flex items-center justify-center gap-2";
</script>

<!--
  A busy button is not `disabled`, because that would take the keyboard focus away.
  Both labels share one place, so the button is always as wide as the longer one.
-->
<button
  type="button"
  aria-disabled={busy || undefined}
  onclick={() => {
    if (!busy) onrefresh();
  }}
  class={[
    "inline-grid min-h-11 w-full items-center rounded-lg border border-transparent px-4 py-2 font-semibold sm:w-auto",
    "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring",
    busy
      ? "bg-secondary text-secondary-foreground"
      : "bg-primary text-primary-foreground hover:bg-primary/85",
  ]}
>
  <span class={[content, busy && "invisible"]}>
    <RefreshCw class="size-5 shrink-0" />
    {label}
  </span>
  <span class={[content, !busy && "invisible"]}>
    <LoaderCircle class={["size-5 shrink-0", busy && "motion-safe:animate-spin"]} />
    {busyLabel}
  </span>
</button>
