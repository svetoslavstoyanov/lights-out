<script lang="ts">
  import Button from "@lights-out/ui/button";
  import { MapPinOff, RefreshCw, WifiOff, Wrench } from "@lights-out/ui/icons";
  import Link from "@lights-out/ui/link";
  import PageTitle from "@lights-out/ui/page-title";
  import { onMount, tick } from "svelte";
  import { page } from "$app/state";
  import { m } from "#lib/paraglide/messages.js";
  import { live, refreshPage } from "#lib/refresh.svelte.ts";

  let { error }: { error: App.Error } = $props();

  const texts = {
    unknownPage: { title: m.error_page_not_found_title(), text: m.error_not_found() },
    lostConnection: {
      title: m.error_page_connection_title(),
      text: m.error_page_connection_text(),
    },
    unexpected: { title: m.error_page_unexpected_title(), text: m.error_internal_error() },
  };
  // Never `error.message`: it may come from SvelteKit or a proxy, and is not translated.
  const kind = $derived.by(() => {
    if (error.status === 404) return "unknownPage";
    return error.code === "service_unavailable" ? "lostConnection" : "unexpected";
  });
  const { title, text } = $derived(texts[kind]);
  const icons = { unknownPage: MapPinOff, lostConnection: WifiOff, unexpected: Wrench };
  const Icon = $derived(icons[kind]);

  let retryButton = $state<HTMLButtonElement>();

  const focusHeading = () => document.querySelector("h1")?.focus();

  /** For an error that replaced a page without a navigation. The unknown page has no button. */
  function announceError() {
    live.announcement = m.error_page_announcement({ title, text });
    if (retryButton) retryButton.focus();
    else focusHeading();
  }

  onMount(() => {
    // Otherwise, it is the first page that loads, or SvelteKit handles the focus.
    if (live.refreshing) announceError();
  });

  async function retry() {
    const result = await refreshPage(m.error_page_retrying());
    if (result === "left") return;
    if (result === "shown") live.announcement = "";
    await tick();
    if (result === "failed") announceError();
    else focusHeading();
  }
</script>

<svelte:head>
  <title>{m.error_page_title({ title, productName: page.data.productName })}</title>
</svelte:head>

<div class="mx-auto flex max-w-160 flex-col gap-6 sm:gap-8">
  <!-- Only a picture: the title says the same, so screen readers skip it. -->
  <Icon aria-hidden="true" class="size-12 text-primary sm:size-16" />
  <PageTitle {title} {text} />
  <div class="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
    {#if kind !== "unknownPage"}
      <Button
        bind:ref={retryButton}
        busy={live.refreshing}
        busyLabel={m.error_page_retrying()}
        onclick={retry}
      >
        <RefreshCw />
        {m.error_page_retry()}
      </Button>
    {/if}
    {#if kind !== "lostConnection"}
      <Link href="/" look={kind === "unknownPage" ? "main" : "second"}>{m.error_page_home()}</Link>
    {/if}
  </div>
  {#if error.traceId && kind !== "unknownPage"}
    <div class="text-sm">
      <p class="text-muted-foreground">{m.error_page_reference()}</p>
      <!-- One click selects the whole reference, so that it is easy to copy. -->
      <p class="mt-1 text-base font-number wrap-anywhere select-all">{error.traceId}</p>
    </div>
  {/if}
</div>
