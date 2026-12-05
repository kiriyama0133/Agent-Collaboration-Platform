import { defineRemoteApp } from '@kiriyama-agent/remote-sdk'

export const manifest = defineRemoteApp({
  id: 'remote-chat',
  federationName: 'remote_chat',
  name: 'Chat 对话',
  version: '1.0.0',
  description: '通用多轮 AI 聊天微应用，支持流式输出、会话历史管理与顶部快捷新建会话。',
  author: 'Kiriyama Agent',
  platforms: ['desktop', 'browser'],
  nav: {
    label: {
      'zh-CN': '聊天',
      en: 'Chat',
    },
    labelKey: 'nav.chat',
    icon: 'lucide:message-square',
    section: 'primary',
    order: 10,
  },
  settingsTab: {
    id: 'maf-server',
    label: {
      'zh-CN': 'MafService 服务',
      en: 'MafService',
    },
    icon: 'lucide:globe',
    order: 50,
  },
  dockWidgets: [
    {
      id: 'chat-new-session',
      region: 'top-right',
      scope: 'global',
      order: 10,
      expose: './ChatTopDock',
    },
  ],
  exposes: {
    app: './ChatApp',
    sidebar: './ChatSidebar',
    settings: './ChatSettings',
  },
  readme: 'README.md',
})

export default manifest
