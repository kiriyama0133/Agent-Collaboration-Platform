# Sample Extension App (`remote-sample` v1.1.0)

这是一个基于 `@kiriyama-agent/remote-sdk` 构建的标准 **Vite + Vue 3** 动态微应用完整示范，覆盖全部宿主扩展位：

- **主视图**（`./App`）与 **左侧侧栏插槽**（`./Sidebar`），共享 `defineRemoteStore` 隔离状态；
- **顶部固定高度 Dock 栏组件**（`TopBarWidget.vue`）：通过 `host.registerDockWidget({ region: 'top-right', ... })` 动态挂载，支持切换是否全局常驻；
- **底部常驻状态栏组件**（`./StatusWidget`）：通过 `manifest.dockWidgets` 静态声明为 `bottom-right` + `global`，宿主启动即常驻展示，点击一键切回微应用；
- **全局设置面板页签**（`./Settings`）：通过 `manifest.settingsTab` + `exposes.settings` 注入宿主 `SettingsPanel`，支持通过 `host.ipc.writePrivateFile` 持久化到 `<userData>/app-data/remote-sample/`。

## 打包命令

```bash
pnpm pack:remote
```

产物位于 `.dist/remote-sample/` 与 `.dist/remote-sample-1.1.0.zip`，拖入桌面端 `Tools -> 扩展微应用` 即可升级安装（并支持一键回滚到 `v1.0.0`）。
