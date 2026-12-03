import {
  toOutcome,
  type AgentTool,
  type AgentToolDefinition,
  type AgentToolOutcome,
  type ToolProvider,
} from './contract'

interface ProviderEntry {
  provider: ToolProvider
  unsubscribe?: () => void
}

/**
 * 前端工具注册中心。
 * 统一汇总来自各个 ToolProvider 的工具声明与执行入口，并在工具集合变化时通知订阅者。
 * 在 Module Federation 中配置为 singleton: true，使不同微应用可以向同一注册中心贡献或消费工具。
 */
export class ToolRegistry {
  private readonly providers = new Map<string, ProviderEntry>()
  private readonly listeners = new Set<() => void>()

  /** 注册或替换同 id 的 provider；返回注销函数 */
  register(provider: ToolProvider): () => void {
    const existing = this.providers.get(provider.id)
    existing?.unsubscribe?.()

    const unsubscribe = provider.subscribe?.(() => {
      this.notify()
    })

    this.providers.set(provider.id, { provider, unsubscribe })
    this.notify()

    return () => {
      if (this.providers.get(provider.id)?.provider === provider) {
        this.unregister(provider.id)
      }
    }
  }

  unregister(providerId: string): void {
    const existing = this.providers.get(providerId)
    if (!existing) return

    existing.unsubscribe?.()
    this.providers.delete(providerId)
    this.notify()
  }

  hasProvider(providerId: string): boolean {
    return this.providers.has(providerId)
  }

  /**
   * 汇总所有已注册工具。
   * 同名工具冲突时直接抛错：绝不允许外部扩展（如未来的 MCP）静默覆盖内置工具。
   */
  getTools(): AgentTool[] {
    const result: AgentTool[] = []
    const owners = new Map<string, string>()

    for (const [providerId, { provider }] of this.providers) {
      for (const tool of provider.getTools()) {
        const name = tool.definition.name
        const previousOwner = owners.get(name)
        if (previousOwner) {
          throw new Error(`工具名冲突："${name}" 同时由 "${previousOwner}" 和 "${providerId}" 注册`)
        }
        owners.set(name, providerId)
        result.push(tool)
      }
    }

    return result
  }

  getDefinitions(): AgentToolDefinition[] {
    return this.getTools().map((tool) => tool.definition)
  }

  get(name: string): AgentTool | undefined {
    for (const { provider } of this.providers.values()) {
      const found = provider.getTools().find((tool) => tool.definition.name === name)
      if (found) return found
    }
    return undefined
  }

  async execute(name: string, args: Record<string, unknown>): Promise<AgentToolOutcome> {
    const tool = this.get(name)
    if (!tool) {
      throw new Error(`未注册的工具：${name}`)
    }
    return toOutcome(await tool.execute(args))
  }

  onChange(listener: () => void): () => void {
    this.listeners.add(listener)
    return () => {
      this.listeners.delete(listener)
    }
  }

  private notify(): void {
    for (const listener of this.listeners) {
      listener()
    }
  }
}

/** 全局唯一默认工具注册中心 */
export const toolRegistry = new ToolRegistry()
