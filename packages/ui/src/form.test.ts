import { expect, it, vi } from "vite-plus/test";
import { beforeSend, unlessBusy } from "./form.ts";

it("lets a click pass at rest", () => {
  const click = new Event("click", { cancelable: true });
  const action = vi.fn<() => void>();
  unlessBusy(false, click, action);
  expect(action).toHaveBeenCalledOnce();
  expect(click.defaultPrevented).toBe(false);
});

it("stops a click while busy, also what the browser would do", () => {
  const click = new Event("click", { cancelable: true });
  const action = vi.fn<() => void>();
  unlessBusy(true, click, action);
  expect(action).not.toHaveBeenCalled();
  expect(click.defaultPrevented).toBe(true);
});

it("needs no action", () => {
  expect(() => unlessBusy(false, new Event("click"))).not.toThrow();
});

it("acts when a form is sent, until it is stopped", () => {
  const form = new EventTarget();
  const action = vi.fn<() => void>();
  const stop = beforeSend(form, action);
  form.dispatchEvent(new Event("submit"));
  expect(action).toHaveBeenCalledOnce();

  stop();
  form.dispatchEvent(new Event("submit"));
  expect(action).toHaveBeenCalledOnce();
});
