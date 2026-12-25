<script lang="ts">
  import { refreshAll } from "$app/navigation";
  import Button from "@lights-out/ui/button";
  import { RefreshCw } from "@lights-out/ui/icons";
  import Message from "@lights-out/ui/message";
  import { StatusDetails, StatusParts } from "@lights-out/ui/status";
  import { m } from "#lib/paraglide/messages.js";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  let busy = $state(false);
  /** What screen readers say. Empty until the first refresh. */
  let announcement = $state("");

  const stateLabels = {
    working: m.status_state_working(),
    unavailable: m.status_state_unavailable(),
    unknown: m.status_state_unknown(),
  };
  const messages = {
    working: undefined,
    databaseDown: {
      title: m.status_database_down_title(),
      text: m.status_database_down_text(),
    },
    serviceUnavailable: {
      title: m.status_service_unavailable_title(),
      text: m.status_service_unavailable_text(),
    },
  };
  const message = $derived(messages[data.state]);

  async function refresh() {
    busy = true;
    announcement = m.status_refreshing();
    try {
      await refreshAll();
      // The page has the new result now. It is announced even when nothing changed.
      announcement = message?.title ?? m.status_announce_working();
    } finally {
      busy = false;
    }
  }
</script>

<svelte:head>
  <title>{m.status_page_title({ productName: data.productName })}</title>
</svelte:head>

<main class="mx-auto flex max-w-2xl flex-col gap-6 px-4 py-8 sm:gap-8 sm:py-16">
  <p role="status" class="sr-only">{announcement}</p>
  <div>
    <h1 class="text-3xl font-bold sm:text-4xl">
      {m.status_title({ productName: data.productName })}
    </h1>
    <p class="mt-3 text-muted-foreground sm:text-lg">
      {m.status_intro({ productName: data.productName })}
    </p>
  </div>
  {#if message}
    <Message kind="error" {...message} />
  {/if}
  <StatusParts
    title={m.status_current_state()}
    parts={[
      { name: m.status_api(), state: data.api, stateLabel: stateLabels[data.api] },
      { name: m.status_database(), state: data.database, stateLabel: stateLabels[data.database] },
    ]}
  />
  <div class="flex flex-col gap-6 sm:flex-row sm:items-center sm:justify-between">
    <StatusDetails
      version={{ label: m.status_version(), value: data.version }}
      lastChecked={data.lastChecked && { label: m.status_last_checked(), ...data.lastChecked }}
    />
    <Button {busy} busyLabel={m.status_refreshing()} onclick={refresh}>
      <RefreshCw />
      {m.status_refresh()}
    </Button>
  </div>
</main>
