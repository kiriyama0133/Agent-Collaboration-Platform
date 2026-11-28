import {
  createConversationConnection,
  startHubConnection,
  type HubConnection,
} from '@agent/api-client'

// 连接按应用实例复用：ChatSidebar（宿主侧栏）与 ChatApp（主区域）共享同一条 hub 连接
let connection: HubConnection | null = null

export async function ensureConnection(): Promise<HubConnection> {
  connection ??= createConversationConnection()
  await startHubConnection(connection)
  return connection
}

export function getConnection(): HubConnection | null {
  return connection
}

export async function closeConnection(): Promise<void> {
  const current = connection
  connection = null
  await current?.stop().catch(() => undefined)
}
