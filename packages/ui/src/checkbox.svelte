<script lang="ts" module>
  const looks = {
    normal: "border-2 border-input-strong bg-field checked:bg-primary",
    error: "border-2 border-destructive bg-field checked:bg-primary",
    busy: "border-2 border-dashed border-input-strong bg-field-disabled",
  };
</script>

<script lang="ts">
  import Check from "@lucide/svelte/icons/check";
  import type { Snippet } from "svelte";
  import type { HTMLInputAttributes } from "svelte/elements";
  import FieldError from "./field-error.svelte";
  import { unlessBusy } from "./form.ts";
  import { focusRing } from "./looks.ts";

  interface Props extends Pick<HTMLInputAttributes, "onchange" | "onblur"> {
    name: string;
    /** The label, which may contain links with the look `inline`. */
    children: Snippet;
    hint?: string;
    errors?: string[];
    required?: boolean;
    /** While the form is sent. The checkbox keeps its focus and its state is sent. */
    busy?: boolean;
    checked?: boolean;
    /** The checkbox, for example to move the focus to it. */
    ref?: HTMLInputElement;
  }

  let {
    name,
    children,
    hint,
    errors = [],
    required = false,
    busy = false,
    checked = $bindable(false),
    ref = $bindable(),
    onchange,
    onblur,
  }: Props = $props();

  const id = $props.id();
  const wrong = $derived(errors.length > 0);
  const descriptions = $derived([hint && `${id}-hint`, wrong && `${id}-errors`].filter(Boolean));
</script>

<div class="flex flex-col gap-2">
  <div class="flex items-start">
    <!-- The icon inherits its colour, because only then does the browser replace a colour that would
      be invisible with the visitor's own colours. -->
    <span
      class={[
        "grid shrink-0 place-items-center",
        busy ? "text-muted-foreground" : "text-primary-foreground",
      ]}
    >
      <input
        bind:this={ref}
        bind:checked
        type="checkbox"
        {id}
        {name}
        {required}
        aria-invalid={wrong}
        aria-describedby={descriptions.join(" ") || undefined}
        aria-disabled={busy || undefined}
        onclick={(event) => unlessBusy(busy, event)}
        {onchange}
        {onblur}
        class={[
          "peer col-start-1 row-start-1 size-6 appearance-none rounded-sm",
          looks[busy ? "busy" : wrong ? "error" : "normal"],
          focusRing,
        ]}
      />
      <Check
        class="pointer-events-none invisible col-start-1 row-start-1 size-5 peer-checked:visible"
      />
    </span>
    <!-- It reaches over the space above and below, so that 44 px can be hit. -->
    <label
      for={id}
      class={["-my-2.5 min-w-0 py-2.5 pl-3 wrap-anywhere", busy && "text-muted-foreground"]}
    >
      {@render children()}
    </label>
  </div>
  {#if hint || wrong}
    <div class="flex flex-col gap-2 pl-9">
      {#if hint}
        <p id="{id}-hint" class="text-sm wrap-anywhere text-muted-foreground">{hint}</p>
      {/if}
      <FieldError id="{id}-errors" {errors} />
    </div>
  {/if}
</div>
