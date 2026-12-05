# OpenPencil 画布 (`remote-design`)

基于 `@kiriyama-agent/remote-sdk` 构建的 AI 矢量 UI 设计微应用：

- **Skia 矢量画布**：支持多页面、Auto Layout、布尔运算、组件实例与 `.fig` 原生落盘；
- **设置面板扩展**：向宿主 `SettingsPanel` 注册 `MafService` 后端服务器地址配置；
- **设计工具边界**：7 个只读交付工具自动向 `remote-agent` 开放，11 个写入编辑工具严格收敛在 `remote-design` 内。
