import { globSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { parse } from "svelte/compiler";
import { expect, it } from "vite-plus/test";

// specs/004-technical-cleanup, FR-004. A browser sends a form without a method with GET, which puts
// its fields, such as a password, into the address. It does that whenever a form is sent before the
// scripts of the page have loaded. So every form says POST itself. The files are searched here, so
// that a new form is checked without a change of this test, also one that only some state shows.

const root = join(import.meta.dirname, "../../../..");
const files = globSync(["apps/web/src/**/*.svelte", "packages/ui/src/**/*.svelte"], { cwd: root });

interface Node {
  type?: string;
  name?: string;
  start?: number;
  tag?: { value?: unknown };
  attributes?: { type: string; name?: string; value?: unknown }[];
}

/** Every node of a syntax tree. */
function nodes(value: unknown): Node[] {
  if (!value || typeof value !== "object") return [];
  const below = Object.values(value).flatMap(nodes);
  return "type" in value ? [value as Node, ...below] : below;
}

/** The value of an attribute that is written out, and not made by code. */
function written(value: unknown): string | undefined {
  const parts = Array.isArray(value) ? value : [value];
  return parts.length === 1 && parts[0]?.type === "Text" ? parts[0].data.toLowerCase() : undefined;
}

const isForm = (node: Node) =>
  (node.type === "RegularElement" && node.name === "form") ||
  (node.type === "SvelteElement" && node.tag?.value === "form");

/** Whether the element is sure to be sent with POST. */
function sendsByPost({ attributes = [] }: Node): boolean {
  const method = attributes.findLastIndex(
    (one) => one.type === "Attribute" && one.name === "method",
  );
  // Values that are spread after it could replace it.
  const replaced = attributes.slice(method + 1).some((one) => one.type === "SpreadAttribute");
  return method >= 0 && written(attributes[method].value) === "post" && !replaced;
}

const elements = files.flatMap((file) => {
  const source = readFileSync(join(root, file), "utf8");
  const where = (node: Node) =>
    `${relative(root, join(root, file))}:${source.slice(0, node.start).split("\n").length}`;
  return nodes(parse(source, { modern: true }).fragment).map((node) => ({ node, where }));
});

it("FR-004 every form sends by POST", () => {
  const forms = elements.filter(({ node }) => isForm(node));

  // Finding none would prove nothing.
  expect(forms.length).toBeGreaterThan(0);
  expect(
    forms.filter(({ node }) => !sendsByPost(node)).map(({ node, where }) => where(node)),
    "forms without method POST",
  ).toEqual([]);
});

// A button can send its form in another way than the form says.
it("FR-004 no button changes the method of its form", () => {
  const changed = elements.filter(({ node }) =>
    node.attributes?.some((one) => one.name === "formmethod" && written(one.value) !== "post"),
  );

  expect(changed.map(({ node, where }) => where(node))).toEqual([]);
});
