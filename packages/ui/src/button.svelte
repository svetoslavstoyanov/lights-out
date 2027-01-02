<script lang="ts">
  import LoaderCircle from "@lucide/svelte/icons/loader-circle";
  import type { Snippet } from "svelte";
  import { unlessBusy } from "./form.ts";
  import { buttonContent, buttonLooks, buttonShape, buttonSizes } from "./looks.ts";

  type Props = {
    /** The text, with an icon before it if needed. */
    children: Snippet;
    look?: keyof typeof buttonLooks;
    disabled?: boolean;
    /** `submit` sends the form around it, also without JavaScript. */
    type?: "button" | "submit";
    onclick?: () => void;
    /** The element, for example to move the focus to it. */
    ref?: HTMLButtonElement;
  } & ({ busy: boolean; busyLabel: string } | { busy?: never; busyLabel?: never });

  let {
    children,
    look = "main",
    type = "button",
    disabled = false,
    busy: working = false,
    busyLabel,
    onclick,
    ref = $bindable(),
  }: Props = $props();

  const busy = $derived(working && !disabled);
</script>

<!--
  A busy button is not `disabled`, because that would take the keyboard focus away.
  Both texts share one place, so the button is always as wide as the longer one. The unseen one has
  `aria-hidden` as well, so that it is not part of the button's name before the styles have loaded.
-->
<button
  bind:this={ref}
  {type}
  {disabled}
  aria-disabled={busy || undefined}
  onclick={(event) => unlessBusy(busy, event, onclick)}
  class={[
    buttonShape,
    buttonSizes.normal,
    disabled
      ? "text-muted-foreground before:border-dashed before:border-input-strong before:bg-muted"
      : busy
        ? "text-secondary-foreground before:border-transparent before:bg-secondary"
        : buttonLooks[look],
  ]}
>
  <span aria-hidden={busy || undefined} class={[buttonContent, busy && "invisible"]}>
    {@render children()}
  </span>
  {#if busyLabel !== undefined}
    <span aria-hidden={!busy || undefined} class={[buttonContent, !busy && "invisible"]}>
      <LoaderCircle class={busy ? "motion-safe:animate-spin" : undefined} />
      {busyLabel}
    </span>
  {/if}
</button>
