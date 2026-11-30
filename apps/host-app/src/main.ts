import { createApp } from 'vue'
import { i18n } from '@agent/locales'
import { pinia } from '@agent/app-state'
import './style.css'
import App from './App.vue'
import { initPreferences } from './composables/usePreferences'

// 回填主题/字号/语言偏好，必须在 mount 前完成以避免首屏闪烁
initPreferences()

const app = createApp(App)
app.use(pinia)
app.use(i18n)
app.mount('#app')
