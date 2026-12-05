import { computed, ref } from 'vue'
import { setApiBaseUrl } from '@agent/api-client'
import {
  DEFAULT_APP_SETTINGS,
  mergeAppSettings,
  type AppSettings,
  type SettingsBridge,
} from '@agent/platform'

/**
 * 本机设置通道。web 端没有这条通道，配置只活在这一页的内存里。
 * 全局 `agentBridge` 的类型声明在 `@agent/fs/bridge`，宿主不引那个包，所以这里自己窄化一次。
 */
export function getSettingsBridge(): SettingsBridge | undefined {
  if (typeof window === 'undefined') return undefined

  return (window as { agentBridge?: { settings?: SettingsBridge } }).agentBridge?.settings
}

const state = ref<AppSettings>({ ...DEFAULT_APP_SETTINGS })
const loading = ref(false)
const saving = ref(false)
const error = ref<string | null>(null)
let loaded = false

async function load() {
  const transport = getSettingsBridge()
  if (!transport || loaded) return

  loading.value = true
  error.value = null
  try {
    state.value = await transport.get()
    setApiBaseUrl(state.value.server?.serverUrl ?? '')
    loaded = true
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : String(cause)
  } finally {
    loading.value = false
  }
}

/**
 * 保存后立刻用主进程回传的值覆盖本地：clamp 规则只维护一份，
 * 前端再算一遍迟早两边不一致。
 */
async function update(patch: Partial<AppSettings>) {
  const transport = getSettingsBridge()
  if (!transport || saving.value) return

  const previous = state.value
  // 先夹一遍只为让输入框不要闪出一个非法值；真正的裁决在 update 的返回值
  state.value = mergeAppSettings(previous, patch)
  saving.value = true
  error.value = null
  try {
    state.value = await transport.update(patch)
    setApiBaseUrl(state.value.server?.serverUrl ?? '')
  } catch (cause) {
    state.value = previous
    error.value = cause instanceof Error ? cause.message : String(cause)
  } finally {
    saving.value = false
  }
}

export function useAppSettings() {
  return {
    settings: computed(() => state.value),
    loading: computed(() => loading.value),
    saving: computed(() => saving.value),
    error: computed(() => error.value),
    /** 有没有本机设置可存，就看桥给不给这条通道——不单独判断平台 */
    available: computed(() => Boolean(getSettingsBridge())),
    load,
    update,
  }
}
