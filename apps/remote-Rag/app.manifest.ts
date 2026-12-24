import { defineRemoteApp } from '@kiriyama-agent/remote-sdk'

export const manifest = defineRemoteApp({
  id: 'remote-rag',
  federationName: 'remote_rag',
  name: '知识库',
  version: '1.0.0',
  description: '向量知识库微应用，内置独立 SQLite 配置持久化与 PostgreSQL + pgvector 长连接心跳守护，支持底部状态仪表扩展。',
  author: 'Kiriyama Agent',
  platforms: ['desktop', 'browser'],
  nav: {
    label: {
      'zh-CN': '知识库',
      en: 'Knowledge Base',
    },
    icon: 'lucide:database',
    section: 'primary',
    order: 40,
  },
  settingsTab: {
    id: 'rag-database',
    label: {
      'zh-CN': '知识库与数据库',
      en: 'Knowledge Base',
    },
    icon: 'lucide:database',
    order: 70,
  },
  dockWidgets: [
    {
      id: 'rag-db-status',
      region: 'bottom-left',
      scope: 'global',
      order: 10,
      expose: './RagDbDock',
    },
    {
      id: 'rag-ollama-status',
      region: 'bottom-left',
      scope: 'global',
      order: 20,
      expose: './RagOllamaDock',
    },
  ],
  exposes: {
    app: './RagApp',
    settings: './RagSettings',
  },
  nativeModule: {
    entry: 'native/Maf.Rag.dll',
  },
  permissions: ['native:invoke', 'dialog:open'],
  readme: 'README.md',
})

export default manifest
