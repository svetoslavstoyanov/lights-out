<script lang="ts" module>
  /** What the text field and the password field have in common. */
  export interface FieldProps {
    label: string;
    /** Shown above the input, for example which characters are allowed. */
    hint?: string;
    errors?: string[];
    required?: boolean;
    /** While the form is sent. The input keeps its focus and its value is sent. */
    busy?: boolean;
  }

  // The border has room for its wider look, so that an error does not move the text.
  const looks = {
    normal: "border border-input bg-field p-px",
    error: "border-2 border-destructive bg-field",
    busy: "border border-dashed border-input bg-field-disabled p-px text-muted-foreground",
  };
</script>

<script lang="ts">
  import type { Snippet } from "svelte";
  import type { HTMLInputAttributes } from "svelte/elements";
  import FieldError from "./field-error.svelte";

  interface Props extends FieldProps {
    /** The input, which takes these attributes, and what stands beside it in the same border. */
    children: Snippet<[HTMLInputAttributes]>;
  }

  let { label, hint, errors = [], required = false, busy = false, children }: Props = $props();

  const id = $props.id();
  const wrong = $derived(errors.length > 0);
  const descriptions = $derived([hint && `${id}-hint`, wrong && `${id}-errors`].filter(Boolean));

  const attributes: HTMLInputAttributes = $derived({
    id,
    required,
    readonly: busy,
    "aria-invalid": wrong,
    "aria-describedby": descriptions.join(" ") || undefined,
    autocapitalize: "none",
    spellcheck: false,
    // The border around it shows the focus.
    class: "min-h-11 min-w-0 grow rounded-sm bg-transparent px-3 py-1.5 outline-none",
  });
</script>

<div class="flex flex-col gap-2">
  <div class="flex flex-col gap-1 wrap-anywhere">
    <label for={id} class="font-heading text-sm font-semibold uppercase text-muted-foreground">
      {label}
    </label>
    {#if hint}<p id="{id}-hint" class="text-sm text-muted-foreground">{hint}</p>{/if}
  </div>
  <div
    class={[
      "flex min-h-12 rounded-sm outline-offset-2 outline-ring has-[input:focus-visible]:outline-2",
      looks[busy ? "busy" : wrong ? "error" : "normal"],
    ]}
  >
    {@render children(attributes)}
  </div>
  <FieldError id="{id}-errors" {errors} />
</div>
