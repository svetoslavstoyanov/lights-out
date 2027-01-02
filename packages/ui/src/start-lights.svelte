<script lang="ts" module>
  // The start lights of the product: five columns of two lamps, all on. They are decoration only and
  // never move. The browser icon in apps/web/static/favicon.svg is another mark.

  /** `small` is for the header. `large` is for the part beside the form on a wide screen. */
  const looks = {
    small: {
      row: "gap-1",
      column: "h-5.5 w-3 gap-0.5 rounded-sm",
      lamp: "size-2",
    },
    large: {
      row: "gap-4",
      column: "h-22 w-12 gap-2.5 rounded-xl",
      lamp: "size-7 ring-4 ring-start-light/10",
    },
  };
</script>

<script lang="ts">
  interface Props {
    size?: keyof typeof looks;
  }

  let { size = "small" }: Props = $props();

  const look = $derived(looks[size]);
</script>

<!-- The borders are transparent, and seen only when the visitor's own colours replace the rest. -->
<span aria-hidden="true" class={["inline-flex shrink-0", look.row]}>
  {#each { length: 5 }}
    <span
      class={[
        "flex flex-col items-center justify-center border border-transparent bg-background",
        look.column,
      ]}
    >
      {#each { length: 2 }}
        <span class={["rounded-full border border-transparent bg-start-light", look.lamp]}></span>
      {/each}
    </span>
  {/each}
</span>
