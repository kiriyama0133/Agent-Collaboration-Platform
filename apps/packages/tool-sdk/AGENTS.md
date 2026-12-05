# `@kiriyama-agent/tool-sdk` Development Guidelines / 插件 SDK 开发规范

## 1. Positioning & Single Source of Truth / 定位与单一事实来源
- **[EN]** `@kiriyama-agent/tool-sdk` is the **only** contract for authoring first-party and third-party tool/skill plugins in this platform. Every plugin lives as an independent package (e.g. `tools/openpencil-plugin/`), exporting a `DefinedToolPlugin` via `definePlugin(...)` and a matching `manifest.json`.
- **[CN]** `@kiriyama-agent/tool-sdk` 是本平台编写官方与第三方工具/技能插件的**唯一契约**。每个插件必须作为独立目录存在（如 `tools/openpencil-plugin/`），通过 `definePlugin(...)` 导出 `DefinedToolPlugin` 并附带匹配的 `manifest.json`。
- **[EN]** **Never duplicate tool definitions inside micro-apps.** Micro-apps (such as `remote-Design` or `remote-Agent`) may only expose a runtime capability bridge (e.g. via `Symbol.for(...)`) and adapt the plugin into `@agent/tools`'s `toolRegistry` using `adaptSdkPluginToToolProvider(plugin)` — or let the host dynamically hot-load it via `syncInstalledPluginsToRegistry()`.
- **[CN]** **严禁在微应用内部重复编写工具定义。** 微应用（如 `remote-Design`、`remote-Agent`）只负责暴露运行时能力桥（如 `Symbol.for(...)`），工具定义必须统一写在插件目录中，通过 `adaptSdkPluginToToolProvider(plugin)` 静态适配，或由宿主通过 `syncInstalledPluginsToRegistry()` 动态热装载。

---

## 2. Two-Dimensional Access Control (`platforms` × `appIds`) / 二维权限与分流契约
Every plugin and tool MUST explicitly declare where it can run and which micro-app clients can see/invoke it. `@agent/tools` (`ToolRegistry.isToolAllowed`) and Desktop IPC (`plugins.invokeTool`) strictly enforce both dimensions.

### 2.1 Host Platform (`platforms`) / 宿主平台约束
- Allowed values: `'desktop' | 'browser'`.
- `['desktop']`: Desktop shell only (mandatory for `runtime: 'node'` plugins that require local FS, OS processes, or native modules).
- `['browser']`: Web browser only.
- `['desktop', 'browser']`: Cross-platform (typical for `runtime: 'browser'` plugins operating on Web APIs / DOM / Canvas bridges).
- **Rule**: Per-tool `platforms` overrides plugin-level `platforms`; when omitted, the tool inherits plugin-level `platforms`.

### 2.2 Target Micro-App Clients (`appIds`) / 微前端客户端分流约束
- Built-in client IDs (`MICRO_APP_IDS` in `@agent/tools`):
  - `remote-chat` — General Chat
  - `remote-agent` — Coding / Workspace Agent
  - `remote-design` — OpenPencil Design Studio
  - `remote-tools` — Tools & Plugin Marketplace
  - `remote-workflow` — Workflow Editor
  - `remote-knowledge` — Knowledge Base
  - `'*'` — Global (all micro-apps, for general-purpose utility plugins)
  - Custom string IDs are supported for future micro-apps.
- **Strict Read/Write Isolation / 严格读写隔离原则**:
  - **[EN]** Never expose authoring/mutating tools of one domain app to another app. Set the plugin-level `appIds` to the owning app (e.g. `['remote-design']`) and explicitly widen **only** read-only handoff tools at the tool level (e.g. `appIds: ['remote-design', 'remote-agent']`).
  - **[CN]** 严禁把某领域微应用的写入/编辑类工具泄漏到其他微应用。插件级 `appIds` 应收敛到归属应用（如 `['remote-design']`），仅对**只读交付类工具**在单工具级显式放宽（如 `appIds: ['remote-design', 'remote-agent']`）。

---

## 3. Runtime Model (`node` vs `browser`) / 运行时规范

| Aspect | `runtime: 'node'` | `runtime: 'browser'` |
| --- | --- | --- |
| **Execution Environment** | Electron / Desktop main process (`apps/desktop/src/main/plugins.ts`) | Browser / Renderer process (`@agent/tools` `installedPlugins.ts` or `adaptSdkPluginToToolProvider`) |
| **Entry Format** | Single-file CJS bundle (`tools/*.cjs`), path declared in `manifest.tools[].file` | ESM module exporting `default` `DefinedToolPlugin` (or `tools[]`) |
| **Platform Constraint** | Must include `'desktop'` only (`platforms: ['desktop']`) | `['desktop', 'browser']` or `['browser']` |
| **Logging** | **MUST** use `context.logger` (`stderr`). **`console.log` is strictly forbidden** (corrupts stdio/IPC). | Use `context.logger` (never spam unhandled console noise). |
| **Security & Limits** | Entry path is strictly confined inside the plugin directory (no `..` traversal); 60s `AbortSignal` timeout; `require.cache` cleared per invocation. | Must respect `context.signal` and never access `localStorage` directly inside shared services. |

---

## 4. Defining Tools & Schemas / 工具定义与参数规范
1. **Single Zod Schema**: Always use `defineTool({ name, description, platforms?, appIds?, parameters, execute })`. The Zod `z.object(...).strict()` schema is the single source of truth for TypeScript inference, runtime `safeParse` validation, and LLM JSON Schema (`zodToToolJsonSchema` strips `$schema`).
2. **Naming**: Use `snake_case` with a clear domain prefix (e.g. `pencil_get_design_bundle`, `git_status`), unique across the registry.
3. **Structured Return Values**:
   - Plain text: return `string` (auto-normalized to `{ content }`).
   - Multimodal images (screenshots / previews): return `{ content, images: [{ name, mediaType, dataUrl, size }] }`. **Never** embed raw base64 image data inside `content`.
   - File diffs (UI-only): return `{ content, change: { path, before, after } }`.
4. **Token Efficiency**: Use compact `JSON.stringify(data)` (no indentation) for large trees/bundles/node arrays.
5. **Fail Loudly, Return Receipts**:
   - Never silently fall back to a default target when an explicit ID (`canvasId`, `parentId`, `filePath`) is invalid — throw a clear error with a machine-readable code (e.g. `canvas_not_found`).
   - Mutating tools should return real post-mutation read-back receipts + `warnings[]` so the LLM can verify outcomes without extra round-trips.

---

## 5. Skills & Progressive Disclosure / 技能文档渐进式披露
- Plugins may bundle Markdown playbooks under `skills/<skill-name>/SKILL.md` and declare them in `manifest.skills`.
- **`mode: 'on-demand'` (Default / Recommended)**: Only `name` + `description` are injected into the system prompt; the full `SKILL.md` is loaded only when triggered. Keep `SKILL.md` concise and split heavy reference docs into sub-files loaded on demand.
- **`mode: 'always'`**: Reserved for ultra-short invariants only (subject to host length truncation).

---

## 6. Plugin GUID & Prerequisite Dependencies / 插件 GUID 与前置依赖契约
- **`guid` (RFC 4122 UUID)**: Every plugin carries a `guid` (`definePlugin` auto-generates a deterministic UUIDv5 via `generatePluginGuid(id, version)`, and `kiriyama-pack-plugin` always writes `guid` into `manifest.json`; pass `--random-guid` if a fresh random UUID per build is required). Different `id` or `version` always produces a different GUID, preventing wrong-plugin or wrong-version references.
- **`dependencies`**: Plugins that depend on another plugin MUST declare `{ id, guid, name?, version? }` in `manifest.dependencies`.
  - `remote-Tools` checks `dependencies` on install / enable / disable / uninstall and alerts the user via Toast with the exact prerequisite **`id` and `GUID`** (including GUID mismatch details).
  - `@agent/tools` (`syncInstalledPluginsToRegistry`) skips registering any plugin whose prerequisite is missing, disabled, or has a mismatched `guid`.

---

## 7. Packaging into `.dist/` / 插件打包脚本
- `@kiriyama-agent/tool-sdk` ships the official CLI script `kiriyama-pack-plugin` (`apps/packages/tool-sdk/scripts/pack-plugin.mjs`).
- Usage:
  ```bash
  kiriyama-pack-plugin --entry ./src/plugin.ts --out ./.dist --name <folderName>
  ```
- Output layout (directly installable by dragging into Desktop `remote-Tools`):
  ```text
  .dist/<folderName>/
  ├── manifest.json       # Validated by parsePluginManifest(...)
  ├── icon.svg            # Copied if manifest.icon exists
  ├── tools/index.cjs     # runtime="node": single-file CJS bundle
  ├── index.js            # runtime="browser": single-file ESM bundle
  └── skills/**           # Copied if manifest.skills[].file exists
  ```

---

## 8. Manifest & Verification Checklist / 发布与校验清单
Before shipping or updating any plugin:
1. Validate `manifest.json` against `parsePluginManifest(...)` (at least one `tool` or `skill`, valid `platforms` and `appIds`, matching `name` / `parameters` with `index.ts`).
2. Ensure no hardcoded credentials, ports, or environment-specific URLs exist in plugin code — declare user-configurable fields in `manifest.config` (`string` | `number` | `boolean` | `secret`) and read them from `context.config`.
3. Verify hot-plug lifecycle in Desktop/Web: installing/enabling registers tools into `toolRegistry` only for allowed `platforms` × `appIds`; disabling/uninstalling immediately unregisters them.
4. Run workspace `pnpm run lint` (`oxlint --deny-warnings`) and `typecheck` with zero warnings and zero errors.
