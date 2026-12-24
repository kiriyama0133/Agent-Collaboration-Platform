import { createApp } from 'vue'
import { i18n } from '@agent/locales'
import { pinia } from '@agent/app-state'
import './style.css'
import App from './App.vue'

const app = createApp(App)
app.use(pinia)
app.use(i18n)
app.mount('#app')
