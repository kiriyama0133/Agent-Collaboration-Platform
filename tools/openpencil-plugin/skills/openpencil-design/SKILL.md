# OpenPencil Design Skill (Index + 3-Stage Workflow)

## Mandatory Rule: Load Style On Demand First
Before drawing any complete UI, call **`pencil_get_style_guide(styleKey)`** once for the matching style below (cached per session).

| `styleKey` | When to use |
|---|---|
| `saas-clean` | Enterprise SaaS, forms, settings, cards, collaboration pages |
| `dense-workbench` | Dashboards, IDEs, studios, data tables, high-density consoles |
| `editorial-showcase` | Brand hero sections, landing pages, marketing showcases, icons |
| `wireframe-sketch` | Low-fidelity wireframes, flowcharts, system architecture diagrams |
| `polish-antipatterns` | Optional refinement checklist during `design_refine` stage |

## 3-Stage Workflow & Core Disciplines
1. **`design_skeleton`**: Call `pencil_inspect_canvas`, `pencil_get_tokens`, and `pencil_get_style_guide(styleKey)`. Build outer/section Frames with Auto Layout (`layoutMode`, `itemSpacing`, `padding`).
2. **`design_content`**: Use `pencil_measure_text` before sizing tight buttons/labels. Nest children with strict **`parentId`** (`coordinateSpace: "local"` default) and `$variableName` tokens. Inspect returned read-back receipts & `warnings[]` after every `pencil_upsert_nodes`.
3. **`design_refine`**: Call **`pencil_check_layout(minSeverity: "warning")`** to fix real layout issues, then **`pencil_render_preview()`** (omit `nodeId` for full canvas, or pass a card `nodeId` to zoom in) to visually verify and refine.
