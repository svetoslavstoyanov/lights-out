<script lang="ts" module>
  export type PartState = "working" | "unavailable" | "unknown";

  // Each state has its own sign, so that the colour is not the only difference.
  const looks = {
    working: { kind: "success", colour: "text-success" },
    unavailable: { kind: "unavailable", colour: "text-destructive" },
    unknown: { kind: "unknown", colour: "text-muted-foreground" },
  } as const;
</script>

<script lang="ts">
  import KindIcon from "#lib/kind-icon.svelte";

  interface Props {
    state: PartState;
    label: string;
  }

  let { state, label }: Props = $props();

  const { kind, colour } = $derived(looks[state]);
</script>

<span class={["flex flex-wrap items-center gap-2 font-bold", colour]}>
  <KindIcon {kind} />
  {label}
</span>
