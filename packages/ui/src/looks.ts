/** Everything that takes focus has this ring around it, with a gap. */
export const focusRing =
  "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring";

/** The shape of a button, also for a link that looks like one. Below `sm` it fills the width. */
export const buttonShape = [
  "inline-grid min-h-11 w-full min-w-0 items-center rounded-lg border px-4 py-2 text-center font-semibold wrap-anywhere sm:w-auto",
  focusRing,
];

/** An icon and a text beside each other. All contents of one button share the same place. */
export const buttonContent =
  "col-start-1 row-start-1 inline-flex items-center justify-center gap-2 [&_svg]:size-5 [&_svg]:shrink-0";

/**
 * The main action, one beside it with less weight, and one that deletes. The last has a thicker
 * border, and its content takes back that pixel on each side, so that all have the same size.
 */
export const buttonLooks = {
  main: "border-transparent bg-primary text-primary-foreground hover:bg-primary/90 active:bg-primary/85",
  second: "border-input bg-card text-card-foreground hover:bg-muted active:bg-secondary",
  destructive:
    "border-2 border-destructive bg-card text-destructive hover:bg-destructive/10 active:bg-destructive/20 *:-m-px",
};
