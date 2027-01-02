<script lang="ts">
  import Button from "@lights-out/ui/button";
  import { RefreshCw } from "@lights-out/ui/icons";
  import Message from "@lights-out/ui/message";
  import PageTitle from "@lights-out/ui/page-title";
  import { StatusDetails, StatusParts } from "@lights-out/ui/status";
  import { m } from "#lib/paraglide/messages.js";
  import { live, refreshPage } from "#lib/refresh.svelte.ts";
  import type { PageProps } from "./$types";

  let { data }: PageProps = $props();

  const busy = $derived(live.refreshing);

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
    if ((await refreshPage(m.status_refreshing())) !== "shown") return;
    // The page has the new result now. It is announced even when nothing changed.
    live.announcement = message?.title ?? m.status_announce_working();
  }
</script>

<svelte:head>
  <title>{m.status_page_title({ productName: data.productName })}</title>
</svelte:head>

<div class="mx-auto flex max-w-160 flex-col gap-6 sm:gap-8">
  <PageTitle
    title={m.status_title({ productName: data.productName })}
    text={m.status_intro({ productName: data.productName })}
  />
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
  <div class="flex flex-col gap-6">
    <StatusDetails
      version={{ label: m.status_version(), value: data.version }}
      lastChecked={data.lastChecked && { label: m.status_last_checked(), ...data.lastChecked }}
    />
    <!-- As wide as its text, and on small screens as the column. -->
    <div class="flex flex-col sm:flex-row">
      <Button {busy} busyLabel={m.status_refreshing()} onclick={refresh}>
        <RefreshCw />
        {m.status_refresh()}
      </Button>
    </div>
  </div>
</div>
