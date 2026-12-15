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
    id: 'agent-runtime',
    label: {
      'zh-CN': 'Agent 运行时',
      en: 'Agent Runtime',
    },
    icon: 'lucide:bot',
    order: 55,
  },
  dockWidgets: [
    {
      id: 'agent-breadcrumb',
      region: 'top-left',
      scope: 'active-app',
      order: 10,
      expose: './AgentBreadcrumbDock',
    },
    {
      id: 'agent-file-search',
      region: 'top-center',
      scope: 'active-app',
      order: 10,
      expose: './AgentFileSearchDock',
    },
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
  nativeModule: {
    entry: 'native/Maf.Agent.dll',
  },
  permissions: ['native:invoke', 'plugin:invoke'],
  readme: 'README.md',
})

export default manifest
