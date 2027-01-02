<script lang="ts" module>
  // A filled circle with the sign cut out of it. The sign is a hole and not a second colour, so it
  // stays visible when the visitor's own colours replace ours.
  const circle = "M10 0a10 10 0 1 0 0 20a10 10 0 1 0 0-20z";
  const dot = (y: number) => `M10 ${y}a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z`;

  const signs = {
    information: `${dot(4)}M8.75 8.5h2.5v7h-2.5z`,
    success: "M4.5 10.5l1.75-1.75 2.5 2.5 5-5 1.75 1.75-6.75 6.75z",
    warning: "M6 4.5h9l-2 3.25 2 3.25h-7v5h-2z",
    error: `M8.75 4.5h2.5v7h-2.5z${dot(12.75)}`,
    // For the states of the status page: a cross and a minus.
    unavailable:
      "M7.25 5.5L10 8.25l2.75-2.75 1.75 1.75L11.75 10l2.75 2.75-1.75 1.75L10 11.75 7.25 14.5 5.5 12.75 8.25 10 5.5 7.25z",
    unknown: "M5 8.75h10v2.5H5z",
  };
</script>

<script lang="ts">
  interface Props {
    kind: keyof typeof signs;
    /** The colour of the circle, and where it stands. */
    class?: string;
  }

  let { kind, class: extra }: Props = $props();
</script>

<!-- An icon keeps a colour of its own when the visitor's colours replace ours, so it gives it up. -->
<svg
  viewBox="0 0 20 20"
  aria-hidden="true"
  data-kind={kind}
  class={["size-5 shrink-0 fill-current forced-colors:text-current", extra]}
>
  <path fill-rule="evenodd" d="{circle}{signs[kind]}" />
</svg>
