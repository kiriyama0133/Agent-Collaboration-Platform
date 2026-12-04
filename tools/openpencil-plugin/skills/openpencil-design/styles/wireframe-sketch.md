# Style Guide: `wireframe-sketch` (Low-Fidelity Wireframe & Architecture Diagram)

*Optimized for rapid structural iteration, user flows, and system diagrams.*

## Visual Direction
- **Structure over decoration**: communicate layout zones, hierarchy, and relationships without premature color styling.
- Use clean monochrome neutrality so reviewers focus on information architecture and user flow.

## Color & Token Rules
- Canvas / outer frames: `$bg` or `$surface` with `stroke: "$border"`, `strokeWidth: 1.5`
- Placeholder blocks / media zones / secondary boxes: `$surface-muted` with `stroke: "$border"`
- Labels & annotations: `$foreground` (primary nodes) and `$muted-foreground` (notes/captions)
- Reserve `$primary` ONLY for highlighting the primary user path or active focus node.

## Spacing & Structure
- Use **Auto Layout** (`VERTICAL` / `HORIZONTAL`) for page wireframes (`padding: 16`, `itemSpacing: 12`).
- For flowcharts / architecture diagrams, align nodes on a clean integer grid (multiples of `20px`) with consistent box sizes (`160x64` or `180x72`, `radius: 8`).
- Label every container clearly by functional role (`Header`, `Nav Rail`, `Main List`, `Action Bar`) rather than generic `Rectangle 1`.
