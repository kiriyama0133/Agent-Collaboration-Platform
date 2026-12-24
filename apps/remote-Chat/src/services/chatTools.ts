import { DEFAULT_AGENT_ID, type ChatAttachmentDto, type ChatStreamEvent } from '@kiriyama-agent/remote-sdk'
import { syncInstalledPluginsToRegistry, toOutcome, toolRegistry, type AgentTool } from '@agent/tools'
import { getMafClient } from './mafRuntime'

const CHAT_APP_ID = 'remote-chat'

export async function syncChatPluginTools(): Promise<void> {
  const client = getMafClient()
  if (!client.bridge.isAvailable) return
  await syncInstalledPluginsToRegistry().catch(() => undefined)
  const definitions = toolRegistry.getDefinitions(CHAT_APP_ID)
  await client.registerClientTools(DEFAULT_AGENT_ID, definitions)
}

export function getChatPluginTool(name: string): AgentTool | undefined {
  return toolRegistry.get(name, CHAT_APP_ID)
}

export async function executeChatClientToolIfRegistered(
  event: ChatStreamEvent,
  signal?: AbortSignal
): Promise<void> {
  if (!event.toolCallId || !event.toolName) return
  const tool = getChatPluginTool(event.toolName)
  if (!tool) return

  const args = (event.args ?? {}) as Record<string, unknown>
  let resultText = ''
  let failed = false
  let attachments: ChatAttachmentDto[] = []

  try {
    const outcome = toOutcome(await tool.execute(args))
    resultText = outcome.content
    if (outcome.images && outcome.images.length > 0) {
      attachments = outcome.images.map((img, i) => ({
        name: img.name || `tool-image-${i + 1}.png`,
        mediaType: img.mediaType,
        dataUrl: img.dataUrl,
        size: img.size ?? img.dataUrl.length,
      }))
    }
  } catch (err) {
    failed = true
    resultText = err instanceof Error ? err.message : String(err)
  }

  if (signal?.aborted) return
  await getMafClient().submitToolResult(event.toolCallId, resultText, failed, attachments)
}
