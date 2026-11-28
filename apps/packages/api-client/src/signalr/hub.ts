import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { apiConfig } from '../config'

export const HUB_CONNECT_TIMEOUT_MS = apiConfig.hubConnectTimeoutMs

export class HubConnectionTimeoutError extends Error {
  constructor(readonly timeoutMs: number) {
    super(`SignalR 连接超时（${timeoutMs}ms）`)
    this.name = 'HubConnectionTimeoutError'
  }
}

export function buildHubConnection(url: string): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(url)
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build()
}

/** 同一连接的并发启动共享同一个 promise：Connecting 期间再次调用会拿到未完成的这次连接 */
const pendingStarts = new WeakMap<HubConnection, Promise<void>>()

/**
 * 启动连接并施加超时上限；超时或握手失败都会先停掉连接再抛错，
 * 避免 HubConnection 停留在 Connecting 状态无法重试。
 */
export async function startHubConnection(
  connection: HubConnection,
  timeoutMs = HUB_CONNECT_TIMEOUT_MS
): Promise<void> {
  if (connection.state === HubConnectionState.Connected) return

  const pending = pendingStarts.get(connection)
  if (pending) return pending

  const start = doStart(connection, timeoutMs)
  pendingStarts.set(connection, start)

  try {
    await start
  } finally {
    pendingStarts.delete(connection)
  }
}

async function doStart(connection: HubConnection, timeoutMs: number): Promise<void> {
  if (connection.state !== HubConnectionState.Disconnected) return

  let timer: ReturnType<typeof setTimeout> | undefined

  try {
    await Promise.race([
      connection.start(),
      new Promise<never>((_resolve, reject) => {
        timer = setTimeout(() => reject(new HubConnectionTimeoutError(timeoutMs)), timeoutMs)
      }),
    ])
  } catch (error) {
    await connection.stop().catch(() => undefined)
    throw error
  } finally {
    clearTimeout(timer)
  }
}
