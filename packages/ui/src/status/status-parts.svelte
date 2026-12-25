<script lang="ts" module>
  import Card from "#lib/card.svelte";
  import StateIndicator, { type PartState } from "./state-indicator.svelte";

  export interface Part {
    name: string;
    state: PartState;
    stateLabel: string;
  }
</script>

<script lang="ts">
  interface Props {
    title: string;
    parts: Part[];
  }

  let { title, parts }: Props = $props();

  const id = $props.id();
</script>

<section aria-labelledby={id}>
  <h2 {id} class="text-xl font-semibold">{title}</h2>
  <div class="mt-3">
    <Card flush>
      <dl class="divide-y text-lg">
        {#each parts as { name, state, stateLabel } (name)}
          <!-- A state that does not fit beside the name moves below it. -->
          <div class="flex flex-wrap justify-between gap-x-4 gap-y-1 p-4">
            <dt class="font-semibold">{name}</dt>
            <dd><StateIndicator {state} label={stateLabel} /></dd>
          </div>
        {/each}
      </dl>
    </Card>
  </div>
</section>
