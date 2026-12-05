import { defineRemoteApp } from '@kiriyama-agent/remote-sdk'

export const manifest = defineRemoteApp({
  id: 'remote-sample',
  federationName: 'remote_sample',
  name: 'Sample Extension App',
  version: '1.1.0',
  description:
    '基于 @kiriyama-agent/remote-sdk 的 Vite + Vue 动态微应用完整示范（含侧栏、顶部 Dock、底部常驻状态栏与设置页签）。',
  author: 'Kiriyama Agent',
  platforms: ['desktop', 'browser'],
  nav: {
    label: {
      'zh-CN': '示例扩展',
      en: 'Sample App',
    },
    icon: 'icon.svg',
    section: 'primary',
    order: 80,
  },
  settingsTab: {
    id: 'sample',
    label: {
      'zh-CN': '示例扩展',
      en: 'Sample',
    },
    icon: 'lucide:sparkles',
    order: 80,
  },
  dockWidgets: [
    {
      id: 'sample-top-bar',
      region: 'top-right',
      scope: 'global',
      order: 50,
      expose: './TopBarWidget',
    },
    {
      id: 'sample-status',
      region: 'bottom-right',
      scope: 'global',
      order: 50,
      expose: './StatusWidget',
    },
  ],
  exposes: {
    app: './App',
    sidebar: './Sidebar',
    settings: './Settings',
  },
  permissions: ['storage:private'],
  readme: 'README.md',
})

export default manifest
