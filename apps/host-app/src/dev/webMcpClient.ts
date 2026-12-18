import type { Pinia } from 'pinia'

export interface WebMcpToolDefinition {
  name: string
  description: string
  inputSchema: Record<string, unknown>
  execute: (args: Record<string, unknown>) => unknown | Promise<unknown>
}

interface ModelContextLike {
  registerTool?: (tool: WebMcpToolDefinition) => void
  unregisterTool?: (name: string) => void
}

interface ChromePerformanceMemory {
  usedJSHeapSize: number
  totalJSHeapSize: number
  jsHeapSizeLimit: number
}

export interface HostWebMcpTelemetryCounters {
  virtualListResizeCallbacks: number
  virtualListRafFlushes: number
  longTaskCount: number
  totalLongTaskMs: number
  maxLongTaskMs: number
  layoutShiftScore: number
}

const WEBMCP_TELEMETRY_KEY = Symbol.for('@kiriyama-agent/webmcp-telemetry')

export function getWebMcpTelemetryCounters(): HostWebMcpTelemetryCounters {
  const bag = globalThis as Record<PropertyKey, unknown>
  let counters = bag[WEBMCP_TELEMETRY_KEY] as HostWebMcpTelemetryCounters | undefined
  if (!counters) {
    counters = {
      virtualListResizeCallbacks: 0,
      virtualListRafFlushes: 0,
      longTaskCount: 0,
      totalLongTaskMs: 0,
      maxLongTaskMs: 0,
      layoutShiftScore: 0,
    }
    bag[WEBMCP_TELEMETRY_KEY] = counters
  }
  return counters
}

function bytesToMb(bytes: number): number {
  return Math.round((bytes / (1024 * 1024)) * 100) / 100
}

function readHeapMb() {
  const perf = performance as Performance & { memory?: ChromePerformanceMemory }
  if (!perf.memory) return null
  return {
    usedMb: bytesToMb(perf.memory.usedJSHeapSize),
    totalMb: bytesToMb(perf.memory.totalJSHeapSize),
    limitMb: bytesToMb(perf.memory.jsHeapSizeLimit),
  }
}

function estimateValueBytes(value: unknown, seen = new WeakSet<object>(), depth = 0): number {
  if (value === null || value === undefined) return 0
  const kind = typeof value
  if (kind === 'string') return (value as string).length * 2
  if (kind === 'number' || kind === 'boolean') return 8
  if (kind !== 'object') return 0
  if (depth > 6) return 0

  const obj = value as object
  if (seen.has(obj)) return 0
  seen.add(obj)

  if (obj instanceof ArrayBuffer) return obj.byteLength
  if (ArrayBuffer.isView(obj)) return obj.byteLength
  if (obj instanceof Element || obj instanceof Window || obj instanceof Document) return 0

  if (Array.isArray(obj)) {
    let sum = 0
    for (const item of obj) {
      sum += estimateValueBytes(item, seen, depth + 1)
    }
    return sum
  }

  if (obj instanceof Map) {
    let sum = 0
    for (const [k, v] of obj.entries()) {
      sum += estimateValueBytes(k, seen, depth + 1) + estimateValueBytes(v, seen, depth + 1)
    }
    return sum
  }

  if (obj instanceof Set) {
    let sum = 0
    for (const v of obj.values()) {
      sum += estimateValueBytes(v, seen, depth + 1)
    }
    return sum
  }

  let total = 0
  for (const [key, child] of Object.entries(obj as Record<string, unknown>)) {
    if (key.startsWith('$') || key.startsWith('_')) continue
    if (typeof child === 'function') continue
    total += key.length * 2 + estimateValueBytes(child, seen, depth + 1)
  }
  return total
}

function collectPerfSnapshot() {
  const counters = getWebMcpTelemetryCounters()
  const virtualLists = Array.from(document.querySelectorAll<HTMLElement>('[data-virtual-list]')).map(
    (el, index) => {
      const wrapper = el.firstElementChild as HTMLElement | null
      return {
        index,
        visible: el.offsetParent !== null,
        mountedRows: wrapper ? wrapper.childElementCount : 0,
        clientHeightPx: el.clientHeight,
        scrollHeightPx: el.scrollHeight,
        scrollTopPx: Math.round(el.scrollTop),
      }
    }
  )

  const aside = document.querySelector('aside')
  const main = document.querySelector('main')

  return {
    timestamp: new Date().toISOString(),
    heap: readHeapMb(),
    dom: {
      totalNodes: document.getElementsByTagName('*').length,
      sidebarNodes: aside ? aside.getElementsByTagName('*').length : 0,
      mainNodes: main ? main.getElementsByTagName('*').length : 0,
      openDiffViews: document.querySelectorAll('.vue-diff-wrapper').length,
      codeBlocks: document.querySelectorAll('pre, [data-code-block]').length,
    },
    virtualLists,
    telemetry: { ...counters },
  }
}

function inspectPiniaStores(pinia: Pinia, storeIdFilter?: string) {
  const allStates = pinia.state.value
  const filter = storeIdFilter?.trim().toLowerCase()
  const stores: Array<Record<string, unknown>> = []

  for (const [id, rawState] of Object.entries(allStates)) {
    if (filter && !id.toLowerCase().includes(filter)) continue
    const stateObj = (rawState ?? {}) as Record<string, unknown>
    const fieldSizes: Record<string, number> = {}
    const largeFields: string[] = []
    let totalBytes = 0

    for (const [field, val] of Object.entries(stateObj)) {
      const bytes = estimateValueBytes(val)
      fieldSizes[field] = bytes
      totalBytes += bytes
      if (bytes >= 32 * 1024) {
        largeFields.push(`${field} (${Math.round((bytes / 1024) * 10) / 10} KB)`)
      }
    }

    const messages = Array.isArray(stateObj.messages) ? stateObj.messages : undefined
    const stepCount = messages
      ? messages.reduce(
          (acc, m) =>
            acc + (m && typeof m === 'object' && Array.isArray((m as { steps?: unknown[] }).steps)
              ? (m as { steps: unknown[] }).steps.length
              : 0),
          0
        )
      : undefined

    stores.push({
      id,
      estimatedKb: Math.round((totalBytes / 1024) * 10) / 10,
      messageCount: messages?.length,
      stepCount,
      largeFields,
      fieldSizes,
    })
  }

  const sortedStores = stores.toSorted(
    (a, b) => Number(b.estimatedKb ?? 0) - Number(a.estimatedKb ?? 0)
  )
  return {
    storeCount: sortedStores.length,
    stores: sortedStores,
  }
}

function inspectDomLayout(selector: string, limit = 10) {
  const capped = Math.min(50, Math.max(1, Math.round(limit)))
  const nodes = Array.from(document.querySelectorAll<HTMLElement>(selector)).slice(0, capped)

  return {
    selector,
    matchedCount: document.querySelectorAll(selector).length,
    returnedCount: nodes.length,
    elements: nodes.map((el) => {
      const rect = el.getBoundingClientRect()
      const cs = window.getComputedStyle(el)
      return {
        tag: el.tagName.toLowerCase(),
        className: el.className,
        subtreeNodes: el.getElementsByTagName('*').length,
        rect: {
          x: Math.round(rect.x),
          y: Math.round(rect.y),
          width: Math.round(rect.width),
          height: Math.round(rect.height),
        },
        scroll: {
          scrollWidth: el.scrollWidth,
          scrollHeight: el.scrollHeight,
        },
        styles: {
          display: cs.display,
          overflow: cs.overflow,
          contain: cs.contain,
          contentVisibility: cs.contentVisibility,
          transition: cs.transition,
          willChange: cs.willChange,
        },
      }
    }),
  }
}

async function profileInteraction(
  action: 'none' | 'resize_splitter' | 'toggle_traces' | 'scroll_virtual_list' = 'none',
  durationMs = 800
) {
  const cappedDuration = Math.min(5000, Math.max(200, Math.round(durationMs)))
  const before = collectPerfSnapshot()
  const frameDeltas: number[] = []
  let active = true
  let lastTs = performance.now()

  const tick = (now: number) => {
    frameDeltas.push(now - lastTs)
    lastTs = now
    if (active) requestAnimationFrame(tick)
  }
  requestAnimationFrame(tick)

  const splitterPanel =
    action === 'resize_splitter'
      ? Array.from(
          document.querySelectorAll<HTMLElement>('[data-scope="splitter"][data-part="panel"]')
        ).find((el) => el.offsetParent !== null)
      : undefined
  const originalMaxWidth = splitterPanel?.style.maxWidth ?? ''

  const activeList =
    action === 'scroll_virtual_list'
      ? Array.from(document.querySelectorAll<HTMLElement>('[data-virtual-list]')).find(
          (el) => el.offsetParent !== null
        )
      : undefined

  if (action === 'toggle_traces') {
    const buttons = Array.from(
      document.querySelectorAll<HTMLButtonElement>('[data-agent-trace-toggle]')
    ).filter((btn) => btn.offsetParent !== null)
    for (const btn of buttons.slice(0, 5)) {
      btn.click()
    }
    setTimeout(() => {
      for (const btn of buttons.slice(0, 5)) {
        btn.click()
      }
    }, Math.round(cappedDuration / 2))
  }

  const start = performance.now()
  await new Promise<void>((resolve) => {
    const stepTimer = setInterval(() => {
      const elapsed = performance.now() - start
      const progress = Math.min(1, elapsed / cappedDuration)
      if (splitterPanel) {
        const wave = Math.sin(progress * Math.PI * 2) * 48
        const baseW = Math.max(220, splitterPanel.clientWidth)
        splitterPanel.style.maxWidth = `${Math.round(baseW + wave)}px`
      }
      if (activeList && activeList.scrollHeight > activeList.clientHeight) {
        const maxScroll = activeList.scrollHeight - activeList.clientHeight
        activeList.scrollTop = Math.round(
          maxScroll * (0.5 - 0.5 * Math.cos(progress * Math.PI * 2))
        )
      }
      if (elapsed >= cappedDuration) {
        clearInterval(stepTimer)
        resolve()
      }
    }, 32)
  })

  active = false
  if (splitterPanel) {
    splitterPanel.style.maxWidth = originalMaxWidth
  }

  const after = collectPerfSnapshot()
  const sorted = frameDeltas.toSorted((a, b) => a - b)
  const p95 = sorted.length > 0 ? sorted[Math.min(sorted.length - 1, Math.floor(sorted.length * 0.95))]! : 0
  const maxFrame = sorted.length > 0 ? sorted[sorted.length - 1]! : 0
  const droppedFrames = frameDeltas.filter((dt) => dt > 20).length
  const totalSec = cappedDuration / 1000

  return {
    action,
    durationMs: cappedDuration,
    frames: {
      count: frameDeltas.length,
      avgFps: Math.round((frameDeltas.length / totalSec) * 10) / 10,
      p95FrameMs: Math.round(p95 * 100) / 100,
      maxFrameMs: Math.round(maxFrame * 100) / 100,
      droppedFramesOver20Ms: droppedFrames,
    },
    deltas: {
      heapDeltaMb:
        before.heap && after.heap
          ? Math.round((after.heap.usedMb - before.heap.usedMb) * 100) / 100
          : null,
      domNodeDelta: after.dom.totalNodes - before.dom.totalNodes,
      longTasksDuringWindow: after.telemetry.longTaskCount - before.telemetry.longTaskCount,
      longTaskMsDuringWindow:
        Math.round((after.telemetry.totalLongTaskMs - before.telemetry.totalLongTaskMs) * 100) / 100,
      virtualListResizeCallbacksDuringWindow:
        after.telemetry.virtualListResizeCallbacks - before.telemetry.virtualListResizeCallbacks,
      virtualListRafFlushesDuringWindow:
        after.telemetry.virtualListRafFlushes - before.telemetry.virtualListRafFlushes,
    },
    afterSnapshot: after,
  }
}

function simulateHeavyChat(
  pinia: Pinia,
  targetStoreId?: string,
  turns = 20,
  stepsPerTurn = 10
) {
  const allStates = pinia.state.value
  const picked = Object.entries(allStates).find(
    ([id, s]) =>
      (!targetStoreId || id.includes(targetStoreId)) &&
      Boolean(s && typeof s === 'object' && Array.isArray((s as Record<string, unknown>).messages))
  )
  if (!picked) {
    throw new Error(
      `未找到含 messages 数组的已挂载 Store（当前已注册: ${Object.keys(allStates).join(', ')}）`
    )
  }

  const [storeId, storeState] = picked
  const cappedTurns = Math.min(100, Math.max(1, Math.round(turns)))
  const cappedSteps = Math.min(40, Math.max(1, Math.round(stepsPerTurn)))
  const synthetic: Array<Record<string, unknown>> = []
  const now = Date.now()

  for (let t = 0; t < cappedTurns; t += 1) {
    synthetic.push({
      id: `bench-user-${now}-${t}`,
      role: 'user',
      content: `压测第 ${t + 1} 轮：请重构布局、批量更新 35 个节点并输出完整对比说明。`,
      mentions: [],
      status: 'done',
      phase: 'finished',
      steps: [],
      startedAt: now + t * 1000,
    })

    const steps = Array.from({ length: cappedSteps }, (_, s) => ({
      id: `bench-step-${now}-${t}-${s}`,
      kind: s % 3 === 0 ? 'thought' : 'tool',
      status: 'completed',
      content:
        s % 3 === 0
          ? `分析第 ${t + 1}.${s + 1} 步布局约束、间距与语义颜色 token 映射关系。`
          : '',
      toolName: s % 3 === 0 ? undefined : `pencil_update_nodes_${s}`,
      args: s % 3 === 0 ? undefined : { batchIndex: s, count: 12, responseMode: 'summary' },
      result:
        s % 3 === 0
          ? undefined
          : JSON.stringify({ updated: 12, warnings: [], elapsedMs: 14 + s }),
      durationMs: 18 + s * 3,
    }))

    synthetic.push({
      id: `bench-asst-${now}-${t}`,
      role: 'assistant',
      content:
        `### 第 ${t + 1} 轮执行摘要\n\n` +
        `已完成 **${cappedSteps}** 步批量节点更新与样式校准：\n\n` +
        `| 指标 | 更新前 | 更新后 |\n| --- | --- | --- |\n| 节点数 | 120 | 155 |\n| 布局模式 | NONE | VERTICAL |\n\n` +
        '```ts\nexport function applyCardLayout(width: number, gap = 12) {\n  return { width, gap, sizing: "FILL" as const }\n}\n```\n',
      mentions: [],
      status: 'done',
      phase: 'finished',
      steps,
      startedAt: now + t * 1000 + 100,
      durationMs: 1420,
    })
  }

  ;(storeState as { messages: unknown[] }).messages = synthetic
  return {
    ok: true,
    storeId,
    injectedMessages: synthetic.length,
    totalSteps: cappedTurns * cappedSteps,
  }
}

function setupPerformanceObservers(): void {
  if (typeof PerformanceObserver === 'undefined') return
  const counters = getWebMcpTelemetryCounters()
  const supported = PerformanceObserver.supportedEntryTypes ?? []

  if (supported.includes('longtask')) {
    const longTaskObs = new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) {
        counters.longTaskCount += 1
        counters.totalLongTaskMs += entry.duration
        if (entry.duration > counters.maxLongTaskMs) {
          counters.maxLongTaskMs = entry.duration
        }
      }
    })
    longTaskObs.observe({ type: 'longtask', buffered: true })
  }

  if (supported.includes('layout-shift')) {
    const clsObs = new PerformanceObserver((list) => {
      for (const entry of list.getEntries()) {
        const ls = entry as PerformanceEntry & { value?: number; hadRecentInput?: boolean }
        if (!ls.hadRecentInput && typeof ls.value === 'number') {
          counters.layoutShiftScore += ls.value
        }
      }
    })
    clsObs.observe({ type: 'layout-shift', buffered: true })
  }
}

/**
 * 在开发态（`import.meta.env.DEV`）初始化宿主 WebMCP 诊断客户端：
 * 1. 自动向浏览器 `navigator.modelContext`（W3C WebMCP 提案接口）注册诊断工具，若浏览器尚未内置则挂出开发态轻量兼容层；
 * 2. 通过 Vite HMR WebSocket 连接 `vitePluginWebMcp.ts` 暴露的 `http://localhost:<port>/__webmcp/mcp` 标准 MCP 服务端。
 */
export function initDevWebMcp(
  pinia: Pinia,
  switchApp?: (appId: string) => Promise<boolean>
): void {
  setupPerformanceObservers()

  const tools: WebMcpToolDefinition[] = [
    {
      name: 'webmcp_perf_snapshot',
      description:
        'Read live renderer performance telemetry from host-app: V8 JS heap (MB), total & per-region DOM node counts, mounted VirtualList rows, LongTask metrics, and ResizeObserver counters.',
      inputSchema: { type: 'object', properties: {}, additionalProperties: false },
      execute: () => collectPerfSnapshot(),
    },
    {
      name: 'webmcp_inspect_stores',
      description:
        'Inspect all active Pinia stores in the shared renderer singleton, reporting serialized payload byte sizes, message/step counts, and flagging large memory consumers.',
      inputSchema: {
        type: 'object',
        properties: {
          storeIdFilter: { type: 'string' },
        },
        additionalProperties: false,
      },
      execute: (args) =>
        inspectPiniaStores(
          pinia,
          typeof args.storeIdFilter === 'string' ? args.storeIdFilter : undefined
        ),
    },
    {
      name: 'webmcp_inspect_dom_layout',
      description:
        'Inspect live DOM bounding boxes, subtree node counts, scroll sizes, and layout/containment CSS properties for elements matching a CSS selector.',
      inputSchema: {
        type: 'object',
        properties: {
          selector: { type: 'string' },
          limit: { type: 'number' },
        },
        required: ['selector'],
        additionalProperties: false,
      },
      execute: (args) =>
        inspectDomLayout(
          String(args.selector ?? 'body'),
          typeof args.limit === 'number' ? args.limit : 10
        ),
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
          },
          durationMs: { type: 'number' },
        },
        additionalProperties: false,
      },
      execute: (args) =>
        profileInteraction(
          (args.action as 'none' | 'resize_splitter' | 'toggle_traces' | 'scroll_virtual_list') ??
            'none',
          typeof args.durationMs === 'number' ? args.durationMs : 800
        ),
    },
    {
      name: 'webmcp_switch_app',
      description:
        'Switch the active micro-app inside host-app (e.g. "remote-agent", "remote-design", "remote-chat", "tools").',
      inputSchema: {
        type: 'object',
        properties: { appId: { type: 'string' } },
        required: ['appId'],
        additionalProperties: false,
      },
      execute: async (args) => {
        const target = String(args.appId ?? '').trim()
        if (!target) throw new Error('appId 不能为空')
        if (switchApp) {
          const ok = await switchApp(target)
          return { ok, activeApp: target }
        }
        const navBtn = document.querySelector<HTMLButtonElement>(
          `[data-nav-app-id="${CSS.escape(target)}"]`
        )
        if (navBtn) {
          navBtn.click()
          return { ok: true, activeApp: target }
        }
        return { ok: false, error: `未找到微应用导航项 "${target}"` }
      },
    },
    {
      name: 'webmcp_simulate_heavy_chat',
      description:
        'Inject synthetic multi-turn, multi-step AI conversations (with Markdown tables, code blocks, and tool traces) into an active Pinia chat store for instant layout/memory stress benchmarking without burning LLM tokens.',
      inputSchema: {
        type: 'object',
        properties: {
          storeId: { type: 'string' },
          turns: { type: 'number' },
          stepsPerTurn: { type: 'number' },
        },
        additionalProperties: false,
      },
      execute: (args) =>
        simulateHeavyChat(
          pinia,
          typeof args.storeId === 'string' ? args.storeId : undefined,
          typeof args.turns === 'number' ? args.turns : 20,
          typeof args.stepsPerTurn === 'number' ? args.stepsPerTurn : 10
        ),
    },
  ]

  const toolMap = new Map(tools.map((tool) => [tool.name, tool]))

  // 1. 注册到浏览器 WebMCP (navigator.modelContext) 或注入开发态轻量 polyfill
  const nav = navigator as Navigator & { modelContext?: ModelContextLike }
  if (!nav.modelContext) {
    const registry = new Map<string, WebMcpToolDefinition>()
    Object.defineProperty(nav, 'modelContext', {
      configurable: true,
      value: {
        registerTool(tool: WebMcpToolDefinition) {
          registry.set(tool.name, tool)
        },
        unregisterTool(name: string) {
          registry.delete(name)
        },
        listTools() {
          return Array.from(registry.values())
        },
        callTool(name: string, args: Record<string, unknown> = {}) {
          const found = registry.get(name)
          if (!found) throw new Error(`Unknown WebMCP tool: ${name}`)
          return found.execute(args)
        },
      },
    })
  }

  for (const tool of tools) {
    nav.modelContext?.registerTool?.(tool)
  }

  // 2. 连接到 Vite HMR WebSocket 的 /__webmcp/mcp 桥
  if (import.meta.hot) {
    import.meta.hot.send('webmcp:ready', {
      tools: tools.map(({ name, description, inputSchema }) => ({
        name,
        description,
        inputSchema,
      })),
    })

    import.meta.hot.on(
      'webmcp:call',
      async (req: { callId: string; name: string; args?: Record<string, unknown> }) => {
        const found = toolMap.get(req.name)
        if (!found) {
          import.meta.hot?.send('webmcp:result', {
            callId: req.callId,
            ok: false,
            error: `未知的 WebMCP 工具: ${req.name}`,
          })
          return
        }

        try {
          const result = await found.execute(req.args ?? {})
          import.meta.hot?.send('webmcp:result', {
            callId: req.callId,
            ok: true,
            result,
          })
        } catch (error) {
          import.meta.hot?.send('webmcp:result', {
            callId: req.callId,
            ok: false,
            error: error instanceof Error ? error.message : String(error),
          })
        }
      }
    )
  }
}
