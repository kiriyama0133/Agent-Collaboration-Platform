# OpenPencil Design Skill (Index + Atomic Workflow)

## Mandatory Rule: Load Style On Demand First
Before drawing any complete UI, call **`pencil_get_style_guide(styleKey)`** once for the matching style below (cached per session).

| `styleKey` | When to use |
|---|---|
| `saas-clean` | Enterprise SaaS, forms, settings, cards, collaboration pages |
| `dense-workbench` | Dashboards, IDEs, studios, data tables, high-density consoles |
| `editorial-showcase` | Brand hero sections, landing pages, marketing showcases, icons |
| `wireframe-sketch` | Low-fidelity wireframes, flowcharts, system architecture diagrams |
| `polish-antipatterns` | Optional refinement checklist during `design_refine` stage |

## High-Efficiency Tool Primitives
- **Read without bloat**: Use **`pencil_query_nodes({ filter: { ancestorId, types, namePattern, textPattern }, fields })`** to query exact IDs/text/bounds instead of full-page dumps.
- **Explicit Create vs PATCH**:
  - **`pencil_create_nodes`**: Pass `tempId` on parent containers so children in the same batch can reference `parentId: tempId`; inspect returned `idMap` for real persisted IDs. Defaults to compact `responseMode: "summary"`. Pass `dryRun: true` to rehearse complex layouts before committing.
  - **`pencil_update_nodes`**: True **PATCH** by real `id` — omit unchanged fields, pass `null` to clear optional properties (`fill`, `stroke`, `radius`, `lineHeight`, `layoutMode`, `padding`).
  - **`pencil_reparent_nodes`** & **`pencil_duplicate_node({ keepNames, excludeNames })`**: Move layers or clone a page shell selectively without recreating or deleting subtrees.
- **Native Typography & Auto Layout Sizing (No manual right-edge math)**:
  - Use `fontWeight` (`400`–`700`), `textAlign` (`"LEFT" | "CENTER" | "RIGHT"`), `verticalAlign`, `lineHeight`, `letterSpacing`, `textAutoResize`, `widthSizing` / `heightSizing` (`"FIXED" | "HUG" | "FILL"`), and `layoutGrow: 1` directly on nodes. Only use **`pencil_measure_texts`** (batch) when custom pixel geometry is strictly required.
- **Real Vector Icons via Bundled Iconify (`guidance:*` offline + Iconify ecosystem)**:
  - Never fake UI icons with crude circles/rectangles or guessed SVG paths. Call **`pencil_search_icons({ queries: ["bell", "arrow", "user"] })`** once in batch (built-in offline `guidance:*` has 360 crisp 24px vector icons in 0ms; online sets like `lucide:*`, `tabler:*`, `mdi:*` also work when connected), then batch-place them into buttons, nav items, badges, or cards via **`pencil_insert_icons({ icons: [{ icon: "guidance:...", parentId, size: 18, color: "$primary" }] })`**.
- **Verify & Refine**: Call **`pencil_check_layout(minSeverity: "warning")`** (chart `path` overlays are auto-exempted; use `ignoreNodeIds` if needed), then **`pencil_render_preview()`** to visually verify.
