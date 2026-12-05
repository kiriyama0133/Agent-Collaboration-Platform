import { defineRemoteViteConfig } from '@kiriyama-agent/remote-sdk/vite'
import { manifest } from './app.manifest'

export default defineRemoteViteConfig({
  manifest,
  port: 3010,
  exposes: {
    './App': './src/App.vue',
    './Sidebar': './src/Sidebar.vue',
    './Settings': './src/Settings.vue',
    './TopBarWidget': './src/TopBarWidget.vue',
    './StatusWidget': './src/StatusWidget.vue',
  },
})
