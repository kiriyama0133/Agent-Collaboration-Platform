# OpenPencil Design Tools 插件包

基于 `@kiriyama-agent/tool-sdk` 封装的 OpenPencil 画布工具与 Skill 插件包，支持直接拖拽到桌面端「工具中心」安装。

## 包含内容
- **`manifest.json`**：标准工具 + Skill 契约声明。
- **`tools`（5 个高阶聚合工具）**：
  - `pencil_list_canvases`：列出所有本地 OpenPencil 画布实例。
  - `pencil_inspect_canvas`：读取当前或指定画布的节点树、尺寸与选中图层。
  - `pencil_upsert_nodes`：在画布上创建或修改矩形、圆形、Frame、文本、SVG 矢量路径节点。
  - `pencil_delete_nodes`：删除指定节点。
  - `pencil_export_asset`：导出指定节点或整张画布为 SVG 源码或 PNG 多模态图片。
- **`skills/openpencil-design/SKILL.md`**：按需披露（`on-demand`）的设计与导出操作手册。
- **`index.ts`**：完整 `@kiriyama-agent/tool-sdk` (`defineTool` + `definePlugin` + Zod) 实现，通过 `globalThis[Symbol.for('@agent/openpencil/bridge')]` 与 `remote-Design` 微前端活画布实时互通。
