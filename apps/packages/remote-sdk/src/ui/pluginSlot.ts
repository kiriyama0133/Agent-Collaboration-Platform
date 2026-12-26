import * as VueNamespace from 'vue'
import {
  computed,
  defineComponent,
  Fragment,
  h,
  onBeforeUnmount,
  onMounted,
  ref,
  type PropType,
} from 'vue'
import * as DesignSystemNamespace from '@agent/design-system'
import { pluginUiRegistry } from '@agent/tools'
import {
  PLUGIN_UI_RUNTIME_KEY,
  type PluginUiRuntimeBridge,
} from '@kiriyama-agent/plugin-tool'
import { useRemoteHost } from '../host/context'

/**
 * 在宿主或微应用渲染进程初始化一次共享 UI 运行时桥，
 * 供动态装载（blob: ESM）的插件 UI 扩展复用同一份 Vue 与 Design System 单例。
 */
export function ensurePluginUiRuntime(): PluginUiRuntimeBridge {
  const bag = globalThis as Record<PropertyKey, unknown>
  const existing = bag[PLUGIN_UI_RUNTIME_KEY] as PluginUiRuntimeBridge | undefined
  if (existing) return existing

  const runtime: PluginUiRuntimeBridge = {
    vue: VueNamespace as unknown as Record<string, unknown>,
    designSystem: DesignSystemNamespace as unknown as Record<string, unknown>,
  }
  bag[PLUGIN_UI_RUNTIME_KEY] = runtime
  return runtime
}

/**
 * 微应用可扩展插件 UI 插槽容器（`<PluginSlot slot="composer:toolbar" :context="..." />`）。
 * 当外部插件安装/启用并声明对应 `slot`（及匹配的 `appIds`）时，自动热挂载扩展组件；
 * 禁用或卸载插件后自动卸载。
 */
export const PluginSlot = defineComponent({
  name: 'PluginSlot',
  props: {
    slot: {
      type: String,
      required: true,
    },
    appId: {
      type: String,
      default: undefined,
    },
    context: {
      type: Object as PropType<object>,
      default: () => ({}),
    },
  },
  setup(props) {
    ensurePluginUiRuntime()
    const host = useRemoteHost()
    const version = ref(0)
    let unsubscribe: (() => void) | null = null

    onMounted(() => {
      unsubscribe = pluginUiRegistry.onChange(() => {
        version.value += 1
      })
    })

    onBeforeUnmount(() => {
      unsubscribe?.()
      unsubscribe = null
    })

    const effectiveAppId = computed(() => props.appId ?? host?.appId)

    const extensions = computed(() => {
      void version.value
      return pluginUiRegistry.getExtensions(props.slot, {
        appId: effectiveAppId.value,
      })
    })

    return () => {
      const list = extensions.value
      if (list.length === 0) return null

      return h(
        Fragment,
        list.map((ext) =>
          h(ext.component, {
            key: ext.key,
            pluginId: ext.pluginId,
            appId: effectiveAppId.value ?? '',
            slot: props.slot,
            config: ext.getConfig(),
            context: props.context,
          })
        )
      )
    }
  },
})
