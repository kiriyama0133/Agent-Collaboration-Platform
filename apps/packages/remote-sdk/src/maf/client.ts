import {
  unwrapMaf,
  type ChatStreamEvent,
  type MafBridge,
  type MafStartChatRequest,
} from '@agent/platform'
import type { MafClient } from '../interfaces/maf'

export function createMafClient(bridge: MafBridge): MafClient {
  const conversationsChanged = new Set<() => void>()

  function emitConversationsChanged(): void {
    for (const handler of conversationsChanged) handler()
  }

  async function* streamChat(
    request: MafStartChatRequest,
    signal?: AbortSignal
  ): AsyncGenerator<ChatStreamEvent> {
    if (signal?.aborted) return

    const handle = unwrapMaf(await bridge.startChat(request))

    const onAbort = () => bridge.cancelChat(handle.streamId)
    signal?.addEventListener('abort', onAbort, { once: true })

    try {
      while (true) {
        if (signal?.aborted) return

        // eslint-disable-next-line no-await-in-loop
        const event = unwrapMaf(await bridge.nextChatEvent(handle.streamId))

        if (event === null) return

        if (event.event === 'conversations_changed') {
          emitConversationsChanged()
          continue
        }

        yield event
      }
    } finally {
      signal?.removeEventListener('abort', onAbort)
      bridge.cancelChat(handle.streamId)
    }
  }

  return {
    bridge,
    invoke: async <T = unknown>(method: string, payload?: unknown) =>
      unwrapMaf(await bridge.invoke<T>(method, payload)),
    listConversations: async (options) => unwrapMaf(await bridge.listConversations(options)),
    getMessages: async (conversationId, limit) =>
      unwrapMaf(await bridge.getMessages(conversationId, limit)),
    createConversation: async (title, agentId) =>
      unwrapMaf(await bridge.createConversation(title, agentId)),
    renameConversation: async (conversationId, title) =>
      unwrapMaf(await bridge.renameConversation(conversationId, title)),
    setConversationPinned: async (conversationId, pinned) =>
      unwrapMaf(await bridge.setConversationPinned(conversationId, pinned)),
    async deleteConversation(conversationId) {
      unwrapMaf(await bridge.deleteConversation(conversationId))
    },
    streamChat,
    onConversationsChanged(handler) {
      conversationsChanged.add(handler)
      return () => {
        conversationsChanged.delete(handler)
      }
    },
    async registerClientTools(agentId, declarations) {
      unwrapMaf(await bridge.registerClientTools(agentId, declarations))
    },
    submitToolResult: async (callId, result, failed = false, attachments = []) =>
      unwrapMaf(await bridge.submitToolResult(callId, result, failed, attachments)).accepted,
    configureAi: async (input) => unwrapMaf(await bridge.configureAi(input)),
    snapshot: async () => unwrapMaf(await bridge.currentSnapshot()),
    configureSearch: async (input) => unwrapMaf(await bridge.configureSearch(input)),
    listMcpServers: async () => unwrapMaf(await bridge.listMcpServers()),
    upsertMcpServer: async (input) => unwrapMaf(await bridge.upsertMcpServer(input)),
    setMcpServerEnabled: async (id, enabled) =>
      unwrapMaf(await bridge.setMcpServerEnabled(id, enabled)),
    removeMcpServer: async (id) => unwrapMaf(await bridge.removeMcpServer(id)).removed,
  }
}
