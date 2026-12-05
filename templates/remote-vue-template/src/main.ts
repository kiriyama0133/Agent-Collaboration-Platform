import { createApp } from 'vue'
import {
  createStandaloneHostContext,
  pinia,
  REMOTE_HOST_CONTEXT_KEY,
} from '@kiriyama-agent/remote-sdk'
import App from './App.vue'

const app = createApp(App)
app.use(pinia)
app.provide(REMOTE_HOST_CONTEXT_KEY, createStandaloneHostContext('remote-sample'))
app.mount('#app')
