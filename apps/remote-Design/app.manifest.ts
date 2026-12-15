import { defineRemoteApp } from '@kiriyama-agent/remote-sdk'

export const manifest = defineRemoteApp({
  id: 'remote-design',
  federationName: 'remote_design',
  name: 'OpenPencil 画布',
  version: '1.0.0',
  description: 'AI 驱动的矢量 UI 设计画布，支持 Skia 渲染、多页面、Auto Layout、组件复用与原生 .fig 磁盘持久化。',
  author: 'Kiriyama Agent',
  platforms: ['desktop', 'browser'],
  nav: {
    label: {
      'zh-CN': 'OpenPencil',
      en: 'OpenPencil',
    },
    labelKey: 'nav.design',
    icon: 'lucide:pen-tool',
    section: 'primary',
    order: 30,
  },
  settingsTab: {
    id: 'design-settings',
    label: {
      'zh-CN': 'OpenPencil',
      en: 'OpenPencil',
    },
    icon: 'lucide:pen-tool',
    order: 60,
  },
  exposes: {
    app: './DesignApp',
    sidebar: './DesignSidebar',
    settings: './DesignSettings',
  },
  nativeModule: {
    entry: 'native/Maf.Design.dll',
  },
  permissions: ['native:invoke'],
  readme: 'README.md',
})

export default manifest
