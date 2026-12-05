# Chat 对话 (`remote-chat`)

通用多轮 AI 聊天扩展微应用，基于 `@kiriyama-agent/remote-sdk` 构建：

- **顶部常驻 Dock 按钮**：提供全局快捷「新聊天」入口；
- **设置面板扩展**：向宿主 `SettingsPanel` 注册 `MafService` 后端服务器地址配置；
- **侧栏会话列表**：通过 `exposes.sidebar` 挂载会话历史与置顶/重命名管理。
