import { createApp } from 'vue'
import { i18n } from '@agent/locales'
import { pinia } from '@agent/app-state'
import { syncInstalledPluginsToRegistry } from '@agent/tools'
import './style.css'
import App from './App.vue'
import { useAppSettings } from './composables/useAppSettings'
import { initPreferences } from './composables/usePreferences'

// 回填主题/字号/语言偏好，必须在 mount 前完成以避免首屏闪烁
initPreferences()
// 启动时加载桌面端本机设置（同步 serverUrl 至 @agent/api-client）
void useAppSettings().load()
// 启动时把桌面端已启用的自有插件动态注册进全局 toolRegistry（按 platforms / appIds 分流）
void syncInstalledPluginsToRegistry()

const app = createApp(App)
app.use(pinia)
app.use(i18n)
app.mount('#app')
