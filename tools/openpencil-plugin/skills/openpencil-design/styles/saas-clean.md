# Style Guide: `saas-clean` (Modern SaaS & Collaboration UI)

*Distilled from Vercel Web Interface Guidelines & Impeccable Operate Mode.*

## Visual Direction
- **Restraint & clarity first**: crisp hairline borders (`1px`, `$border`), quiet neutral surfaces (`$bg` → `$surface` → `$surface-muted`), and one purposeful accent (`$primary`) reserved for primary CTAs and active states.
- **No decorative clutter**: avoid heavy drop shadows, neon glows, or full-bleed rainbow gradients. Depth comes from subtle surface elevation and `1px` borders.

## Color & Token Rules
- Page background: `$bg`
- Primary cards / panels: `$surface` with `stroke: "$border"`, `strokeWidth: 1`
- Secondary insets / badges / inputs: `$surface-muted`
- Primary action / active tab: `$primary` fill + `$primary-foreground` text
- Headings & primary copy: `$foreground`; secondary labels & metadata: `$muted-foreground`
- Error / danger badges: `$destructive`

## Spacing & Radius Scale
- **Auto Layout mandatory** on every container (`layoutMode: "VERTICAL"` or `"HORIZONTAL"`).
- Consistent 4px/8px rhythm: `padding: 16` or `20` for cards, `24` for page sections; `itemSpacing: 8` (tight), `12` (default), `16` (section gap).
- Radius hierarchy: `6` for badges/inputs, `8` for buttons, `12` for cards, `16` for modals/hero frames. Never put the same radius on every nested box.

## Typography & Copy
- Page title: `20–24px`, Section title: `15–16px`, Body: `13–14px`, Metadata/Badge: `11–12px`.
- Use sentence case, active verbs ("Save changes", "Create project"), ellipsis `…` for loading/placeholders, and clear empty states.
- Never use ALL-CAPS eyebrow labels above every heading or append `→` to every button.
