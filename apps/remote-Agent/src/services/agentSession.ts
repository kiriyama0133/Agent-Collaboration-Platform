import { activeProject } from '@agent/fs'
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
  registerSdkPlugin,
  syncInstalledPluginsToRegistry,
  toolRegistry,
  type AgentTool,
} from '@agent/tools'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import { getMafClient, onMafRuntimeBound } from './mafRuntime'
import { createEditorPlugin } from './editorTools'
import { createShellPlugin, type TerminalRecorder } from './shellTools'

const AGENT_APP_ID = 'remote-agent'
const TITLE_MAX = 30
const SHELL_PROVIDER_ID = 'com.kiriyama.desktop-shell'
const EDITOR_PROVIDER_ID = 'com.kiriyama.agent-editor'
const SESSION_STATE_KEY = Symbol.for('@agent/remote-agent/session-state')

interface SharedAgentSessionState {
  projectId: string | undefined
  conversationId: string | undefined
  projectIdFallback?: () => string | undefined
}

function getSharedState(): SharedAgentSessionState {
  const host = globalThis as Record<PropertyKey, unknown>
  let state = host[SESSION_STATE_KEY] as SharedAgentSessionState | undefined
  if (!state) {
    state = { projectId: undefined, conversationId: undefined }
    host[SESSION_STATE_KEY] = state
  }
  return state
}

let suppressRegistrySync = false
let shellLimits: ShellLimits = DEFAULT_SHELL_LIMITS
let agentLimits: AgentLimits = DEFAULT_AGENT_LIMITS

export function registerProjectIdFallback(getter: () => string | undefined): void {
  getSharedState().projectIdFallback = getter
}

function resolveProjectId(): string | undefined {
  const state = getSharedState()
  if (state.projectId) return state.projectId
  const fallback = state.projectIdFallback?.() ?? activeProject() ?? undefined
  if (fallback) {
    state.projectId = fallback
  }
  return state.projectId
}

const terminal: TerminalRecorder = {
  begin: (input) => useAgentTerminalStore().begin(input),
  finish: (id, result) => useAgentTerminalStore().finish(id, result),
  fail: (id, message) => useAgentTerminalStore().fail(id, message),
}

function registerShellPluginProvider(limits: ShellLimits = shellLimits): void {
  suppressRegistrySync = true
  try {
    const shell = hasDesktopBridge() ? window.agentBridge?.shell : undefined
    if (shell) {
      registerSdkPlugin(
        createShellPlugin(shell, () => resolveProjectId(), limits, terminal),
        { providerId: SHELL_PROVIDER_ID }
      )
    } else {
      toolRegistry.unregister(SHELL_PROVIDER_ID)
    }
  } finally {
    suppressRegistrySync = false
  }
}

registerShellPluginProvider()

suppressRegistrySync = true
try {
  registerSdkPlugin(createEditorPlugin(() => resolveProjectId()), { providerId: EDITOR_PROVIDER_ID })
} finally {
  suppressRegistrySync = false
}

toolRegistry.onChange(() => {
  if (suppressRegistrySync || !resolveProjectId()) return
  void syncTools().catch(() => undefined)
})

onMafRuntimeBound(() => {
  if (resolveProjectId()) void syncTools().catch(() => undefined)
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
  registerShellPluginProvider(shellLimits)
}

export async function resolveAgentLimits(): Promise<AgentLimits> {
  await refreshSettings()
  return agentLimits
}

export function getTool(name: string): AgentTool | undefined {
  return toolRegistry.get(name, AGENT_APP_ID)
}

export function setProject(id: string | undefined): void {
  const state = getSharedState()
  if (id === state.projectId) return

  state.projectId = id
  state.conversationId = undefined
  if (state.projectId) void syncTools().catch(() => undefined)
}

export async function syncTools(): Promise<void> {
  const activeId = resolveProjectId()
  if (!activeId) return
  const client = getMafClient()
  if (!client.bridge.isAvailable) return

  await refreshSettings()
  if (toolRegistry.getDefinitions(AGENT_APP_ID).length <= 2) {
    await syncInstalledPluginsToRegistry()
  }
  await client.registerClientTools(activeId, toolRegistry.getDefinitions(AGENT_APP_ID))
}

export async function listConversations(): Promise<ConversationDto[]> {
  const activeId = resolveProjectId()
  if (!activeId) return []
  await syncTools()
  return getMafClient().listConversations({ agentId: activeId })
}

export async function openConversation(id: string): Promise<ConversationMessageDto[]> {
  await syncTools()
  const messages = await getMafClient().getMessages(id)
  getSharedState().conversationId = id
  return messages
}

export async function ensureConversation(prompt: string): Promise<string> {
  const state = getSharedState()
  if (state.conversationId) return state.conversationId
  const activeId = resolveProjectId()
  if (!activeId) throw new Error('没有打开的 agent 项目')

  await syncTools()
  const created = await getMafClient().createConversation(titleOf(prompt), activeId)
  state.conversationId = created.id
  return state.conversationId
}

export function resetConversation(): void {
  getSharedState().conversationId = undefined
}

function titleOf(prompt: string): string {
  const line = prompt.trim().split('\n')[0]?.trim() ?? ''
  return line.length > TITLE_MAX ? `${line.slice(0, TITLE_MAX)}…` : line || 'Agent 工作区'
}
