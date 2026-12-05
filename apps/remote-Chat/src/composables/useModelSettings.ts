import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { toaster } from '@agent/design-system'
import type { ProviderConfig, SettingsBridge } from '@agent/platform'
import {
  HubConnectionTimeoutError,
  configureAiProvider,
  createSettingsConnection,
  fetchAiProviderConfig,
  parseServerError,
  startHubConnection,
  type AiProviderConfigDto,
  type HubConnection,
} from '@agent/api-client'
import {
  MODEL_PROVIDERS,
  findProvider,
  type ModelProviderId,
} from '../constants/modelProviders'

function getSettingsBridge(): SettingsBridge | undefined {
  if (typeof window === 'undefined') return undefined
  return (window as { agentBridge?: { settings?: SettingsBridge } }).agentBridge?.settings
}

function normalizeEndpoint(endpoint: string): string {
  return endpoint.trim().toLowerCase().replace(/\/+$/, '')
}

/**
 * 模型配置走 /hubs/ai：打开设置面板时建连并读当前配置，关闭时断开。
 *
 * ApiKey 后端只在内存里留着，重启就没了；本机把它存在 sqlite 里（桌面端），
 * 打开这个面板时先补推一次，用户不用每次启动都重新粘一遍。
 */
export function useModelSettings() {
  const { t, te } = useI18n()

  const providerId = ref<ModelProviderId>('openai')
  const endpoint = ref('')
  const modelId = ref('')
  const apiKey = ref('')
  const loading = ref(false)
  const saving = ref(false)
  const current = ref<AiProviderConfigDto | null>(null)

  let connection: HubConnection | null = null
  let restored = false

  const provider = computed(() => findProvider(providerId.value))
  const canApply = computed(
    () =>
      !saving.value &&
      endpoint.value.trim().length > 0 &&
      modelId.value.trim().length > 0 &&
      apiKey.value.trim().length > 0
  )

  function describe(error: unknown): string | undefined {
    if (!error) return undefined
    if (error instanceof HubConnectionTimeoutError) return t('settings.model.timeout')

    const { code, message } = parseServerError(error)
    const key = code ? `errorCodes.${code}` : ''
    return key && te(key) ? t(key) : message
  }

  async function ensureConnection(): Promise<HubConnection> {
    if (connection) return connection

    const created = createSettingsConnection()
    await startHubConnection(created)
    connection = created
    return created
  }

  function adoptConfig(config: AiProviderConfigDto) {
    current.value = config
    endpoint.value = config.endpoint
    modelId.value = config.modelId

    const matched = MODEL_PROVIDERS.find(
      (item) => item.endpoint && normalizeEndpoint(item.endpoint) === normalizeEndpoint(config.endpoint)
    )
    providerId.value = matched?.id ?? 'custom'
  }

  /**
   * 把本机存着的 key 推回后端。只在每次挂载后做一次：
   * 后端已经把这份配置拿去跑过模型了，再推一遍只是白跑一次请求。
   */
  async function restoreLocalProvider(active: HubConnection) {
    if (restored) return
    restored = true

    const stored = await getSettingsBridge()
      ?.get()
      .then((settings) => settings.provider)
      .catch(() => undefined)

    if (!stored?.apiKey) return

    // 本机没存地址/模型时沿用后端当前值，别把用户刚看到的配置清空
    endpoint.value = stored.endpoint || endpoint.value
    modelId.value = stored.modelId || modelId.value
    apiKey.value = stored.apiKey

    if (!endpoint.value || !modelId.value) return

    try {
      current.value = await configureAiProvider(active, {
        endpoint: endpoint.value.trim(),
        apiKey: apiKey.value.trim(),
        modelId: modelId.value.trim(),
      })
    } catch {
      // 推不动就留在输入框里，用户按下"应用"时还能看到明确报错
    }
  }

  async function load() {
    loading.value = true
    try {
      const active = await ensureConnection()
      adoptConfig(await fetchAiProviderConfig(active))
      await restoreLocalProvider(active)
    } catch (error) {
      toaster.create({
        type: 'error',
        title: t('settings.model.loadFailed'),
        description: describe(error),
        duration: 9000,
      })
    } finally {
      loading.value = false
    }
  }

  function selectProvider(id: ModelProviderId) {
    providerId.value = id
    const selected = findProvider(id)
    if (selected.endpoint) endpoint.value = selected.endpoint
    if (selected.modelId) modelId.value = selected.modelId
  }

  async function apply() {
    if (!canApply.value) return

    saving.value = true
    try {
      const config = await configureAiProvider(await ensureConnection(), {
        endpoint: endpoint.value.trim(),
        apiKey: apiKey.value.trim(),
        modelId: modelId.value.trim(),
      })
      current.value = config
      await persistProvider()

      toaster.create({
        type: 'success',
        title: t('settings.model.applied'),
        description: `${config.endpoint} · ${config.modelId}`,
      })
    } catch (error) {
      toaster.create({
        type: 'error',
        title: t('settings.model.applyFailed'),
        description: describe(error),
        duration: 9000,
      })
    } finally {
      saving.value = false
    }
  }

  /** 后端只用自己内存里的那份；本机这份是为了下次启动还能把它推回去 */
  async function persistProvider() {
    const stored: ProviderConfig = {
      endpoint: endpoint.value.trim(),
      modelId: modelId.value.trim(),
      apiKey: apiKey.value.trim(),
    }

    await getSettingsBridge()
      ?.update({ provider: stored })
      .catch(() => undefined)
  }

  function disconnect() {
    const active = connection
    connection = null
    if (active) void active.stop()
  }

  return {
    providerId,
    provider,
    endpoint,
    modelId,
    apiKey,
    loading,
    saving,
    canApply,
    current,
    load,
    selectProvider,
    apply,
    disconnect,
  }
}
