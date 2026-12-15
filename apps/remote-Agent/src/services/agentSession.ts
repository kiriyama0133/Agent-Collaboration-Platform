import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  DEFAULT_SHELL_LIMITS,
  hasDesktopBridge,
  type AgentLimits,
  type ShellLimits,
} from '@agent/platform'
import type { ConversationDto, ConversationMessageDto } from '@kiriyama-agent/remote-sdk'
import {
  adaptSdkPluginToToolProvider,
  createStaticToolProvider,
  MICRO_APP_IDS,
  toolRegistry,
  type AgentTool,
} from '@agent/tools'
import { snapdomPlugin } from '@agent/tool-snapdom'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import { getMafClient, onMafRuntimeBound } from './mafRuntime'
import { createShellTools, type TerminalRecorder } from './shellTools'

const TITLE_MAX = 30

let projectId: string | undefined
let conversationId: string | undefined
let suppressRegistrySync = false
let shellLimits: ShellLimits = DEFAULT_SHELL_LIMITS
let agentLimits: AgentLimits = DEFAULT_AGENT_LIMITS

const terminal: TerminalRecorder = {
  begin: (input) => useAgentTerminalStore().begin(input),
  finish: (id, result) => useAgentTerminalStore().finish(id, result),
  fail: (id, message) => useAgentTerminalStore().fail(id, message),
}

function registerBuiltinProviders(limits: ShellLimits = shellLimits): void {
  suppressRegistrySync = true
  try {
    toolRegistry.register(
      adaptSdkPluginToToolProvider(snapdomPlugin, {
        providerId: 'screenshot',
        appIds: [MICRO_APP_IDS.agent],
        getRootElement: () => document.querySelector('[data-agent-root]'),
      })
    )

    const shell = hasDesktopBridge() ? window.agentBridge?.shell : undefined
    if (shell) {
      toolRegistry.register(
        createStaticToolProvider(
          'shell',
          createShellTools(shell, () => projectId, limits, terminal),
          { appIds: [MICRO_APP_IDS.agent], platforms: ['desktop'] }
        )
      )
    } else {
      toolRegistry.unregister('shell')
    }
  } finally {
    suppressRegistrySync = false
  }
}

registerBuiltinProviders()

toolRegistry.onChange(() => {
  if (suppressRegistrySync || !projectId) return
  void syncTools().catch(() => undefined)
})

onMafRuntimeBound(() => {
  if (projectId) void syncTools().catch(() => undefined)
})

function settingsBridge() {
  return hasDesktopBridge() ? window.agentBridge?.settings : undefined
}

async function refreshSettings(): Promise<void> {
  const settings = settingsBridge()
  if (!settings) return

  const current = await settings.get().catch(() => undefined)
  if (!current) return

  shellLimits = current.shell
  agentLimits = clampAgentLimits(current.agent)
  registerBuiltinProviders(shellLimits)
}

export async function resolveAgentLimits(): Promise<AgentLimits> {
  await refreshSettings()
  return agentLimits
}

export function getTool(name: string): AgentTool | undefined {
  return toolRegistry.get(name, MICRO_APP_IDS.agent)
}

export function setProject(id: string | undefined): void {
  if (id === projectId) return

  projectId = id
  conversationId = undefined
  if (projectId) void syncTools().catch(() => undefined)
}

export async function syncTools(): Promise<void> {
  if (!projectId) return
  const client = getMafClient()
  if (!client.bridge.isAvailable) return

  await refreshSettings()
  await client.registerClientTools(projectId, toolRegistry.getDefinitions(MICRO_APP_IDS.agent))
}

export async function listConversations(): Promise<ConversationDto[]> {
  if (!projectId) return []
  await syncTools()
  return getMafClient().listConversations({ agentId: projectId })
}

export async function openConversation(id: string): Promise<ConversationMessageDto[]> {
  await syncTools()
  const messages = await getMafClient().getMessages(id)
  conversationId = id
  return messages
}

export async function ensureConversation(prompt: string): Promise<string> {
  if (conversationId) return conversationId
  if (!projectId) throw new Error('没有打开的 agent 项目')

  await syncTools()
  const created = await getMafClient().createConversation(titleOf(prompt), projectId)
  conversationId = created.id
  return conversationId
}

export function resetConversation(): void {
  conversationId = undefined
}

function titleOf(prompt: string): string {
  const line = prompt.trim().split('\n')[0]?.trim() ?? ''
  return line.length > TITLE_MAX ? `${line.slice(0, TITLE_MAX)}…` : line || 'Agent 工作区'
}
