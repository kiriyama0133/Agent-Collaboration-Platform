import type { AnyDefinedUiExtension } from '@kiriyama-agent/plugin-tool'
import {
  ALL_MICRO_APPS,
  detectCurrentToolPlatform,
  type ToolAppId,
  type ToolAppScope,
  type ToolPlatform,
  type ToolVisibilityFilter,
} from './contract'

export interface PluginUiProvider {
  readonly id: string
  readonly pluginId: string
  readonly appIds?: readonly ToolAppScope[]
  readonly platforms?: readonly ToolPlatform[]
  readonly getConfig?: () => Record<string, unknown>
  readonly extensions: readonly AnyDefinedUiExtension[]
}

export interface RegisteredPluginUiExtension {
  readonly key: string
  readonly providerId: string
  readonly pluginId: string
  readonly id: string
  readonly slot: string
  readonly order: number
  readonly component: AnyDefinedUiExtension['component']
  readonly getConfig: () => Record<string, unknown>
}

function normalizeFilter(target?: ToolAppId | ToolVisibilityFilter): ToolVisibilityFilter | undefined {
  if (typeof target === 'string') return { appId: target }
  return target
}

function isUiExtensionAllowed(
  ext: AnyDefinedUiExtension,
  provider: PluginUiProvider,
  filter?: ToolVisibilityFilter
): boolean {
  const effectivePlatform = filter?.platform ?? detectCurrentToolPlatform()
  const allowedPlatforms = ext.platforms ?? provider.platforms
  if (allowedPlatforms && allowedPlatforms.length > 0 && !allowedPlatforms.includes(effectivePlatform)) {
    return false
  }

  if (filter?.appId) {
    const scope = ext.appIds ?? provider.appIds
    if (scope && scope.length > 0 && !scope.includes(ALL_MICRO_APPS) && !scope.includes(filter.appId)) {
      return false
    }
  }

  return true
}

export class PluginUiRegistry {
  private readonly providers = new Map<string, PluginUiProvider>()
  private readonly listeners = new Set<() => void>()

  register(provider: PluginUiProvider): () => void {
    this.providers.set(provider.id, provider)
    this.notify()
    return () => {
      if (this.providers.get(provider.id) === provider) {
        this.unregister(provider.id)
      }
    }
  }

  unregister(providerId: string): void {
    if (!this.providers.delete(providerId)) return
    this.notify()
  }

  hasProvider(providerId: string): boolean {
    return this.providers.has(providerId)
  }

  getExtensions(slot: string, target?: ToolAppId | ToolVisibilityFilter): RegisteredPluginUiExtension[] {
    const filter = normalizeFilter(target)
    const targetSlot = slot.trim()
    const items: RegisteredPluginUiExtension[] = []

    for (const [providerId, provider] of this.providers) {
      const getConfig = provider.getConfig ?? (() => ({}))
      for (const ext of provider.extensions) {
        if (ext.slot !== targetSlot) continue
        if (!isUiExtensionAllowed(ext, provider, filter)) continue
        items.push({
          key: `${provider.pluginId}:${ext.id}`,
          providerId,
          pluginId: provider.pluginId,
          id: ext.id,
          slot: ext.slot,
          order: ext.order,
          component: ext.component,
          getConfig,
        })
      }
    }

    items.sort((a, b) => a.order - b.order)
    return items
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

const PLUGIN_UI_REGISTRY_KEY = Symbol.for('@agent/tools/plugin-ui-registry')
const globalUiBag = globalThis as Record<PropertyKey, unknown>

export const pluginUiRegistry: PluginUiRegistry =
  (globalUiBag[PLUGIN_UI_REGISTRY_KEY] as PluginUiRegistry | undefined) ??
  ((globalUiBag[PLUGIN_UI_REGISTRY_KEY] = new PluginUiRegistry()) as PluginUiRegistry)
