import { createApp } from 'vue'
import { createPinia } from 'pinia'
import { i18n } from '@agent/locales'
import './style.css'
import App from './App.vue'

// 仅在独立运行 (pnpm dev:chat) 时生效；以联邦模块加载时不执行此文件
const app = createApp(App)
app.use(createPinia())
app.use(i18n)
app.mount('#app')
