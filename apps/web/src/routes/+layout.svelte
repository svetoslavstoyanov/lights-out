<script lang="ts">
  import "@lights-out/ui/styles.css";
  import Link from "@lights-out/ui/link";
  import StartLights from "@lights-out/ui/start-lights";
  import { afterNavigate, onNavigate } from "$app/navigation";
  import { correctAddress } from "#lib/history.ts";
  import { m } from "#lib/paraglide/messages.js";
  import { live } from "#lib/refresh.svelte.ts";
  import type { LayoutProps } from "./$types";

  let { children, data }: LayoutProps = $props();

  // What was said about the page before does not belong to the next one. It is emptied before the
  // page changes: in `afterNavigate`, it could empty what the new page has already said, because
  // the order in which pages and the layout are called depends on when each was created.
  onNavigate(() => {
    live.announcement = "";
  });
  afterNavigate(({ type }) => void correctAddress(type));
</script>

<div class="relative flex min-h-dvh flex-col">
  <!-- A button fills its parent on small screens, so the place belongs to the parent. -->
  <div class="absolute top-2 left-4 z-10 mr-4 not-focus-within:sr-only sm:left-8 sm:mr-8">
    <Link href="#content" look="main">{m.layout_skip()}</Link>
  </div>
  <p role="status" class="sr-only">{live.announcement}</p>

  <!-- The account link moves below the name when both do not fit. -->
  <header
    class="flex min-h-16 flex-wrap items-center justify-between gap-x-4 border-b px-4 py-2 font-heading text-xl font-bold wrap-anywhere sm:px-8"
  >
    <Link href="/" look="quiet">
      <StartLights />
      <span class="min-w-0">{data.productName}</span>
    </Link>
    <!-- The same for everyone, because the layout must work without the server.
         Its data is not loaded before the click: reading the private page counts as activity, and
         pointing at a link must not keep a session alive. -->
    <span class="font-sans text-base font-semibold" data-sveltekit-preload-data="off">
      <Link href="/account" look="quiet">{m.layout_account()}</Link>
    </span>
  </header>

  <!-- The ring of the focus is inside, because outside it would be cut off by the window. -->
  <main id="content" tabindex="-1" class="grow px-4 py-8 -outline-offset-2 sm:px-8 sm:py-16">
    {@render children()}
  </main>

  <footer
    class="flex flex-col gap-2 border-t px-4 py-4 text-sm text-muted-foreground sm:flex-row sm:flex-wrap sm:items-center sm:justify-between sm:gap-x-8 sm:px-8 sm:py-5"
  >
    <div
      class="flex flex-col items-start gap-2 sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-6"
    >
      <div class="flex flex-col items-start sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-2">
        <span>{m.layout_support()}</span>
        <Link href="mailto:{data.supportEmail}">{data.supportEmail}</Link>
      </div>
      <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
        <Link href="/terms">{m.layout_terms()}</Link>
        <Link href="/privacy">{m.layout_privacy()}</Link>
        <!-- A plain file and not a page of the app, so the browser itself opens it. -->
        <span data-sveltekit-reload>
          <Link href="/licences/third-party.txt">{m.layout_licences()}</Link>
        </span>
      </div>
    </div>
    <p>{m.layout_version({ version: data.appVersion })}</p>
  </footer>
</div>
