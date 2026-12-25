import { globSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, it } from "vite-plus/test";

const root = join(import.meta.dirname, "..");
const read = (path: string) => readFileSync(join(root, path), "utf8").replaceAll("\r\n", "\n");
const findAll = (path: string, pattern: RegExp) =>
  [...read(path).matchAll(pattern)].map(([, name]) => name!);

const rows = read("docs/licences.md")
  .split("\n")
  .filter((line) => line.startsWith("|"));

/** Every package from npm, with the licence that its installed version names. */
const packages = [
  "package.json",
  ...globSync("{apps,packages,tests}/*/package.json", { cwd: root }),
]
  .flatMap((path) => {
    const { dependencies, devDependencies } = JSON.parse(read(path));
    return Object.entries<string>({ ...dependencies, ...devDependencies })
      .filter(([, version]) => !version.startsWith("workspace:"))
      .map(([name]) => ({ name, folder: join(path, "../node_modules", name) }));
  })
  .map(({ name, folder }) => ({
    name,
    licence: JSON.parse(read(join(folder, "package.json"))).license as string,
  }));

it("lists every npm package with the licence of its installed version", () => {
  const missing = packages.filter(
    ({ name, licence }) =>
      !rows.some((row) => row.includes(`\`${name}\``) && row.includes(licence)),
  );

  expect(missing, "add these to docs/licences.md").toEqual([]);
});

it("lists every .NET package and tool, container image and GitHub action", () => {
  const names = [
    ...findAll("apps/api/Directory.Packages.props", /<PackageVersion Include="([^"]+)"/g),
    ...Object.keys(JSON.parse(read("apps/api/.config/dotnet-tools.json")).tools),
    ...findAll("compose.yaml", /image: ([^:\s]+)/g),
    ...findAll(".github/workflows/checks.yml", /uses: (?:&\S+ )?([^@*\s]+)@/g),
  ];
  const missing = names.filter((name) => !rows.some((row) => row.includes(`\`${name}\``)));

  expect(missing, "add these to docs/licences.md").toEqual([]);
});

// The Open Font License asks for its text and the copyright with every copy of a font.
it("serves the licence of each font as its package has it", () => {
  const fonts = packages.filter(({ name }) => name.startsWith("@fontsource"));

  expect(fonts).not.toEqual([]);
  for (const { name } of fonts) {
    const served = `apps/web/static/licences/${name.split("/")[1]}.txt`;
    expect(read(served), served).toBe(read(`packages/ui/node_modules/${name}/LICENSE`));
  }
});
