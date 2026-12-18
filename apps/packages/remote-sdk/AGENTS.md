# `@kiriyama-agent/remote-sdk` Development Guidelines / 动态微应用 SDK 开发规范

## 1. Positioning / 定位
- **[EN]** `@kiriyama-agent/remote-sdk` is the official contract and Vite + Vue build toolkit for authoring dynamically installable, OTA-updatable micro-frontend apps in Kiriyama Agent.
- **[CN]** `@kiriyama-agent/remote-sdk` 是本平台编写可动态安装、支持 OTA 空中更新的 Vite + Vue 扩展微应用的官方契约与构建套件。
- **[EN]** Remote micro-apps MUST NEVER import `host_app/*` or depend on host source code. All host interaction goes exclusively through `useRemoteHost()` (`RemoteHostContext`) and `@agent/app-state` / `@agent/tools` singletons.
- **[CN]** 微应用严禁导入 `host_app/*` 或反向依赖宿主源码。与宿主的所有交互统一通过 `useRemoteHost()`（`RemoteHostContext`）以及 `@agent/app-state`、`@agent/tools` 单例完成。

---

## 2. Manifest Contract (`app.manifest.ts` → `app.manifest.json`)
- Author `app.manifest.ts` with `defineRemoteApp(...)`:
  - `id`: unique micro-app ID (also used as `appId` in `@agent/tools` scoping).
  - `federationName`: valid JS identifier (`^[a-z][a-z0-9_]*$`) for Module Federation.
  - `guid`: RFC 4122 UUIDv5 auto-generated from `remote-app:${id}@${version}` (prevents wrong-app / wrong-version conflicts).
  - `hostApiVersion`: semver range (default `^1.0.0`) checked by Desktop / Host before activation.
  - `nav`:
    - `label`: plain string or locale map (`{ 'zh-CN': '...', en: '...' }`), plus optional `labelKey` for first-party apps.
    - `icon`: relative asset path (`'icon.svg'`), built-in Lucide icon (`'lucide:pen-tool'`), or `data:` URL. Monochrome SVGs should use `currentColor` for dark/active theme adaptation.
    - `section`: `'primary' | 'bottom'`, `order`: ascending number.
  - `exposes`: `{ app: './App', sidebar?: './Sidebar', navActions?: './NavActions', settings?: './Settings' }`.
  - `nativeModule`: optional C# / .NET 10 N-API assembly descriptor (`{ entry: 'native/dist/Maf.<App>.dll', ... }`) packaged automatically into the `.zip` archive by `kiriyama-pack-remote`.
  - `dependencies`: optional `@kiriyama-agent/plugin-tool` prerequisite plugins (`{ id, guid, name?, version? }`).

---

## 3. Shared State & Micro-App Isolated State (`@kiriyama-agent/remote-sdk/state`)
- **Shared Global State**: Consume host-owned global state (logged-in user, theme, locale, font size) via `useSharedState()` or `globalStore` from `@kiriyama-agent/remote-sdk` (backed by the `@agent/app-state` federation singleton). Never duplicate auth/theme/locale state inside a remote.
- **Micro-App Isolated State**: Define internal domain stores with `defineRemoteStore(appId, storeName, setup)`. Store IDs are automatically namespaced as `remote:<appId>:<storeName>` to prevent cross-app collisions on the shared Pinia singleton, and bound to the shared `pinia` instance so they work inside services/tool bridges too.
- **Automatic Cleanup**: On disable, uninstall, or OTA upgrade, the host invokes `disposeRemoteStores(appId)` to dispose all Pinia stores belonging to that micro-app.

---

## 4. Host Shell Slots & Controlled IPC Bridge (`RemoteHostContext`)
- Use `useRemoteHost()` inside `<App>` / `<Sidebar>` (gracefully returns `null` in standalone dev mode):
  - `registerSlotComponent('sidebar' | 'nav-actions' | 'titlebar-actions', Component)` → returns `dispose()` (slot UI and click actions are owned directly by the remote's own Vue component).
  - `registerDockWidget({ id, region, scope?, order?, component })` → mounts into the host's fixed-height top bar (`36px`: `top-left` / `top-center` / `top-right`) or bottom VS Code-style status bar (`28px`: `bottom-left` / `bottom-right`), supporting `'global'` (persistent across app switches) or `'active-app'` visibility; static `manifest.dockWidgets` enables cold-start persistent widgets without opening the remote first.
  - `registerSettingsSection({ id, label, icon?, order?, component })` → returns `dispose()` (or declare static `settingsTab` + `exposes.settings` in `app.manifest.ts` for lazy-loaded Settings tabs; use `<McpSettingsPanel :client="mafClient" :presets="..." />` from `@kiriyama-agent/remote-sdk/ui` for per-app Native MCP management).
  - `isActive`: reactive ref indicating whether this `<KeepAlive>`-cached micro-app is currently visible (pause global window shortcuts when deactivated).
  - `setNavBadge(badge)` / `setNavMeta({ label?, icon? })` — or wrap turn lifecycle in `createRemoteTaskReporter(host, { appLabel })` to automatically update `busy` / `warning` / `success` / `error` nav badges and emit cross-page completion Toasts.
  - `registerRemoteCapability(capabilityId, impl, { ownerAppId })` / `useCapability<T>(capabilityId)` → standardized same-process capability registry automatically cleaned up via `disposeRemoteCapabilities(appId)` on disable/uninstall.
  - `registerLifecycle({ onActivate, onBeforeDeactivate, onSidebarCollapsedChange })` → returns `dispose()`
  - `navigate(targetAppId, params)` / `notify(...)` / `openSettings(section?)`
- **Controlled Node.js / IPC Bridge (`host.ipc`)**:
  - Raw `ipcRenderer` is NEVER exposed to micro-apps.
  - Micro-apps declare required capabilities in `manifest.permissions` (`'native:invoke' | 'store:sqlite' | 'plugin:invoke' | 'storage:private' | 'dialog:open' | 'clipboard' | 'shell:open-external'`).
  - Heavy Node.js logic is delegated via `host.ipc.invokePluginTool(pluginId, toolName, args)` to a `runtime: 'node'` plugin declared in `manifest.dependencies`, executed inside an isolated `node:worker_threads` worker in the Electron main process.
- Every contribution is scoped to `appId` and automatically disposed by the host on disable, uninstall, or OTA reload.

---

## 5. Optional Unified UI (`@kiriyama-agent/remote-sdk/ui`) & Vite Styling Rules
- **Optional Design System**: Import unified platform components (`Button`, `Badge`, `Drawer`, `VirtualList`, `toaster`, etc.) from `@kiriyama-agent/remote-sdk/ui`. Because it is an isolated subpath export, remotes that prefer a custom UI kit or canvas engine simply omit this import with zero bundle overhead; remotes that use it automatically share the host's `@agent/design-system` singleton.
- Always use `defineRemoteViteConfig({ manifest, ... })` from `@kiriyama-agent/remote-sdk/vite`.
- Portable builds (`--mode remote-pack` / `--mode desktop`) automatically use `base: './'` so assets resolve under any `/remotes/<id>/` mount point.
- Consume the host's semantic CSS variables (`--background`, `--card`, `--border`, `--foreground`, `--primary`, etc.) for automatic dark/light theme alignment; never bundle a global CSS reset that overrides host styles.

---

## 6. Packaging (`kiriyama-pack-remote`)
```bash
kiriyama-pack-remote --manifest ./app.manifest.ts --out ./.dist --zip
```
Outputs `.dist/<id>/` (containing `app.manifest.json` with `guid`, `sha256`, and `readme`, `remoteEntry.js`, `assets/*`, `icon.svg`, and root `README.md` when present) plus `.dist/<id>-<version>.zip` ready for local drag-and-drop installation or CDN OTA distribution.
