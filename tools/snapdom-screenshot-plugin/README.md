# SnapDOM Screenshot Tool（测试插件包）

该文件夹用于测试桌面端（`apps/desktop`）+ 工具中心（`remote-Tools`）的拖拽安装、SQLite 清单持久化与卸载流程。

## 测试方式
1. 启动桌面端应用并进入「工具中心」。
2. 将整个 `snapdom-screenshot-plugin` 文件夹（或将其打包为 `.zip`）直接拖拽到工具中心窗口内。
3. 窗口将出现虚线边框遮罩（`拖拽安装` / `Drop to install`），松手后：
   - 安装成功：弹出 Toast 提示，插件文件复制到 `userData/plugins/com.kiriyama.snapdom-screenshot`，元数据写入 SQLite `tool_plugins` 表，并立即显示在「已安装」列表中（含自动内联的 `icon.svg` 图标）。
   - 失败（例如拖入无效文件或缺少 `manifest.json`）：弹出 Dialog 展示具体错误原因。
4. 可在卡片上切换启用 Toggle、点击齿轮编辑 `maxWidth` / `quality` 配置、或点击垃圾桶彻底卸载（删除磁盘目录与 SQLite 记录）。
