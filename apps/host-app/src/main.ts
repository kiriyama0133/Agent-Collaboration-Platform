import { createApp } from 'vue'
import { i18n } from '@agent/locales'
import { pinia } from '@agent/app-state'
import { claimHostBridge } from '@agent/platform'
import { ensurePluginUiRuntime } from '@kiriyama-agent/remote-sdk/ui'
import { bindHostPluginExecutor, syncInstalledPluginsToRegistry } from '@agent/tools'
import './style.css'
import App from './App.vue'
import { useAppSettings } from './composables/useAppSettings'
import { initPreferences } from './composables/usePreferences'

// 必须在任何动态联邦微应用加载前一次性认领宿主特权桥，切断微应用直接访问全局特权通道的可能
const hostPrivileged = claimHostBridge()
if (hostPrivileged) {
  bindHostPluginExecutor(hostPrivileged.invokePluginTool)
}

initPreferences()
ensurePluginUiRuntime()
void useAppSettings().load()
void syncInstalledPluginsToRegistry()

const app = createApp(App)
app.use(pinia)
app.use(i18n)
app.mount('#app')

if (import.meta.env.DEV) {
  void import('./dev/webMcpClient').then(({ initDevWebMcp }) => initDevWebMcp(pinia))
}
