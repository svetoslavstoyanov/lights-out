<script lang="ts" module>
  import CircleCheck from "@lucide/svelte/icons/circle-check";
  import Flag from "@lucide/svelte/icons/flag";
  import Info from "@lucide/svelte/icons/info";
  import TriangleAlert from "@lucide/svelte/icons/triangle-alert";

  const looks = {
    information: { Icon: Info, colour: "text-primary" },
    success: { Icon: CircleCheck, colour: "text-success" },
    warning: { Icon: Flag, colour: "text-warning" },
    error: { Icon: TriangleAlert, colour: "text-destructive" },
  };
</script>

<script lang="ts">
  import Link from "./link.svelte";

  interface Props {
    kind: keyof typeof looks;
    title?: string;
    text: string;
    /** Where to go next, on a line of its own. */
    link?: { href: string; text: string };
  }

  let { kind, title, text, link }: Props = $props();

  const { Icon, colour } = $derived(looks[kind]);
</script>

<!-- It has no role. The page's one element for announcements says it when needed. -->
<div class={["flex gap-3 rounded-lg border border-current bg-card p-4", colour]}>
  <Icon class="size-6 shrink-0" />
  <div class="min-w-0 wrap-anywhere text-card-foreground">
    {#if title}<p class="font-bold">{title}</p>{/if}
    <p class={title && "mt-1"}>{text}</p>
    {#if link}<p class="mt-1"><Link href={link.href}>{link.text}</Link></p>{/if}
  </div>
</div>
