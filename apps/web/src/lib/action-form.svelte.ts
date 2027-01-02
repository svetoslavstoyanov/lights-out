import { createField, createForm, type ValidationLogicFn } from "@tanstack/svelte-form";
import { tick } from "svelte";
import type { Attachment } from "svelte/attachments";
import { createSubscriber } from "svelte/reactivity";
import { enhance, type SubmitFunction } from "$app/forms";
import { getErrorMessage } from "./errors.ts";
import { type FailedForm, findFieldErrors, type Rules } from "./forms.ts";
import { live } from "./refresh.svelte.ts";
import { sessionLink } from "./session-link.svelte.ts";

interface ActionFormOptions<Values> {
  rules: Rules;
  /** The values of an empty form. */
  values: Values;
  /** The `form` of the page, when it was sent before the scripts of the page had loaded. */
  answer: FailedForm | null | undefined;
  /** Announced while the form is sent. */
  busyText: string;
  /** Announced when the form was accepted without a redirect. The page shows this text too. */
  doneText?: string;
  /** Shown when the web app does not answer, instead of the general text for that error. */
  failedText?: string;
  /**
   * For a form whose redirect proves whether the visitor is logged in afterwards. The header then
   * shows the right link with the next page.
   */
  loggedInAfter?: boolean;
}

/**
 * A form with a form action. TanStack Form keeps the values and checks them with our own rules, and
 * SvelteKit sends them. Call it while the page is created. research.md 10 of specs/002-accounts says how both work together.
 */
export function createActionForm<Values extends FailedForm["values"]>({
  rules,
  values,
  answer,
  busyText,
  doneText = "",
  failedText,
  loggedInAfter,
}: ActionFormOptions<Values>) {
  let failure = $state.raw(answer && { code: answer.code, message: answer.message });
  let busy = $state(false);

  // The usual logic forgets the errors of the server in all fields as soon as one changes.
  const validationLogic: ValidationLogicFn = ({ form, event, runValidation }) => {
    const { type, fieldName: name, async } = event;
    // It also asks about the form as a whole, which has no rules.
    const isNeeded =
      name !== undefined &&
      !async &&
      (type === "submit" ||
        (type === "blur" && form.getFieldValue(name) !== "") ||
        (type === "change" && form.getFieldMeta(name)!.errors.length > 0));
    if (!isNeeded) return runValidation({ form, validators: [] });

    const check = ({ value }: { value: unknown }) => findFieldErrors(name, rules[name]!, value);
    const forget = { fn: () => undefined, cause: "server" as const };
    return runValidation({
      form,
      validators: [{ fn: check, cause: "dynamic" }, ...(type === "blur" ? [] : [forget])],
    });
  };

  const api = createForm(() => ({
    defaultValues: { ...values, ...answer?.values } as Values,
    validationLogic,
    // Otherwise, the first try checks nothing when a field already has an error.
    canSubmitWhenInvalid: true,
  }));

  const names = Object.keys(values);
  // TanStack checks only fields that it knows.
  for (const name of names) createField(() => ({ form: api, name: name as never }));

  // Not the `state` of TanStack's fields: it notices changes only when the page has started. What
  // was typed before the scripts had loaded would be replaced by the first values.
  const follow = createSubscriber((update) => api.store.subscribe(update).unsubscribe);
  function read() {
    follow();
    return api.state;
  }
  const current = Object.defineProperties(
    {},
    Object.fromEntries(
      names.map((name) => [
        name,
        {
          enumerable: true,
          get: () => read().values[name],
          set: (value) => api.setFieldValue(name as never, value),
        },
      ]),
    ),
  ) as Values;

  function showErrors(errors: FailedForm["errors"]) {
    for (const name of names) {
      api.setFieldMeta(name as never, (old) => ({ ...old, errorMap: { onServer: errors[name] } }));
    }
  }
  if (answer) showErrors(answer.errors);

  // An error that appears while the mouse is pressed would move the button away from under it, and
  // the browser would not count the click. So a field that is left waits until the mouse is released.
  let released = Promise.resolve();
  function press() {
    const { promise, resolve } = Promise.withResolvers<void>();
    released = promise;
    const pressed = new AbortController();
    const release = () => {
      pressed.abort();
      // Later, because the click comes after the release.
      setTimeout(resolve);
    };
    window.addEventListener("pointerup", release, pressed);
    window.addEventListener("pointercancel", release, pressed);
  }

  // Always the same objects, with getters. Svelte resets what a component keeps for itself, such as
  // its input, when an object that is spread into it is replaced.
  type Control = { busy: boolean; errors: string[]; onblur: () => void };
  const controls = Object.fromEntries<Control>(
    names.map((name) => [
      name,
      {
        get busy() {
          return busy;
        },
        get errors() {
          const meta = read().fieldMeta[name as never] as { errors: string[] } | undefined;
          return meta?.errors ?? [];
        },
        onblur: () => released.then(() => void api.validateField(name as never, "blur")),
      },
    ]),
  ) as Record<keyof Values, Control>;

  /** Shows why the form was not accepted. The focus moves only when a field is wrong. */
  async function fail(why: Pick<FailedForm, "code" | "message">, form: HTMLFormElement) {
    failure = { code: why.code, message: why.message };
    busy = false;
    await tick();
    // The visitor has gone to another page, which this does not belong to.
    if (!form.isConnected) return;
    form.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    // The errors of the field with the focus are read anyway.
    live.announcement = why.code === "validation_failed" ? "" : why.message;
  }

  /**
   * After an answer without a redirect. SvelteKit has taken the focus away, so it goes back to where
   * it was, or to the heading when the page shows something else instead of the form.
   */
  async function finish(focused: Element | null, form: HTMLFormElement) {
    await tick();
    const target = form.isConnected ? focused : document.querySelector("h1");
    (target as HTMLElement | null)?.focus();
    live.announcement = doneText;
  }

  const submit: SubmitFunction = async ({ cancel, formElement }) => {
    // Enter in a field sends a form even while its button is busy.
    if (busy || api.state.isSubmitting) return cancel();
    await api.handleSubmit();
    if (!api.state.isValid) {
      cancel();
      const code = "validation_failed";
      return fail({ code, message: getErrorMessage({ code }) }, formElement);
    }

    busy = true;
    failure = undefined;
    live.announcement = busyText;
    return async ({ result, update }) => {
      if (result.type === "error") {
        // Not the error page, because it would lose what was typed.
        const code = result.error.code ?? "internal_error";
        return fail({ code, message: failedText ?? getErrorMessage({ code }) }, formElement);
      }
      // Before the update, which shows the next page.
      if (result.type === "redirect" && loggedInAfter !== undefined) {
        sessionLink.set(loggedInAfter);
      }
      const focused = result.type === "success" ? document.activeElement : null;
      // The answer has all that changed, so the data of the page is not loaded again.
      await update({ reset: false, refreshAll: false });
      busy = false;
      if (result.type === "success") return finish(focused, formElement);
      if (result.type !== "failure") return;
      const answered = result.data as unknown as FailedForm;
      // Only what the server sent back, which is never the password.
      api.reset({ ...values, ...answered.values });
      showErrors(answered.errors);
      await fail(answered, formElement);
    };
  };

  const enhanced = enhance(submit);
  const send: Attachment<HTMLFormElement> = (element) => {
    window.addEventListener("pointerdown", press);
    const stop = enhanced(element);
    return () => {
      window.removeEventListener("pointerdown", press);
      stop?.();
    };
  };

  return {
    /** TanStack's own form. */
    api,
    /** What is in the fields: `bind:value={form.values.email}`. */
    values: current,
    /** What the control of a field also needs: `{...form.controls.email}`. */
    controls,
    /** For the form element, which also needs `method="POST"` and `novalidate`. */
    send,
    /** Whether the form is sent now. */
    get busy() {
      return busy;
    },
    /** Why the last try failed, until the next one. */
    get failure() {
      return failure;
    },
  };
}
