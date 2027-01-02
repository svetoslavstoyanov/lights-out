<script lang="ts" module>
  const looks = {
    information: { icon: "text-muted-foreground", box: "border-l-muted-foreground bg-card" },
    success: { icon: "text-success", box: "border-l-success bg-success-surface" },
    warning: { icon: "text-warning", box: "border-l-warning bg-warning-surface" },
    error: { icon: "text-destructive", box: "border-l-destructive bg-destructive-surface" },
  };
</script>

<script lang="ts">
  import KindIcon from "./kind-icon.svelte";
  import Link from "./link.svelte";

  interface Props {
    kind: keyof typeof looks;
    title?: string;
    text: string;
    /** Where to go next, on a line of its own. */
    link?: { href: string; text: string };
  }

  let { kind, title, text, link }: Props = $props();

  const look = $derived(looks[kind]);
  // Only the first line of an error, so that the explanation below a title stays easy to read.
  const first = $derived(
    kind === "error" ? "font-bold text-destructive underline underline-offset-2" : "",
  );
</script>

<!-- It has no role. The page's one element for announcements says it when needed. -->
<div class={["flex gap-3 rounded-sm border border-l-4 border-transparent p-4 sm:p-5", look.box]}>
  <KindIcon {kind} class={["mt-0.5", look.icon].join(" ")} />
  <div class="min-w-0 wrap-anywhere text-foreground [&_a]:text-foreground [&_a]:underline">
    {#if title}<p class={["font-bold", first]}>{title}</p>{/if}
    <p class={title ? "mt-1" : first}>{text}</p>
    {#if link}<p class="mt-2"><Link href={link.href}>{link.text}</Link></p>{/if}
  </div>
</div>
