import { createRequire } from 'node:module'
import {
  createStderrLogger,
  normalizeToolResult,
  type ToolContext,
  type ToolReturnValue,
} from '@kiriyama-agent/plugin-tool'
import type { PluginToolInvokeResult } from '@agent/platform'

export interface PluginWorkerRequest {
  requestId: string
  pluginId: string
  resolvedFile: string
  toolName: string
  args: Record<string, unknown>
  config: Record<string, string | number | boolean>
  workspaceDir?: string
  timeoutMs: number
}

export type PluginWorkerResponse =
  | { requestId: string; ok: true; result: PluginToolInvokeResult }
  | { requestId: string; ok: false; error: string }

interface ParentPortLike {
  on(event: 'message', listener: (messageEvent: { data: unknown }) => void): void
  postMessage(message: PluginWorkerResponse): void
}

const parentPort = (process as NodeJS.Process & { parentPort?: ParentPortLike }).parentPort

if (parentPort) {
  const sendToMain = parentPort.postMessage.bind(parentPort)
  parentPort.on('message', (event) => {
    const req = event.data as PluginWorkerRequest
    if (!req || typeof req.requestId !== 'string') return

    void handleInvoke(req).then(
      (result) => sendToMain({ requestId: req.requestId, ok: true, result }),
      (error: unknown) =>
        sendToMain({
          requestId: req.requestId,
          ok: false,
          error: error instanceof Error ? error.message : String(error),
        })
    )
  })
}

async function handleInvoke(req: PluginWorkerRequest): Promise<PluginToolInvokeResult> {
  const pluginRequire = createRequire(req.resolvedFile)
  const loaded = pluginRequire(req.resolvedFile) as Record<string, unknown>

  const context: ToolContext<Record<string, string | number | boolean>> = {
    logger: createStderrLogger(`${req.pluginId}:${req.toolName}`),
    config: req.config,
    signal: AbortSignal.timeout(req.timeoutMs),
    workspaceDir: req.workspaceDir,
    getCapability: () => undefined,
  }

  const raw = await executeLoadedModule(loaded, req.toolName, req.args ?? {}, context)
  return normalizeToolResult(raw)
}

async function executeLoadedModule(
  loaded: Record<string, unknown>,
  toolName: string,
  args: Record<string, unknown>,
  context: ToolContext<Record<string, string | number | boolean>>
): Promise<ToolReturnValue> {
  const candidates: unknown[] = [loaded[toolName], loaded.default, loaded]

  for (const candidate of candidates) {
    if (!candidate) continue

    if (
      typeof candidate === 'object' &&
      'tools' in candidate &&
      Array.isArray((candidate as { tools?: unknown }).tools)
    ) {
      const found = (candidate as { tools: Array<{ name?: string; invoke?: unknown }> }).tools.find(
        (item) => item?.name === toolName && typeof item.invoke === 'function'
      )
      if (found) {
        return (
          found.invoke as (a: Record<string, unknown>, c: typeof context) => Promise<ToolReturnValue>
        )(args, context)
      }
    }

    if (
      typeof candidate === 'object' &&
      'invoke' in candidate &&
      typeof (candidate as { invoke?: unknown }).invoke === 'function'
    ) {
      return (
        candidate as { invoke: (a: Record<string, unknown>, c: typeof context) => Promise<ToolReturnValue> }
      ).invoke(args, context)
    }

    if (typeof candidate === 'function') {
      return (
        candidate as (
          a: Record<string, unknown>,
          c: typeof context
        ) => Promise<ToolReturnValue> | ToolReturnValue
      )(args, context)
    }
  }

  throw new Error(`脚本中未找到工具 "${toolName}" 的可执行导出`)
}
