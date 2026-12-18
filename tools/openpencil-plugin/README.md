# OpenPencil Design Tools 统一插件包

基于 `@kiriyama-agent/plugin-tool` 构建的 OpenPencil 设计工具、Skill 与微应用 Vue SFC UI 扩展统一插件包，支持直接将打包产物（`.dist/openpencil-studio` 或 `.zip`）拖拽至「工具中心 -> 扩展插件」安装。

## 包含能力
- **工具注入（25 个 `pencil_*` 工具）**：
  - 面向 `remote-design` 注入完整画布创建、局部 PATCH 更新（`pencil_update_nodes`）、内置离线 Iconify 矢量图标检索与批量插入（`pencil_search_icons` / `pencil_insert_icons`，内置离线 `@iconify-json/guidance` 360 枚图标并兼容 Iconify 全库）、条件投影查询（`pencil_query_nodes`）、原生文本排版与 Auto Layout `FIXED/HUG/FILL`、子树选择性克隆、布局审计及导出工具；
  - 面向 `remote-agent` 仅按 `appIds` 分流注入只读交付工具（`pencil_list_canvases`、`pencil_query_nodes`、`pencil_inspect_canvas`、`pencil_get_design_bundle`、`pencil_get_node`、`pencil_get_tokens`、`pencil_search_icons`、`pencil_export_asset`）。
- **Vue 3 SFC UI 插槽扩展（`ui/AgentCanvasPicker.vue`）**：
  - 直接使用标准 `.vue` 单文件组件（`<script setup lang="ts">` + `<template>` + `<style scoped>`）编写，由 `kiriyama-pack-plugin` 内置的 `@vue/compiler-sfc` 自动编译；
  - 挂载至 `remote-agent` 聊天输入框的 `composer:toolbar` 插槽，提供画布选择弹窗与实时 PNG 预览附图注入。
- **按需技能与风格规范（`skills/openpencil-design/`）**：
  - 包含 `SKILL.md` 与 5 套内置设计风格规范（`saas-clean`、`dense-workbench`、`editorial-showcase`、`wireframe-sketch`、`polish-antipatterns`）。
