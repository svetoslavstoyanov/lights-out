<script lang="ts">
  import { flushSync, onMount } from "svelte";
  import type { HTMLInputAttributes } from "svelte/elements";
  import Field, { type FieldProps } from "./field.svelte";
  import { beforeSend } from "./form.ts";
  import ShowPassword from "./show-password.svelte";

  interface Props extends FieldProps, Pick<HTMLInputAttributes, "oninput" | "onblur"> {
    name: string;
    /** Tells a password manager whether to fill in a password or to suggest one. */
    autocomplete: "current-password" | "new-password";
    /** The name of the button that shows and hides the password. */
    showLabel: string;
    /** A first value would be readable in the page, so a form that failed must not pass it back. */
    value?: string;
    /** The input, for example to move the focus to it. */
    ref?: HTMLInputElement;
  }

  let {
    name,
    autocomplete,
    showLabel,
    value = $bindable(""),
    ref = $bindable(),
    oninput,
    onblur,
    ...field
  }: Props = $props();

  // The button needs JavaScript, so it appears only when that runs.
  let ready = $state(false);
  let shown = $state(false);
  onMount(() => {
    ready = true;
  });

  // Otherwise, the browser could keep the password like any other text that was sent.
  $effect(() => {
    const form = ref?.form;
    if (form) return beforeSend(form, () => flushSync(() => (shown = false)));
  });
</script>

<Field {...field}>
  {#snippet children(attributes)}
    <!-- Edge has a button of its own, which is needed only while ours is missing. -->
    <input
      {...attributes}
      bind:this={ref}
      bind:value
      {name}
      type={shown ? "text" : "password"}
      {autocomplete}
      {oninput}
      {onblur}
      class={[attributes.class, ready && "[&::-ms-reveal]:hidden"]}
    />
    {#if ready}<ShowPassword label={showLabel} bind:shown />{/if}
  {/snippet}
</Field>
