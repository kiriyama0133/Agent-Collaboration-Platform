# Style Guide: `polish-antipatterns` (Refinement & Visual Audit Checklist)

*Distilled from Impeccable `polish` + `craft-floor` & Anthropic `frontend-design` Self-Critique.*

Run this checklist during **`design_refine`** after `pencil_check_layout` and `pencil_export_asset({ format: "png" })`:

## Anti-Patterns to Eliminate Immediately
1. **Card Soup / Nested Boxes**: never wrap cards inside cards inside cards. Remove redundant outer borders and let whitespace + alignment group related items.
2. **Generic AI Chrome**: remove decorative ALL-CAPS eyebrows above every title, remove unnecessary `01 / 02 / 03` numbering on non-sequential items, remove `→` appended to every CTA.
3. **Uncontrolled Color Noise**: eliminate high-saturation rainbow fills. Every fill/stroke should map cleanly to `$bg`, `$surface`, `$surface-muted`, `$border`, `$primary`, `$foreground`, `$muted-foreground`, or `$destructive`.
4. **Detached Floating Elements**: any text/icon sitting visually over a Frame MUST have `parentId` set to that Frame.
5. **Cramped Text & Clipping**: ensure every text box has enough width/height for its copy with breathing room (at least `1.35x` fontSize per line).

## Final Polish Pass ("Remove One Accessory")
- Verify primary CTA has the clearest contrast on the canvas.
- Check alignment across edges and consistent `padding` / `itemSpacing` rhythm.
- Simplify any noisy section before delivering the final canvas.
