/**
 * For a click on a control that keeps the focus while something is sent, so it is not `disabled`.
 * While busy, the browser does nothing either: it sends no form and changes no checkbox.
 */
export function unlessBusy(busy: boolean, event: Event, action?: () => void): void {
  if (busy) event.preventDefault();
  else action?.();
}

/** Calls `action` before anything else hears that the form is sent. Returns how to stop that. */
export function beforeSend(form: EventTarget, action: () => void): () => void {
  form.addEventListener("submit", action, { capture: true });
  return () => form.removeEventListener("submit", action, { capture: true });
}
