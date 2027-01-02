<script lang="ts">
  import Message from "./message.svelte";
  import PageTitle from "./page-title.svelte";

  interface Props {
    title: string;
    /** Which version of the text this is, in a few words. */
    version: string;
    /** What the reader should know before reading. */
    notice: string;
    /** A blank line in a text starts a new paragraph. */
    sections: { title: string; text: string }[];
  }

  let { title, version, notice, sections }: Props = $props();
</script>

<div class="mx-auto flex max-w-160 flex-col wrap-anywhere">
  <PageTitle {title} />
  <p class="mt-3 text-sm text-muted-foreground">{version}</p>
  <div class="mt-6">
    <Message kind="information" text={notice} />
  </div>
  {#each sections as section (section.title)}
    <section class="mt-8 flex flex-col gap-3">
      <h2 class="text-xl font-semibold uppercase">{section.title}</h2>
      {#each section.text.split("\n\n") as paragraph, index (index)}
        <p>{paragraph}</p>
      {/each}
    </section>
  {/each}
</div>
