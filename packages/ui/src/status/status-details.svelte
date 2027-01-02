<script lang="ts">
  interface Detail {
    label: string;
    value: string;
  }

  interface Props {
    version: Detail;
    /** `value` is the time as the visitor reads it, `dateTime` the same time in ISO 8601. */
    lastChecked?: Detail & { dateTime: string };
  }

  let { version, lastChecked }: Props = $props();
</script>

<dl class="flex flex-wrap gap-x-16 gap-y-4">
  <div>
    <dt class="font-heading text-sm font-semibold uppercase text-muted-foreground">
      {version.label}
    </dt>
    <dd class="font-number font-medium">{version.value}</dd>
  </div>
  {#if lastChecked}
    <div>
      <dt class="font-heading text-sm font-semibold uppercase text-muted-foreground">
        {lastChecked.label}
      </dt>
      <dd class="font-number font-medium">
        <time datetime={lastChecked.dateTime}>{lastChecked.value}</time>
      </dd>
    </div>
  {/if}
</dl>
