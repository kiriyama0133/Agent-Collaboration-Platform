# OpenPencil Design Skill (Index + 3-Stage Workflow)

## Mandatory Rule: Load Style On Demand First
Before drawing any complete UI, call **`pencil_get_style_guide(styleKey)`** once for the matching style below (do not guess or draw blind; each key is cached per session).

| `styleKey` | When to use |
|---|---|
| `saas-clean` | Enterprise SaaS, forms, settings, cards, collaboration pages |
| `dense-workbench` | Dashboards, IDEs, studios, data tables, high-density consoles |
| `editorial-showcase` | Brand hero sections, landing pages, marketing showcases, icons |
| `wireframe-sketch` | Low-fidelity wireframes, flowcharts, system architecture diagrams |
| `polish-antipatterns` | Optional refinement checklist during `design_refine` stage |

## 3-Stage Workflow & Core Disciplines
1. **`design_skeleton`**: Call `pencil_inspect_canvas`, `pencil_get_tokens`, and `pencil_get_style_guide(styleKey)`. Build outer/section Frames with Auto Layout (`layoutMode`, `itemSpacing`, `padding`).
2. **`design_content`**: Populate sections using strict **`parentId`** nesting and `$variableName` semantic tokens (no raw rainbow hexes).
3. **`design_refine`**: Call **`pencil_check_layout`** to fix overflow/bounds/nesting, then **`pencil_export_asset({ format: "png" })`** (omit `nodeId` for full canvas) to visually inspect and refine.
