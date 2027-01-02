<script lang="ts">
  import "@lights-out/ui/styles.css";
  import HeaderLink from "@lights-out/ui/header-link";
  import Link from "@lights-out/ui/link";
  import StartLights from "@lights-out/ui/start-lights";
  import TwoPart from "@lights-out/ui/two-part";
  import { afterNavigate, onNavigate } from "$app/navigation";
  import { page } from "$app/state";
  import { correctAddress } from "#lib/history.ts";
  import { m } from "#lib/paraglide/messages.js";
  import { live } from "#lib/refresh.svelte.ts";
  import { sessionLink } from "#lib/session-link.svelte.ts";
  import type { LayoutProps } from "./$types";

  let { children, data }: LayoutProps = $props();

  // What was said about the page before does not belong to the next one. It is emptied before the
  // page changes: in `afterNavigate`, it could empty what the new page has already said, because
  // the order in which pages and the layout are called depends on when each was created.
  onNavigate(() => {
    live.announcement = "";
  });
  afterNavigate(({ type }) => {
    void correctAddress(type);
    // Also after the first page. Nothing waits for the answer.
    void sessionLink.check();
  });

  // The pages with a form have two parts on a wide screen. An error page never has.
  const twoPartRoutes = new Set([
    "/log-in",
    "/sign-up",
    "/sign-up/sent",
    "/confirm-email",
    "/confirm-email/new",
    "/forgot-password",
    "/reset-password",
  ]);
  const split = $derived(!page.error && twoPartRoutes.has(page.route.id ?? ""));
</script>

<!-- A page that the browser kept and shows again has not navigated. -->
<svelte:window onpageshow={({ persisted }) => persisted && void sessionLink.check()} />

<div class="relative flex min-h-dvh flex-col">
  <!-- A button fills its parent on small screens, so the place belongs to the parent. -->
  <div class="absolute top-2 left-4 z-10 mr-4 not-focus-within:sr-only sm:left-8 sm:mr-8">
    <Link href="#content" look="main" small>{m.layout_skip()}</Link>
  </div>
  <p role="status" class="sr-only">{live.announcement}</p>

  <!-- The link moves below the name when both do not fit. On a wide page with two parts, the header
       lies over the top of the page and shows only the link: the name is seen while it has the
       focus, and the part beside the form shows the rest. -->
  <header
    class={[
      "flex min-h-18 flex-wrap items-center justify-between gap-x-4 border-b-4 border-primary bg-card px-6 py-3 wrap-anywhere sm:px-8",
      split && "lg:absolute lg:inset-x-0 lg:top-0 lg:z-1 lg:border-b-0 lg:bg-transparent",
    ]}
  >
    <div
      class={[
        "flex min-w-0 flex-col items-start sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-4",
        split && "lg:not-focus-within:sr-only",
      ]}
    >
      <Link href="/" look="quiet">
        <span
          class="flex min-w-0 flex-col items-start gap-1.5 sm:flex-row sm:items-center sm:gap-4"
        >
          <StartLights />
          <span class="min-w-0 font-heading text-3xl font-extrabold uppercase italic">
            {data.productName}
          </span>
        </span>
      </Link>
      <p class={["text-sm text-muted-foreground", split && "lg:sr-only"]}>{m.layout_tagline()}</p>
    </div>
    <!-- The page that a link leads to is not loaded before the click: reading the private page
         counts as activity, and pointing at a link must not keep a session alive. -->
    <span class="ml-auto" data-sveltekit-preload-data="false">
      <HeaderLink
        loggedIn={sessionLink.loggedIn}
        accountLabel={m.layout_account()}
        logInLabel={m.log_in_title()}
      />
    </span>
  </header>

  <TwoPart {split} productName={data.productName} tagline={m.layout_tagline()}>
    <!-- The ring of the focus is inside, because outside it would be cut off by the window. -->
    <main
      id="content"
      tabindex="-1"
      class={[
        "min-w-0 grow px-[min(--spacing(6),7.5vw)] py-8 -outline-offset-2 sm:px-8 sm:py-16",
        split && "lg:pt-24",
      ]}
    >
      {@render children()}
    </main>
  </TwoPart>

  <footer
    class="flex flex-col gap-4 border-t border-transparent bg-card px-6 py-5 text-sm text-muted-foreground sm:flex-row sm:flex-wrap sm:items-center sm:justify-between sm:gap-x-8 sm:px-8"
  >
    <div
      class="flex flex-col items-start gap-4 sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-10"
    >
      <div class="flex flex-col items-start sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-5">
        <span>{m.layout_support()}</span>
        <Link href="mailto:{data.supportEmail}">{data.supportEmail}</Link>
      </div>
      <div class="flex flex-wrap items-center gap-x-8 gap-y-2">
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
