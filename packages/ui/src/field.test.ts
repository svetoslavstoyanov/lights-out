import { describe, expect, it } from "vite-plus/test";
import PasswordField from "./password-field.svelte";
import ShowPassword from "./show-password.svelte";
import { classesOf, count, expectHiddenIcons, html, text } from "./test-html.ts";
import TextField from "./text-field.svelte";

interface Shared {
  hint?: string;
  errors?: string[];
  required?: boolean;
  busy?: boolean;
  value?: string;
}
const showText = (props: Shared = {}) =>
  html(TextField, { label: "Label", name: "field", autocomplete: "email", ...props });
const showPassword = (props: Shared = {}) =>
  html(PasswordField, {
    label: "Label",
    name: "field",
    autocomplete: "new-password",
    showLabel: "Show password",
    ...props,
  });

const attribute = (markup: string, element: string, name: string) =>
  markup.match(new RegExp(`<${element}[^>]* ${name}="([^"]*)"`))?.[1];
/** What a screen reader says after the name of the input. */
const description = (markup: string) =>
  attribute(markup, "input", "aria-describedby")
    ?.split(" ")
    .map((id) => {
      const part = markup.match(new RegExp(`<(\\w+) id="${id}".*?</\\1>`, "s"));
      return part && text(part[0]).join(" ");
    });
/** The classes of the border around the input. */
const border = (markup: string) => markup.match(/<div class="([^"]*)">\s*<input/)![1].split(" ");

describe.each([
  ["text field", showText],
  ["password field", showPassword],
])("%s", (_, show) => {
  it("has its label, and no description when there is nothing to say", () => {
    const markup = show();
    expect(attribute(markup, "input", "id")).toBeTruthy();
    expect(attribute(markup, "label", "for")).toBe(attribute(markup, "input", "id"));
    expect(description(markup)).toBeUndefined();
    expect(attribute(markup, "input", "aria-invalid")).toBe("false");
    expect(border(markup)).toEqual(expect.arrayContaining(["border-input", "bg-field"]));
  });

  it("is described by its hint, which stands before the input", () => {
    const markup = show({ hint: "Hint" });
    expect(description(markup)).toEqual(["Hint"]);
    expect(markup.indexOf("Hint")).toBeLessThan(markup.indexOf("<input"));
  });

  it("is described by its hint and then its errors", () => {
    const markup = show({ hint: "Hint", errors: ["Too short", "Too common"] });
    expect(description(markup)).toEqual(["Hint", "Too short Too common"]);
    expect(description(show({ errors: ["Too short"] }))).toEqual(["Too short"]);
    expect(attribute(markup, "input", "aria-invalid")).toBe("true");
    expect(border(markup)).toEqual(expect.arrayContaining(["border-2", "border-destructive"]));
    expectHiddenIcons(markup, 2);
  });

  it("says when it is required", () => {
    expect(show({ required: true })).toMatch(/<input[^>]* required/);
    expect(show()).not.toContain("required");
  });

  it("stays in the form and keeps its focus while the form is sent", () => {
    const markup = show({ busy: true, value: "typed" });
    expect(markup).toMatch(/<input[^>]* readonly/);
    expect(markup).not.toMatch(/\sdisabled/);
    expect(border(markup)).toEqual(expect.arrayContaining(["border-dashed", "bg-field-disabled"]));
    expect(show()).not.toContain("readonly");
  });

  it("shows the keyboard focus around its border and is at least 44 px high", () => {
    expect(border(show())).toEqual(
      expect.arrayContaining([
        "has-[input:focus-visible]:outline-2",
        "outline-offset-2",
        "outline-ring",
        "min-h-12",
      ]),
    );
  });

  it("has a first value only when it gets one", () => {
    expect(attribute(show({ value: "typed" }), "input", "value")).toBe("typed");
    expect(attribute(show(), "input", "value") ?? "").toBe("");
  });

  it("never cuts what is pasted, and the browser does not correct it", () => {
    expect(show()).not.toMatch(/maxlength|onpaste/);
    expect(attribute(show(), "input", "spellcheck")).toBe("false");
    expect(attribute(show(), "input", "autocapitalize")).toBe("none");
  });
});

it("a text field has a name, a type and what the browser may fill in", () => {
  expect(attribute(showText(), "input", "type")).toBe("text");
  expect(attribute(showText(), "input", "name")).toBe("field");
  expect(attribute(showText(), "input", "autocomplete")).toBe("email");
  const email = html(TextField, { label: "Email address", name: "email", type: "email" });
  expect(attribute(email, "input", "type")).toBe("email");
});

it("a password field is hidden and has no button without JavaScript", () => {
  expect(attribute(showPassword(), "input", "type")).toBe("password");
  expect(attribute(showPassword(), "input", "autocomplete")).toBe("new-password");
  expect(showPassword()).not.toMatch(/<button|Show password|ms-reveal/);
});

const showButton = (shown: boolean) => html(ShowPassword, { label: "Show password", shown });

describe("the button that shows the password", () => {
  it.each([
    [false, "eye"],
    [true, "eye-off"],
  ])("tells that the password is shown: %s", (shown, icon) => {
    const markup = showButton(shown);
    expect(attribute(markup, "button", "aria-pressed")).toBe(`${shown}`);
    expect(text(markup)).toEqual(["Show password"]);
    expect(count(markup, new RegExp(`lucide-${icon} `, "g"))).toBe(1);
    expectHiddenIcons(markup, 1);
  });

  it("does not send the form, can be hit and shows the keyboard focus", () => {
    expect(attribute(showButton(false), "button", "type")).toBe("button");
    expect(classesOf(showButton(false), "button")).toEqual(
      expect.arrayContaining(["min-h-12", "w-12", "focus-visible:outline-2"]),
    );
  });
});
