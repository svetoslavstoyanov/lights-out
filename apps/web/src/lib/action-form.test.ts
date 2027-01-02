import { setTimeout as sleep } from "node:timers/promises";
import { FieldApi } from "@tanstack/svelte-form";
import { beforeEach, expect, it, onTestFinished, vi } from "vite-plus/test";
import type { ActionResult } from "$app/forms";
import type { FailedForm } from "./forms.ts";
import { m } from "#lib/paraglide/messages.js";
import { live } from "./refresh.svelte.ts";
import { displayName, email, newPassword as password } from "./rules.ts";
import { sessionLink } from "./session-link.svelte.ts";
import { createActionForm } from "./action-form.svelte.ts";

// SvelteKit calls the function that it gets when a form is sent. The tests do the same.
type Submit = (event: object) => Promise<((answer: object) => Promise<void>) | undefined>;
const kit = vi.hoisted(() => ({ submit: undefined as unknown }));
const stopped = vi.hoisted(() => vi.fn<() => void>());
vi.mock("$app/forms", () => ({
  enhance: (submit: unknown) => {
    kit.submit = submit;
    return () => stopped;
  },
}));
vi.mock("$app/navigation", () => ({ refreshAll: async () => {} }));
vi.mock("$app/state", () => ({ page: {}, navigating: {} }));

const empty = { email: "", password: "", displayName: "" };
const right = { email: "name@example.com", password: "a good password", displayName: "Max-1" };

beforeEach(() => {
  live.announcement = "";
});

/** A form as the page makes it, with its fields on the page. */
function open(answer?: FailedForm) {
  const form = createActionForm({
    rules: { email, password, displayName },
    values: empty,
    answer,
    busyText: "Sending…",
    doneText: "Sent",
  });
  // On the server, where these tests run, Svelte does not start the fields.
  for (const name of Object.keys(empty) as (keyof typeof empty)[]) {
    new FieldApi({ form: form.api, name }).mount();
  }
  /** Leaves a field with the keyboard. */
  const leave = async (name: keyof typeof empty) => {
    form.controls[name].onblur();
    await Promise.resolve();
  };
  const errors = () => ({
    email: form.controls.email.errors,
    password: form.controls.password.errors,
    displayName: form.controls.displayName.errors,
  });
  const type = (values: Partial<typeof empty>) => Object.assign(form.values, values);
  return { form, leave, errors, type };
}

const none = { email: [], password: [], displayName: [] };

/** Presses the button. `answer` is what SvelteKit calls when the server has answered. */
async function send(update = vi.fn<(options: object) => Promise<void>>(async () => {})) {
  const focus = vi.fn<() => void>();
  const formElement = { isConnected: true, querySelector: () => ({ focus }) };
  const cancel = vi.fn<() => void>();
  const answered = await (kit.submit as Submit)({ cancel, formElement });
  const answer = (result: ActionResult) => answered!({ result, update, formElement });
  return { isSent: cancel.mock.calls.length === 0, answer, focus, update, formElement };
}

const failure = (data: Partial<FailedForm>) =>
  ({
    type: "failure",
    status: 400,
    location: "/form",
    data: { code: "validation_failed", message: "Message", errors: {}, values: {}, ...data },
  }) as ActionResult;

it("shows no errors in a new form, and nothing when an empty field is left", async () => {
  const { form, leave, errors } = open();
  await leave("email");

  expect(errors()).toEqual(none);
  expect(form.failure).toBeUndefined();
  expect(form.busy).toBe(false);
});

// Svelte would reset what a component keeps for itself, such as its input, with each new object.
it("gives a control the same object after every change", () => {
  const { form, type } = open();
  const before = form.controls.password;
  type({ password: "short" });

  expect(form.controls.password).toBe(before);
});

it("checks a field when it is left with something in it, and not while it is typed", async () => {
  const { leave, errors, type } = open();
  type({ displayName: "a" });
  expect(errors()).toEqual(none);

  await leave("displayName");
  expect(errors()).toEqual({ ...none, displayName: [m.error_field_display_name_too_short()] });
});

// Otherwise, the new error moves the button away before the mouse is released, and the click is lost.
it("waits with the check of a field that is left by pressing the mouse", async () => {
  const page = new EventTarget();
  vi.stubGlobal("window", page);
  onTestFinished(() => void vi.unstubAllGlobals());
  const { form, leave, errors, type } = open();
  const close = form.send({} as HTMLFormElement) as () => void;
  type({ displayName: "a" });

  page.dispatchEvent(new Event("pointerdown"));
  form.controls.displayName.onblur();
  await sleep(20);
  expect(errors()).toEqual(none);

  page.dispatchEvent(new Event("pointerup"));
  await vi.waitFor(() =>
    expect(errors().displayName).toEqual([m.error_field_display_name_too_short()]),
  );
  close();
  expect(stopped).toHaveBeenCalledOnce();

  // With the keyboard, there is nothing to wait for.
  type({ email: "name" });
  await leave("email");
  expect(errors().email).toEqual([m.error_field_invalid_email()]);
});

it("checks a field with an error again with each change", async () => {
  const { leave, errors, type } = open();
  type({ displayName: "a" });
  await leave("displayName");

  type({ displayName: "a-" });
  expect(errors().displayName).toEqual([
    m.error_field_display_name_too_short(),
    m.error_field_display_name_invalid_characters(),
  ]);
  type({ displayName: "Max" });
  expect(errors()).toEqual(none);
});

it("checks everything before it sends, keeps the values and moves the focus", async () => {
  const { form, leave, errors, type } = open();
  type({ displayName: "a", password: "a good password" });
  // An error that is already there must not stop the check of the other fields.
  await leave("displayName");

  const { isSent, focus } = await send();

  expect(isSent).toBe(false);
  expect(errors()).toEqual({
    email: [m.error_field_required()],
    password: [],
    displayName: [m.error_field_display_name_too_short()],
  });
  expect(form.failure).toEqual({
    code: "validation_failed",
    message: m.error_validation_failed(),
  });
  expect(form.busy).toBe(false);
  expect(form.values.password).toBe("a good password");
  expect(focus).toHaveBeenCalledOnce();
  // The errors of the field are read, because it has the focus.
  expect(live.announcement).toBe("");
});

it("is busy until the server has answered, and sends nothing else", async () => {
  const { form, type } = open();
  type(right);

  const first = await send();
  expect(first.isSent).toBe(true);
  expect(form.busy).toBe(true);
  expect(live.announcement).toBe("Sending…");
  expect((await send()).isSent).toBe(false);

  const during = vi.fn<() => Promise<void>>(async () => {
    expect(form.busy).toBe(true);
  });
  first.update.mockImplementation(during);
  await first.answer({ type: "redirect", status: 303, location: "/sent" });
  expect(first.update).toHaveBeenCalledWith({ reset: false, refreshAll: false });
  expect(form.busy).toBe(false);
  expect(form.failure).toBeUndefined();
});

it("sends only once when two tries come at the same moment", async () => {
  const { type } = open();
  type(right);

  const tries = await Promise.all([send(), send()]);

  expect(tries.map(({ isSent }) => isSent)).toEqual([true, false]);
});

it("shows what the server found, and only the values that it sent back", async () => {
  const { form, leave, errors, type } = open();
  type(right);
  const { answer, focus } = await send();
  await answer(
    failure({
      errors: { displayName: ["Taken"], password: ["Again"] },
      values: { email: "name@example.com", displayName: "Max-1" },
    }),
  );

  expect(errors()).toEqual({ email: [], password: ["Again"], displayName: ["Taken"] });
  expect(form.values).toEqual({ ...right, password: "" });
  expect(form.failure).toEqual({ code: "validation_failed", message: "Message" });
  expect(form.busy).toBe(false);
  expect(focus).toHaveBeenCalledOnce();
  expect(live.announcement).toBe("");

  // Leaving a field changes nothing. What only the server knows goes away with a change.
  await leave("displayName");
  await leave("password");
  expect(errors()).toEqual({ email: [], password: ["Again"], displayName: ["Taken"] });
  type({ displayName: "Max-2" });
  expect(errors()).toEqual({ email: [], password: ["Again"], displayName: [] });
  type({ password: "short" });
  expect(errors().password).toEqual([m.error_field_password_too_short()]);
  // The message stays until the next try.
  expect(form.failure).toBeDefined();

  type({ password: "a good password" });
  expect((await send()).isSent).toBe(true);
  expect(form.failure).toBeUndefined();
});

it("announces a message that no field explains", async () => {
  const { form, type } = open();
  type(right);
  const { answer } = await send();
  await answer(failure({ code: "too_many_requests", message: "Wait" }));

  expect(form.failure).toEqual({ code: "too_many_requests", message: "Wait" });
  expect(live.announcement).toBe("Wait");
});

const success = { type: "success", status: 200, location: "/form", data: {} } as ActionResult;

/** What had the focus when the server answered. SvelteKit takes it away after a success. */
function watchFocus() {
  const focused = { focus: vi.fn<() => void>() };
  const heading = { focus: vi.fn<() => void>() };
  vi.stubGlobal("document", { activeElement: focused, querySelector: () => heading });
  onTestFinished(() => void vi.unstubAllGlobals());
  return { focused, heading };
}

it("keeps the focus and announces the result when the form stays after a success", async () => {
  const { focused, heading } = watchFocus();
  const { form, type } = open();
  type(right);
  const { answer, update } = await send();
  await answer(success);

  // Without loading the page's data again, because the answer has everything.
  expect(update).toHaveBeenCalledWith({ reset: false, refreshAll: false });
  expect(focused.focus).toHaveBeenCalledOnce();
  expect(heading.focus).not.toHaveBeenCalled();
  expect(live.announcement).toBe("Sent");
  expect(form.busy).toBe(false);
  expect(form.failure).toBeUndefined();
  expect(form.values).toEqual(right);
});

it("moves the focus to the heading when something else takes the place of the form", async () => {
  const { focused, heading } = watchFocus();
  const { type } = open();
  type(right);
  const { answer, formElement } = await send();
  formElement.isConnected = false;
  await answer(success);

  expect(heading.focus).toHaveBeenCalledOnce();
  expect(focused.focus).not.toHaveBeenCalled();
});

it("announces nothing when the visitor has left the page meanwhile", async () => {
  const { type } = open();
  type(right);
  const { answer, focus, formElement } = await send();
  formElement.isConnected = false;
  live.announcement = "";
  await answer(failure({ code: "too_many_requests", message: "Wait" }));

  expect(live.announcement).toBe("");
  expect(focus).not.toHaveBeenCalled();
});

it.each([
  [{ message: "", code: "service_unavailable" }, m.error_service_unavailable()],
  [{ message: "" }, m.error_internal_error()],
])("keeps everything when the web app does not answer: %j", async (error, message) => {
  const { form, errors, type } = open();
  type(right);
  const { answer, update } = await send();
  await answer({ type: "error", error } as ActionResult);

  expect(update).not.toHaveBeenCalled();
  expect(form.failure?.message).toBe(message);
  expect(form.values).toEqual(right);
  expect(errors()).toEqual(none);
  expect(form.busy).toBe(false);
  expect(live.announcement).toBe(message);
});

// So that the header is right when the next page appears (specs/005-redesign, FR-014).
it.each([true, false])(
  "sets that the visitor is logged in (%s) before the page that a redirect leads to",
  async (loggedIn) => {
    sessionLink.set(!loggedIn);
    const form = createActionForm({
      rules: {},
      values: {},
      answer: null,
      busyText: "Sending…",
      loggedInAfter: loggedIn,
    });
    const { answer, update } = await send();
    update.mockImplementation(async () => {
      expect(sessionLink.loggedIn).toBe(loggedIn);
    });

    await answer({ type: "redirect", status: 303, location: "/next" });

    expect(update).toHaveBeenCalledOnce();
    expect(form.failure).toBeUndefined();
  },
);

it.each<[string, ActionResult]>([
  ["a failure", failure({})],
  ["no answer", { type: "error", error: { message: "" } } as ActionResult],
])("does not change who is logged in after %s", async (_, result) => {
  sessionLink.set(false);
  createActionForm({ rules: {}, values: {}, answer: null, busyText: "", loggedInAfter: true });
  const { answer } = await send();

  await answer(result);

  expect(sessionLink.loggedIn).toBe(false);
});

// Such as the one to log out.
it("sends a form without fields, and shows its own text when nobody answers", async () => {
  const form = createActionForm({
    rules: {},
    values: {},
    answer: null,
    busyText: "Sending…",
    failedText: "Not sent",
  });

  const { isSent, answer } = await send();
  expect(isSent).toBe(true);
  expect(form.busy).toBe(true);
  expect((await send()).isSent).toBe(false);

  const error = { message: "", code: "service_unavailable" };
  await answer({ type: "error", error } as ActionResult);
  expect(form.failure).toEqual({ code: "service_unavailable", message: "Not sent" });
  expect(live.announcement).toBe("Not sent");
  expect((await send()).isSent).toBe(true);
});
