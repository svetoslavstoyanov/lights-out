# Contract: the look

The boards show the pages, and the spec wins over them. This file holds what several tasks must agree on.

## Colours

Read from the boards on 2027-01-02. The designer confirms each in Penpot, may add names, and the contrast test covers every pair in use. Checked on 2027-01-02: every text colour has at least 5.5:1 on all three dark surfaces, and the borders of controls at least 3.5:1. `border` is for decoration only, never the only edge of a control.

| Token | Value | Use |
|---|---|---|
| `background` | `#0f1014` | page |
| `card` | `#191a20` | header, footer, cards |
| `field` | `#17181d` | inside fields |
| `foreground` | `#f4f4f6` | text, focus ring |
| `muted-foreground` | `#b9bac3` | hints |
| `primary` / `primary-foreground` | `#ff5a36` / `#14100f` | buttons, stripes, mark |
| `link` | `#ff8a6e` | links |
| `input` | `#6f717c`, `#8a8c97` | borders of controls |
| `border` | `#34343a` | lines |
| `destructive`, `success`, `warning` | `#ff8f87`, `#84e2ab`, `#f8cc70` | messages |
| their surfaces | `#2a1618`, `#13251d`, `#2a2314` | message backgrounds |
| `start-light` | `#e8212e` | start lights only, never text |

Also: `field-disabled` (`#22232a`), `secondary` (`#34343a`, busy button) and `muted` (`#29292d`, disabled button). `input-strong` is the second `input` value. `ring` is `foreground`.

## Text

- Four faces only: Inter 400 (body) and 700 (bold, links that stand alone, errors); Roboto Condensed 600 (labels, small headings, header link) and 800 italic (titles, buttons, product name).
- The boards show Barlow fonts. The human replaced them after story 1 ([research.md](../research.md) section 1).
- Where a board shows another weight, the nearest of these is used.
- Numbers and lap times (`font-number`) are upright Roboto Condensed 600, whose digits have equal widths.
- Capitals only through CSS (FR-005).

## Shared parts

| Part | Rules |
|---|---|
| Header | Start lights, name and the line "Practice. Qualify. Race." (new message `layout_tagline`) at every width. On two-part pages from `lg`, only the link shows; the part beside the form has the rest |
| Two parts | From `lg`: lights, name and tagline beside the form, with the slanted stripe. Below: one column with the normal header |
| Title | Stripe behind the text; wraps without overlap |
| Button | Slanted shape, focus ring as a rectangle; busy and disabled as on the board. Below `sm` less space at the sides, and an icon that does not fit beside its text goes above it |
| Error | "!" icon, bold and underlined; a link inside has the normal text colour |
| Messages | Own icon each, centred; bar at the left and own surface |
| Decoration | `aria-hidden`, no animation |
| Start lights | As on the boards: five columns of two lamps, in `start-light` |
| Favicon (today's mark) | Four lights, one out, in `primary` |

Props of existing components stay, so that pages and their tests keep working.
