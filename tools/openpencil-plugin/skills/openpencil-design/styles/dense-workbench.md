# Style Guide: `dense-workbench` (High-Density Studio, Dashboard & Console)

*Distilled from Impeccable Operate Mode & Developer Workbench Standards.*

## Visual Direction
- **Scanability & information density**: designed for users actively operating a tool (IDE, analytics dashboard, workflow console, admin table). Chrome recedes so data and controls lead.
- **Flat structural separation**: divide panes with `1px` `$border` lines and subtle surface shifts (`$bg` vs `$surface` vs `$surface-muted`) instead of floating cards with thick margins.

## Color & Token Rules
- Canvas / rail base: `$bg` or `$surface`
- Interactive rows / inputs / chips: `$surface-muted`
- Borders / gridlines: `$border` (`strokeWidth: 1`)
- Active tool / primary CTA: `$primary` + `$primary-foreground`
- Primary values: `$foreground`; axis labels & secondary keys: `$muted-foreground`
- Limit saturated colors strictly to status indicators (`$primary`, `$destructive`, semantic status dots).

## Spacing & Radius Scale
- Compact 4px rhythm: toolbar height `32–36px`, list rows `28–32px`, panel padding `12px`, `itemSpacing: 6` or `8`.
- Tight radii: `4–6px` for buttons/inputs/pills, `8px` for panels.
- Use `layoutMode: "HORIZONTAL"` for toolbars/table rows and `"VERTICAL"` for sidebars/inspectors.

## Typography & Data Hierarchy
- Panel headers: `11–12px` medium; Body / table cells: `12–13px`; KPI numbers: `20–24px` bold with aligned baselines.
- Keep labels concise (1–2 words); never wrap a 2-word metric inside 3 layers of nested cards.
- Align numeric columns cleanly and keep generous breathing room around charts/tables so rows never collide.
