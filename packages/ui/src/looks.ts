/** Everything that takes focus has this ring around it, with a gap. */
export const focusRing =
  "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring";

/**
 * The shape of a button, also for a link that looks like one. Below `sm` it fills the width.
 *
 * The slant is drawn behind the text, so that the button stays a rectangle: its focus ring is one,
 * and nothing is clipped. The border of the shape, transparent where it is not seen, shows the shape
 * when the visitor's own colours replace the fill. The slant grows with the height, so a tall button,
 * with wrapped text, trims its corners instead of widening the page.
 */
export const buttonShape = [
  "relative isolate inline-grid overflow-x-clip w-full min-w-0 items-center rounded-sm px-3 py-2 text-center font-heading font-extrabold uppercase italic wrap-anywhere sm:w-auto sm:px-6",
  "before:absolute before:inset-x-2 before:inset-y-0 before:-z-10 before:-skew-x-16 before:rounded-sm before:border",
  focusRing,
];

/** `small` is for the skip link, which lies over the header. */
export const buttonSizes = { normal: "min-h-14 text-2xl sm:min-w-65", small: "min-h-11 text-lg" };

/**
 * An icon and a text beside each other, or the icon above a text that needs the whole width. All
 * contents of one button share the same place.
 */
export const buttonContent =
  "col-start-1 row-start-1 inline-flex flex-wrap items-center justify-center gap-2 [&_svg]:size-5 [&_svg]:shrink-0";

/**
 * The main action, one beside it with less weight, and one that deletes, filled in the colour of
 * errors. Its thicker border is seen only when the visitor's own colours replace the fill. Each sets the colour of its border, also when it is transparent: with two on one shape, the
 * stylesheet's order would decide which wins.
 */
export const buttonLooks = {
  main: "text-primary-foreground before:border-transparent before:bg-primary hover:before:bg-primary/90 active:before:bg-primary/85",
  second:
    "text-foreground before:border-input-strong hover:before:bg-muted active:before:bg-secondary",
  destructive:
    "text-primary-foreground before:border-2 before:border-transparent before:bg-destructive hover:before:bg-destructive/90 active:before:bg-destructive/85",
};
