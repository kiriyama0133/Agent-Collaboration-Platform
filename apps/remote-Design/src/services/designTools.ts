import { adaptSdkPluginToToolProvider, toolRegistry } from '@agent/tools'
import { openPencilPlugin } from '../../../../tools/openpencil-plugin/index'

let registered = false

/**
 * 将 `tools/openpencil-plugin` 作为唯一工具定义源注册到全局 `toolRegistry`：
 * - 插件级契约：`platforms: ['desktop', 'browser']`、`appIds: ['remote-design']`；
 * - 7 个只读交付工具在插件内声明 `appIds: ['remote-design', 'remote-agent']`，可供 Agent 引用设计稿；
 * - 11 个画布编辑工具继承插件级 `appIds: ['remote-design']`，严格禁止向 Agent 暴露。
 */
export function ensureOpenPencilToolsRegistered(): void {
  if (registered) return
  registered = true
  toolRegistry.register(
    adaptSdkPluginToToolProvider(openPencilPlugin, {
      providerId: openPencilPlugin.manifest.id,
    })
  )
}
