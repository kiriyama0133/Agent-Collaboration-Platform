import type { IncomingMessage, ServerResponse } from 'node:http'
import { randomUUID } from 'node:crypto'
import type { Plugin, ViteDevServer } from 'vite'

interface PendingRpcCall {
  resolve: (result: unknown) => void
  reject: (error: Error) => void
  timer: ReturnType<typeof setTimeout>
}

interface WebMcpToolDescriptor {
  name: string
  description: string
  inputSchema: Record<string, unknown>
}

const DEFAULT_TOOLS: WebMcpToolDescriptor[] = [
  {
    name: 'webmcp_perf_snapshot',
    description:
      'Read live renderer performance telemetry from host-app: V8 JS heap (MB), total & per-region DOM node counts, mounted VirtualList rows, LongTask metrics, and ResizeObserver counters.',
    inputSchema: {
      type: 'object',
      properties: {},
      additionalProperties: false,
    },
  },
  {
    name: 'webmcp_inspect_stores',
    description:
      'Inspect all active Pinia stores in the shared renderer singleton, reporting serialized payload byte sizes, message/step counts, and flagging large memory consumers.',
    inputSchema: {
      type: 'object',
      properties: {
        storeIdFilter: {
          type: 'string',
          description: 'Optional substring filter on Pinia store id (e.g. "remote-agent" or "design").',
        },
      },
      additionalProperties: false,
    },
  },
  {
    name: 'webmcp_inspect_dom_layout',
    description:
      'Inspect live DOM bounding boxes, subtree node counts, scroll sizes, and layout/containment CSS properties for elements matching a CSS selector.',
    inputSchema: {
      type: 'object',
      properties: {
        selector: {
          type: 'string',
          description: 'CSS selector to query inside host-app and mounted micro-apps.',
        },
        limit: {
          type: 'number',
          description: 'Maximum matching elements to return (default 10, max 50).',
        },
      },
      required: ['selector'],
      additionalProperties: false,
    },
  },
  {
    name: 'webmcp_profile_interaction',
    description:
      'Profile real-time FPS, frame time p95/max, dropped frames, LongTasks, VirtualList ResizeObserver callbacks, and JS heap delta while optionally running a UI stress interaction.',
    inputSchema: {
      type: 'object',
      properties: {
        action: {
          type: 'string',
          enum: ['none', 'resize_splitter', 'toggle_traces', 'scroll_virtual_list'],
          description: 'Optional automated UI stress interaction to run during sampling.',
        },
        durationMs: {
          type: 'number',
          description: 'Sampling duration in milliseconds (200 to 5000, default 800).',
        },
      },
      additionalProperties: false,
    },
  },
  {
    name: 'webmcp_switch_app',
    description:
      'Switch the active micro-app inside host-app (e.g. "remote-agent", "remote-design", "remote-chat", "tools").',
    inputSchema: {
      type: 'object',
      properties: {
        appId: {
          type: 'string',
          description: 'Target micro-app ID or nav item key.',
        },
      },
      required: ['appId'],
      additionalProperties: false,
    },
  },
  {
    name: 'webmcp_simulate_heavy_chat',
    description:
      'Inject synthetic multi-turn, multi-step AI conversations (with Markdown tables, code blocks, and tool traces) into an active Pinia chat store for instant layout/memory stress benchmarking without burning LLM tokens.',
    inputSchema: {
      type: 'object',
      properties: {
        storeId: {
          type: 'string',
          description: 'Target Pinia store ID (e.g. "remote:remote-agent:chat" or "remote:remote-design:ai-chat").',
        },
        turns: {
          type: 'number',
          description: 'Number of user+assistant turn pairs to inject (default 20, max 100).',
        },
        stepsPerTurn: {
          type: 'number',
          description: 'Number of tool/thought trace steps per assistant message (default 10, max 40).',
        },
      },
      additionalProperties: false,
    },
  },
]

function readJsonBody(req: IncomingMessage): Promise<unknown> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = []
    req.on('data', (chunk: Buffer) => chunks.push(chunk))
    req.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf-8').trim()
      if (!raw) {
        resolve(null)
        return
      }
      try {
        resolve(JSON.parse(raw))
      } catch (error) {
        reject(error instanceof Error ? error : new Error(String(error)))
      }
    })
    req.on('error', reject)
  })
}

function writeJson(res: ServerResponse, status: number, payload: unknown): void {
  res.statusCode = status
  res.setHeader('Content-Type', 'application/json; charset=utf-8')
  res.setHeader('Access-Control-Allow-Origin', '*')
  res.setHeader('Access-Control-Allow-Methods', 'GET, POST, OPTIONS')
  res.setHeader('Access-Control-Allow-Headers', 'Content-Type, Accept, Mcp-Session-Id')
  res.end(JSON.stringify(payload))
}

/**
 * 开发态专属 WebMCP 桥接插件（`apply: 'serve'`，生产构建零产物）：
 * - 复用 Vite 内置 HMR WebSocket 通道与浏览器/Electron 渲染进程中的 `webMcpClient.ts` 双向通信；
 * - 在 `http://localhost:<port>/__webmcp/mcp` 暴露标准 MCP Streamable HTTP (JSON-RPC 2.0) 端点，
 *   供外部编码 Agent（Cursor / Claude Code / Antigravity）或平台 MCP 客户端直接连接采样性能与状态。
 */
export function webMcpDevPlugin(): Plugin {
  const pendingCalls = new Map<string, PendingRpcCall>()
  let registeredTools: WebMcpToolDescriptor[] = DEFAULT_TOOLS
  let connectedClients = 0
  let lastHeartbeatAt = 0

  function callRendererTool(
    server: ViteDevServer,
    name: string,
    args: Record<string, unknown>,
    timeoutMs = 12_000
  ): Promise<unknown> {
    const callId = randomUUID()
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        pendingCalls.delete(callId)
        reject(
          new Error(
            `WebMCP 调用 "${name}" 超时（${timeoutMs}ms）：请确认 host-app 页面已在浏览器或桌面端打开。`
          )
        )
      }, timeoutMs)

      pendingCalls.set(callId, { resolve, reject, timer })
      server.ws.send('webmcp:call', { callId, name, args })
    })
  }

  return {
    name: 'kiriyama-host-webmcp-dev',
    apply: 'serve',
    configureServer(server) {
      server.ws.on('webmcp:ready', (data: { tools?: WebMcpToolDescriptor[] }) => {
        connectedClients += 1
        lastHeartbeatAt = Date.now()
        if (Array.isArray(data?.tools) && data.tools.length > 0) {
          registeredTools = data.tools
        }
      })

      server.ws.on(
        'webmcp:result',
        (payload: { callId?: string; ok?: boolean; result?: unknown; error?: string }) => {
          lastHeartbeatAt = Date.now()
          if (!payload?.callId) return
          const slot = pendingCalls.get(payload.callId)
          if (!slot) return
          clearTimeout(slot.timer)
          pendingCalls.delete(payload.callId)

          if (payload.ok) {
            slot.resolve(payload.result)
          } else {
            slot.reject(new Error(payload.error || 'WebMCP tool execution failed'))
          }
        }
      )

      async function handleWebMcpRequest(req: IncomingMessage, res: ServerResponse): Promise<void> {
        const url = req.url?.split('?')[0] ?? ''

        if (req.method === 'OPTIONS') {
          writeJson(res, 204, {})
          return
        }

        if (url === '/__webmcp/status' && req.method === 'GET') {
          writeJson(res, 200, {
            ok: true,
            endpoint: '/__webmcp/mcp',
            connectedClients,
            lastHeartbeatAt,
            tools: registeredTools.map((t) => t.name),
          })
          return
        }

        if (req.method !== 'POST') {
          writeJson(res, 405, { error: 'Use POST JSON-RPC 2.0 on /__webmcp/mcp' })
          return
        }

        let rpc: { jsonrpc?: string; id?: string | number | null; method?: string; params?: unknown } | null
        try {
          rpc = (await readJsonBody(req)) as typeof rpc
        } catch (error) {
          writeJson(res, 400, {
            jsonrpc: '2.0',
            id: null,
            error: { code: -32700, message: error instanceof Error ? error.message : 'Parse error' },
          })
          return
        }

        if (!rpc || typeof rpc !== 'object' || typeof rpc.method !== 'string') {
          writeJson(res, 400, {
            jsonrpc: '2.0',
            id: null,
            error: { code: -32600, message: 'Invalid JSON-RPC request' },
          })
          return
        }

        const id = rpc.id ?? null

        if (rpc.method.startsWith('notifications/')) {
          res.statusCode = 202
          res.end()
          return
        }

        if (rpc.method === 'initialize') {
          writeJson(res, 200, {
            jsonrpc: '2.0',
            id,
            result: {
              protocolVersion: '2024-11-05',
              capabilities: { tools: {} },
              serverInfo: {
                name: 'kiriyama-host-webmcp',
                version: '1.0.0',
              },
            },
          })
          return
        }

        if (rpc.method === 'ping') {
          writeJson(res, 200, { jsonrpc: '2.0', id, result: {} })
          return
        }

        if (rpc.method === 'tools/list') {
          writeJson(res, 200, {
            jsonrpc: '2.0',
            id,
            result: { tools: registeredTools },
          })
          return
        }

        if (rpc.method === 'tools/call') {
          const params = (rpc.params ?? {}) as {
            name?: string
            arguments?: Record<string, unknown>
          }
          if (!params.name) {
            writeJson(res, 200, {
              jsonrpc: '2.0',
              id,
              error: { code: -32602, message: 'Missing tool name' },
            })
            return
          }

          try {
            const output = await callRendererTool(server, params.name, params.arguments ?? {})
            const text = typeof output === 'string' ? output : JSON.stringify(output, null, 2)
            writeJson(res, 200, {
              jsonrpc: '2.0',
              id,
              result: {
                content: [{ type: 'text', text }],
                isError: false,
              },
            })
          } catch (error) {
            writeJson(res, 200, {
              jsonrpc: '2.0',
              id,
              result: {
                content: [
                  {
                    type: 'text',
                    text: error instanceof Error ? error.message : String(error),
                  },
                ],
                isError: true,
              },
            })
          }
          return
        }

        writeJson(res, 200, {
          jsonrpc: '2.0',
          id,
          error: { code: -32601, message: `Method not found: ${rpc.method}` },
        })
      }

      server.middlewares.use((req, res, next) => {
        const url = req.url?.split('?')[0] ?? ''
        if (url !== '/__webmcp/mcp' && url !== '/__webmcp/status') {
          next()
          return
        }
        void handleWebMcpRequest(req, res).catch((error: unknown) => {
          writeJson(res, 500, {
            error: error instanceof Error ? error.message : String(error),
          })
        })
      })
    },
  }
}
