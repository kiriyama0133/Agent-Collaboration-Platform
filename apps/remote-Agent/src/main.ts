import { createApp } from 'vue'
import { i18n } from '@agent/locales'
import { pinia } from '@agent/app-state'
import './bootstrap'
import './style.css'
import App from './App.vue'

// 仅在独立运行 (pnpm dev:agent) 时生效；以联邦模块加载时不执行此文件
const app = createApp(App)
app.use(pinia)
app.use(i18n)
app.mount('#app')
