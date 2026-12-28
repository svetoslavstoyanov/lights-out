<script lang="ts">
  import type { HTMLInputAttributes } from "svelte/elements";
  import Field, { type FieldProps } from "./field.svelte";

  interface Props
    extends FieldProps, Pick<HTMLInputAttributes, "autocomplete" | "oninput" | "onblur"> {
    name: string;
    type?: "text" | "email";
    value?: string;
    /** The input, for example to move the focus to it. */
    ref?: HTMLInputElement;
  }

  let {
    name,
    type = "text",
    autocomplete,
    value = $bindable(""),
    ref = $bindable(),
    oninput,
    onblur,
    ...field
  }: Props = $props();
</script>

<Field {...field}>
  {#snippet children(attributes)}
    <input
      {...attributes}
      bind:this={ref}
      bind:value
      {name}
      {type}
      {autocomplete}
      {oninput}
      {onblur}
    />
  {/snippet}
</Field>
