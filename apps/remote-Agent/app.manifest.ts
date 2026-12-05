import { defineRemoteApp } from '@kiriyama-agent/remote-sdk'

export const manifest = defineRemoteApp({
  id: 'remote-agent',
  federationName: 'remote_agent',
  name: 'Agent 工作区',
  version: '1.0.0',
  description: '代码与本地工作区 Agent 微应用，支持文件树、Monaco 编辑器、终端执行与工具插件热装载。',
  author: 'Kiriyama Agent',
  platforms: ['desktop', 'browser'],
  nav: {
    label: {
      'zh-CN': 'Agent',
      en: 'Agent',
    },
    labelKey: 'nav.agent',
    icon: 'lucide:bot',
    section: 'primary',
    order: 20,
  },
  settingsTab: {
    id: 'agent-server',
    label: {
      'zh-CN': 'Agent 服务',
      en: 'Agent Server',
    },
    icon: 'lucide:bot',
    order: 55,
  },
  dockWidgets: [
    {
      id: 'agent-new-project',
      region: 'top-right',
      scope: 'global',
      order: 20,
      expose: './AgentTopDock',
    },
  ],
  exposes: {
    app: './AgentApp',
    sidebar: './AgentSidebar',
    settings: './AgentSettings',
  },
  readme: 'README.md',
})

export default manifest
