# Style Guide: `editorial-showcase` (Brand Hero, Landing & Marketing Page)

*Distilled from Anthropic `frontend-design` & Impeccable Persuade/Experience Modes.*

## Visual Direction
- **Distinctive point of view**: commit to ONE memorable visual anchor (a bold typographic hero, a focal product visual, or an asymmetric split composition). Keep everything around it quiet and disciplined.
- **Anti-slop mandate**: reject generic AI clichés — no default purple-blue gradient wash, no 3-column identical SaaS card grid with soft gray shadows, no ALL-CAPS tracked eyebrow above every heading, no random single-word colored highlights in headlines, no `→` on every button.

## Color & Hierarchy Rules
- Dominant neutral ground (`$bg` or deep contrast surface) covering 70%+ of the canvas.
- Crisp foreground ink (`$foreground`) for high-contrast display typography; muted secondary copy (`$muted-foreground`).
- **One sharp accent (`$primary`)** spent in one focal place (primary CTA or hero visual anchor) — never scattered evenly across every box.

## Layout & Spatial Rhythm
- Asymmetric or strong grid composition with generous negative space (`padding: 32–48`, section `itemSpacing: 24–32`).
- Use **Auto Layout** (`VERTICAL` page stack → `HORIZONTAL` split hero / feature bands) so alignment stays exact.
- Keep line lengths readable (short punchy headline + 1–2 line subtitle, never walls of text).

## Typography
- Strong scale contrast: Hero headline `32–44px`, Section title `22–28px`, Lead copy `15–16px`, CTA label `13–14px`.
- Copy must be concrete and product-specific — never generic filler like "Supercharge your workflow with AI".
