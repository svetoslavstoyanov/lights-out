import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { readFileSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { expect, test, type CDPSession, type Page } from "@playwright/test";
import { makeTemporaryClone } from "../support/clone.ts";

// Details that the spec and plan leave open. T009, T010 and T026 must follow them.
const agreed = {
  tokensFile: "packages/tokens/tokens.json",
  // The main colour is `color.light.primary` and `color.dark.primary`, each a "#rrggbb" string.
  setMainColour(tokens: any, mode: Mode, colour: string): void {
    expect(tokens.color?.[mode]?.primary, `color.${mode}.primary in ${agreed.tokensFile}`).toMatch(
      /^#[0-9a-f]{6}$/i,
    );
    tokens.color[mode].primary = colour;
  },
  // shadcn-svelte's theme variable for the main colour.
  mainColourVariable: "--primary",
  // Started after `vp run generate`, in this way, in the clone's folder.
  startCommand: ["scripts/start.ts", "--test"],
  // The pages of this feature. The last one does not exist and shows the error page.
  pages: ["/", "/status", "/this-page-does-not-exist"],
};

type Mode = "light" | "dark";
const modes: Mode[] = ["light", "dark"];
const newMain: Record<Mode, string> = { light: "#a3007f", dark: "#ff7ad9" };
const repositoryRoot = join(import.meta.dirname, "../../..");

// ---------------------------------------------------------------------------------------------
// The clone and its running app

/** The environment without this checkout's settings, which would win over the clone's own. */
function cloneEnvironment(extra: Record<string, string> = {}): NodeJS.ProcessEnv {
  const settings =
    /^(PRODUCT_|SUPPORT_EMAIL$|POSTGRES_|INSTANCE_|ENABLE_TEST_LANGUAGE$|COMPOSE_|API_INTERNAL_URL$|APP_VERSION$)|_PORT$/;
  const env = Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !settings.test(name)),
  );
  return { ...env, ...extra };
}

const isFree = (port: number) =>
  new Promise<boolean>((done) => {
    const server = createServer()
      .once("error", () => done(false))
      .listen(port, "127.0.0.1", () => server.close(() => done(true)));
  });

/** A free block for INSTANCE_PORT_BASE, so the clone never takes this checkout's ports. */
async function freePortBase(): Promise<number> {
  for (let attempt = 0; attempt < 50; attempt++) {
    const base = 10000 + 10 * Math.floor(Math.random() * 1000);
    const block = await Promise.all(Array.from({ length: 9 }, (_, i) => isFree(base + i)));
    if (block.every(Boolean)) return base;
  }
  throw new Error("No free block of ports");
}

function run(cwd: string, command: string, args: string[], env = cloneEnvironment()): void {
  try {
    execFileSync(command, args, {
      cwd,
      env,
      stdio: "pipe",
      timeout: 5 * 60_000,
      maxBuffer: 64 * 1024 * 1024,
      // `vp` is a script file on Windows.
      shell: process.platform === "win32" && command !== "node",
    });
  } catch (error) {
    const { stdout, stderr } = error as { stdout?: Buffer; stderr?: Buffer };
    const output = `${stdout ?? ""}${stderr ?? ""}`.slice(-3000);
    throw new Error(`"${command} ${args.join(" ")}" failed in the clone:\n${output}`, {
      cause: error,
    });
  }
}

function setting(clone: string, name: string): string {
  const match = readFileSync(join(clone, ".instance.env"), "utf8").match(
    new RegExp(`^${name}=["']?([^"'\\r\\n]+)`, "m"),
  );
  if (!match) throw new Error(`${name} is not in the clone's .instance.env`);
  return match[1];
}

/** Starts the clone's production builds and waits until the status page answers. */
async function startApp(clone: string): Promise<{ url: string; stop(): Promise<void> }> {
  const windows = process.platform === "win32";
  const child = spawn("node", agreed.startCommand, {
    cwd: clone,
    env: cloneEnvironment(),
    detached: !windows,
    stdio: "pipe",
  });
  let output = "";
  for (const stream of [child.stdout, child.stderr]) {
    stream.on("data", (chunk) => (output = (output + chunk).slice(-3000)));
  }
  const exited = once(child, "exit");
  const running = () => child.exitCode === null && child.signalCode === null;

  // Signals the start command and everything it started.
  const signal = (name: NodeJS.Signals) => {
    try {
      if (windows) execFileSync("taskkill", ["/pid", String(child.pid), "/T", "/F"]);
      else process.kill(-child.pid!, name);
    } catch {
      // Already stopped.
    }
  };
  const stop = async () => {
    signal("SIGINT");
    await Promise.race([exited, sleep(15_000, undefined, { ref: false })]);
    signal("SIGKILL");
    await exited;
  };

  try {
    const url = `http://127.0.0.1:${setting(clone, "TEST_WEB_PORT")}`;
    const deadline = Date.now() + 4 * 60_000;
    while (Date.now() < deadline && running()) {
      const answer = await fetch(`${url}/status`).catch(() => undefined);
      if (answer?.ok) return { url, stop };
      await sleep(500);
    }
    throw new Error(`The app did not start:\n${output}`);
  } catch (error) {
    await stop();
    throw error;
  }
}

// ---------------------------------------------------------------------------------------------
// What a visitor sees

async function open(page: Page, url: string): Promise<void> {
  await page.goto(url, { waitUntil: "networkidle" });
  await page.evaluate(() => document.fonts.ready);
}

interface Painted {
  /** Page, mode, state, element and property. */
  key: string;
  label: string;
  rgb: number[];
}

async function devtools(page: Page): Promise<CDPSession> {
  const session = await page.context().newCDPSession(page);
  await session.send("DOM.enable");
  await session.send("CSS.enable");
  return session;
}

async function matchingNodes(session: CDPSession, selector: string): Promise<number[]> {
  const { root } = await session.send("DOM.getDocument");
  const { nodeIds } = await session.send("DOM.querySelectorAll", { nodeId: root.nodeId, selector });
  return nodeIds;
}

/** Every colour painted on the page as it looks now, and the current main colour. */
function readColours(page: Page, variable: string) {
  return page.evaluate((name) => {
    const context = Object.assign(document.createElement("canvas"), {
      width: 1,
      height: 1,
    }).getContext("2d", { willReadFrequently: true })!;

    /** sRGB of a computed colour, whatever its format. Nothing when it is fully transparent. */
    const toRgb = (colour: string): number[] | undefined => {
      const legacy = colour.match(/^rgba\((.+),\s*([\d.]+)\)$/);
      const modern = colour.match(/^(.+?)\s*\/\s*([\d.]+%?)\)$/);
      const alpha = legacy?.[2] ?? modern?.[2];
      if (alpha !== undefined && parseFloat(alpha) === 0) return undefined;
      context.fillStyle = legacy ? `rgb(${legacy[1]})` : modern ? `${modern[1]})` : colour;
      context.fillRect(0, 0, 1, 1);
      return [...context.getImageData(0, 0, 1, 1).data].slice(0, 3);
    };
    const colourFunctions = /(rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\([^()]*\)/g;

    const found: { key: string; label: string; rgb: number[] }[] = [];
    const add = (key: string, label: string, colour: string) => {
      const rgb = toRgb(colour);
      if (rgb) found.push({ key, label, rgb });
    };

    const path = (element: Element): string => {
      const parent = element.parentElement;
      if (!parent) return element.localName;
      return `${path(parent)}>${element.localName}[${[...parent.children].indexOf(element)}]`;
    };

    for (const element of [document.documentElement, ...document.body.querySelectorAll("*")]) {
      if (!element.checkVisibility({ visibilityProperty: true, opacityProperty: true })) continue;
      const words = element.getAttribute("aria-label") ?? element.textContent ?? "";
      const label = `<${element.localName}> "${words.trim().replace(/\s+/g, " ").slice(0, 40)}"`;
      const hasText =
        ["input", "select", "textarea"].includes(element.localName) ||
        [...element.childNodes].some((node) => node.nodeType === 3 && node.textContent?.trim());

      for (const pseudo of ["", "::before", "::after"]) {
        const style = getComputedStyle(element, pseudo || null);
        if (pseudo && ["none", "normal"].includes(style.content)) continue;
        const key = `${path(element)}${pseudo}`;
        const paint = (property: string, value: string) => add(`${key} ${property}`, label, value);

        paint("background-color", style.backgroundColor);
        if (hasText || pseudo) paint("color", style.color);
        if (hasText && style.textDecorationLine !== "none") {
          paint("text-decoration-color", style.textDecorationColor);
        }
        for (const side of ["top", "right", "bottom", "left"]) {
          const drawn =
            style.getPropertyValue(`border-${side}-style`) !== "none" &&
            parseFloat(style.getPropertyValue(`border-${side}-width`)) > 0;
          if (drawn) paint(`border-${side}`, style.getPropertyValue(`border-${side}-color`));
        }
        if (style.outlineStyle !== "none" && parseFloat(style.outlineWidth) > 0) {
          paint("outline-color", style.outlineColor);
        }
        for (const property of ["box-shadow", "background-image"]) {
          const colours = style.getPropertyValue(property).match(colourFunctions) ?? [];
          colours.forEach((colour, index) => paint(`${property} ${index}`, colour));
        }
        if (element instanceof SVGGeometryElement || element instanceof SVGTextContentElement) {
          if (style.fill !== "none") paint("fill", style.fill);
          if (style.stroke !== "none") paint("stroke", style.stroke);
        }
      }
    }

    const declared = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    const probe = document.body.appendChild(document.createElement("div"));
    probe.style.color = `var(${name})`;
    const main = declared ? toRgb(getComputedStyle(probe).color) : undefined;
    probe.remove();

    return { found, main };
  }, variable);
}

const sameColour = (a: number[], b: number[]) => a.every((part, i) => Math.abs(part - b[i]) <= 2);

const rgbOf = (hex: string) => [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16));

/** The colours of every page, in both modes: at rest, hovered and focused with the keyboard. */
async function lookAtEveryPage(page: Page, url: string) {
  const painted: Painted[] = [];
  const main = {} as Record<Mode, number[]>;
  const interactive = "a[href], button, input, select, textarea, [tabindex]";

  for (const mode of modes) {
    await page.emulateMedia({ colorScheme: mode, reducedMotion: "reduce" });
    for (const path of agreed.pages) {
      await open(page, `${url}${path}`);
      // A colour halfway through a transition is neither the old nor the new one.
      await page.addStyleTag({
        content:
          "*, *::before, *::after { transition: none !important; animation: none !important }",
      });
      const session = await devtools(page);
      const nodes = await matchingNodes(session, interactive);
      const states = { rest: [], hover: ["hover"], focus: ["focus", "focus-visible"] };

      for (const [state, forcedPseudoClasses] of Object.entries(states)) {
        for (const nodeId of nodes) {
          await session.send("CSS.forcePseudoState", { nodeId, forcedPseudoClasses });
        }
        const colours = await readColours(page, agreed.mainColourVariable);
        expect(colours.main, `${agreed.mainColourVariable} on ${path}, ${mode}`).toBeDefined();
        main[mode] = colours.main!;
        for (const { key, label, rgb } of colours.found) {
          painted.push({ key: `${mode} ${path} ${state} ${key}`, label, rgb });
        }
      }
      await session.detach();
    }
  }
  return { painted, main };
}

// ---------------------------------------------------------------------------------------------
// Tests

test("US6-AS1 a changed main colour changes every element that uses it", async ({ page }) => {
  test.setTimeout(20 * 60_000);
  const clone = makeTemporaryClone();
  let installed = false;

  try {
    const tokensPath = join(clone.path, agreed.tokensFile);
    const tokens = JSON.parse(readFileSync(tokensPath, "utf8"));
    for (const mode of modes) agreed.setMainColour(tokens, mode, newMain[mode]);

    const portBase = String(await freePortBase());
    run(
      clone.path,
      "node",
      ["scripts/setup.ts"],
      cloneEnvironment({ INSTANCE_PORT_BASE: portBase }),
    );
    installed = true;

    // First with the clone's own colours, to learn which elements use the main colour.
    run(clone.path, "vp", ["run", "generate"]);
    let app = await startApp(clone.path);
    let before: Awaited<ReturnType<typeof lookAtEveryPage>>;
    try {
      before = await lookAtEveryPage(page, app.url);
    } finally {
      await app.stop();
    }

    const users = new Map<Mode, Painted[]>();
    for (const mode of modes) {
      expect(sameColour(before.main[mode], rgbOf(newMain[mode])), "the colour must be new").toBe(
        false,
      );
      const using = before.painted.filter(
        (item) => item.key.startsWith(`${mode} `) && sameColour(item.rgb, before.main[mode]),
      );
      expect(
        using.filter((item) => /<(a|button)>/.test(item.label)).length,
        `links or buttons that show the main colour in ${mode} mode`,
      ).toBeGreaterThan(0);
      users.set(mode, using);
    }

    writeFileSync(tokensPath, `${JSON.stringify(tokens, null, 2)}\n`);
    run(clone.path, "vp", ["run", "generate"]);
    app = await startApp(clone.path);
    let after: Awaited<ReturnType<typeof lookAtEveryPage>>;
    try {
      after = await lookAtEveryPage(page, app.url);
    } finally {
      await app.stop();
    }

    const now = new Map(after.painted.map((item) => [item.key, item.rgb]));
    for (const mode of modes) {
      const expected = rgbOf(newMain[mode]);
      expect(sameColour(after.main[mode], expected), `the new main colour, ${mode}`).toBe(true);

      const unchanged = users.get(mode)!.filter((item) => {
        const rgb = now.get(item.key);
        return !rgb || !sameColour(rgb, expected);
      });
      expect(
        unchanged.map((item) => `${item.label}: ${item.key}`),
        `elements that used the main colour and do not show the new one, ${mode}`,
      ).toEqual([]);

      const old = after.painted.filter(
        (item) => item.key.startsWith(`${mode} `) && sameColour(item.rgb, before.main[mode]),
      );
      expect(
        old.map((item) => `${item.label}: ${item.key}`),
        `elements that still show the old main colour, ${mode}`,
      ).toEqual([]);
    }
  } finally {
    if (installed) {
      // Only the containers and data of the clone's own browser tests.
      const project = `${setting(clone.path, "INSTANCE_NAME")}-test`;
      run(clone.path, "docker", ["compose", "--project-name", project, "down", "--volumes"]);
    }
    clone.remove();
  }
});

test("US6 Exo 2 and Sofia Sans are loaded from the app itself", async ({ page, baseURL }) => {
  expect(baseURL, "TEST_WEB_PORT is not set, so no test app is running").toBeDefined();
  const appHost = new URL(baseURL!).host;
  const { version } = JSON.parse(readFileSync(join(repositoryRoot, "package.json"), "utf8"));

  const elsewhere: string[] = [];
  const fontFiles: string[] = [];
  page.context().on("request", (request) => {
    const { protocol, host, href } = new URL(request.url());
    if (!["data:", "blob:"].includes(protocol) && host !== appHost) elsewhere.push(href);
  });
  page.on("response", (response) => {
    if (response.request().resourceType() === "font" && response.ok()) {
      fontFiles.push(response.url());
    }
  });

  const checked = { heading: 0, body: 0, number: 0 };
  const wrong: string[] = [];

  for (const path of agreed.pages) {
    await open(page, path);
    // Marks visible text: headings, paragraphs, and the version on the status page.
    const texts = await page.evaluate((appVersion) => {
      const marked: { role: "heading" | "body" | "number"; text: string }[] = [];
      for (const element of document.body.querySelectorAll("*")) {
        const own = [...element.childNodes]
          .filter((node) => node.nodeType === 3)
          .map((node) => node.textContent)
          .join("")
          .trim();
        const box = element.getBoundingClientRect();
        if (!own || !element.checkVisibility() || box.width <= 1 || box.height <= 1) continue;

        const role = element.closest("h1, h2, h3, h4, h5, h6")
          ? "heading"
          : own.includes(appVersion)
            ? "number"
            : element.closest("p") && !/\d/.test(own)
              ? "body"
              : undefined;
        if (!role) continue;
        element.setAttribute("data-qa-font", String(marked.length));
        marked.push({ role, text: own.slice(0, 40) });
      }
      return marked;
    }, version);

    // The fonts that really drew each text, as the browser reports them.
    const session = await devtools(page);
    for (const [index, { role, text }] of texts.entries()) {
      const [nodeId] = await matchingNodes(session, `[data-qa-font="${index}"]`);
      const { fonts } = await session.send("CSS.getPlatformFontsForNode", { nodeId });
      const family = role === "body" ? /^Sofia ?Sans/ : /^Exo ?2/;
      const right = fonts.every((font) => font.isCustomFont && family.test(font.familyName));
      if (!right || fonts.length === 0) {
        const used = fonts.map((font) => font.familyName).join(", ");
        wrong.push(`${path} ${role} "${text}" is drawn with: ${used}`);
      }
      checked[role]++;

      if (role === "number") {
        const widths = await page.locator(`[data-qa-font="${index}"]`).evaluate((element) => {
          const style = getComputedStyle(element);
          return ["1111111111", "0000000000", "4444444444"].map((digits) => {
            const probe = document.body.appendChild(document.createElement("span"));
            for (const property of [
              "font-family",
              "font-size",
              "font-weight",
              "font-style",
              "font-variant-numeric",
              "font-feature-settings",
              "font-variation-settings",
              "letter-spacing",
            ]) {
              probe.style.setProperty(property, style.getPropertyValue(property));
            }
            probe.style.whiteSpace = "nowrap";
            probe.textContent = digits;
            const { width } = probe.getBoundingClientRect();
            probe.remove();
            return width;
          });
        });
        expect(Math.max(...widths) - Math.min(...widths), "digits of equal width").toBeLessThan(
          0.5,
        );
      }
    }
    await session.detach();
  }

  expect(wrong, "text drawn with another font").toEqual([]);
  expect(checked.heading, "headings on the pages").toBeGreaterThan(0);
  expect(checked.body, "paragraphs without digits on the pages").toBeGreaterThan(0);
  expect(checked.number, `the version ${version} on the status page`).toBeGreaterThan(0);
  expect(fontFiles.length, "font files loaded from the app").toBeGreaterThan(0);
  expect(elsewhere, "requests to another host").toEqual([]);
});
