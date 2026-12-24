<script lang="ts">
  import TriangleAlert from "@lucide/svelte/icons/triangle-alert";

  interface Props {
    title: string;
    text: string;
  }

  let { title, text }: Props = $props();
</script>

<div class="flex gap-3 rounded-lg border border-current bg-card p-4 text-destructive">
  <TriangleAlert class="size-6 shrink-0" />
  <div class="text-card-foreground">
    <p class="font-bold">{title}</p>
    <p class="mt-1">{text}</p>
  </div>
</div>
