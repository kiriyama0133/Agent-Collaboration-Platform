# Agent 工作区 (`remote-agent`)

基于 `@kiriyama-agent/remote-sdk` 构建的代码与本地工作区 Agent 微应用：

- **顶部常驻 Dock 按钮**：提供全局快捷「新建 Agent 项目」入口；
- **设置面板扩展**：向宿主 `SettingsPanel` 注册 `MafService` 后端服务器地址配置；
- **工具插件热装载**：搭配 `@kiriyama-agent/tool-sdk` 插件（如 `fs` / `fs-node`）按需扩展读写与终端能力。
