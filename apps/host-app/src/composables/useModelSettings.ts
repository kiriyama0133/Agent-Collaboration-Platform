import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { toaster } from '@agent/design-system'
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

function normalizeEndpoint(endpoint: string): string {
  return endpoint.trim().toLowerCase().replace(/\/+$/, '')
}

/**
 * 模型配置走 /hubs/ai：打开设置面板时建连并读当前配置，关闭时断开。
 * ApiKey 只停留在内存，既不入 localStorage 也不从后端取回。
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

  async function load() {
    loading.value = true
    try {
      adoptConfig(await fetchAiProviderConfig(await ensureConnection()))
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
