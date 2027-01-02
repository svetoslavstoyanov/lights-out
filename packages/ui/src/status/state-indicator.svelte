<script lang="ts" module>
  import CircleCheck from "@lucide/svelte/icons/circle-check";
  import CircleQuestionMark from "@lucide/svelte/icons/circle-question-mark";
  import CircleX from "@lucide/svelte/icons/circle-x";

  export type PartState = "working" | "unavailable" | "unknown";

  const looks = {
    working: { Icon: CircleCheck, colour: "text-success" },
    unavailable: { Icon: CircleX, colour: "text-destructive" },
    unknown: { Icon: CircleQuestionMark, colour: "text-muted-foreground" },
  };
</script>

<script lang="ts">
  interface Props {
    state: PartState;
    label: string;
  }

  let { state, label }: Props = $props();

  const { Icon, colour } = $derived(looks[state]);
</script>

<span class={["flex flex-wrap items-center gap-2 font-semibold", colour]}>
  <Icon class="size-5 shrink-0" />
  {label}
</span>
