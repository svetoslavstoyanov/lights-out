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

/** The main action, and one beside it with less weight. */
export const buttonLooks = {
  main: "border-transparent bg-primary text-primary-foreground hover:bg-primary/85 active:bg-primary/75",
  second: "border-input bg-card text-card-foreground hover:bg-muted active:bg-secondary",
};
