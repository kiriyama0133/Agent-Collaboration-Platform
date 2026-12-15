import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { toaster } from '@agent/design-system'
import { isMafError, type MafAiConfigDto } from '@kiriyama-agent/remote-sdk'
import {
  MODEL_PROVIDERS,
  findProvider,
  type ModelProviderId,
} from '../constants/modelProviders'
import { bindMafRuntime, getMafClient, notifyMafSettingsChanged } from '../services/mafRuntime'

function normalizeEndpoint(endpoint: string): string {
  return endpoint.trim().toLowerCase().replace(/\/+$/, '')
}

const disconnect = () => undefined

export function useModelSettings() {
  bindMafRuntime()
  const { t, te } = useI18n()

  const providerId = ref<ModelProviderId>('openai')
  const endpoint = ref('')
  const modelId = ref('')
  const apiKey = ref('')
  const loading = ref(false)
  const saving = ref(false)
  const current = ref<MafAiConfigDto | null>(null)

  const provider = computed(() => findProvider(providerId.value))
  const keepsStoredKey = computed(
    () =>
      Boolean(current.value?.hasApiKey) &&
      normalizeEndpoint(current.value?.endpoint ?? '') === normalizeEndpoint(endpoint.value)
  )
  const canApply = computed(
    () =>
      !saving.value &&
      endpoint.value.trim().length > 0 &&
      modelId.value.trim().length > 0 &&
      (apiKey.value.trim().length > 0 || keepsStoredKey.value)
  )

  function describe(error: unknown): string | undefined {
    if (!error) return undefined
    if (isMafError(error)) {
      const key = error.code ? `errorCodes.${error.code}` : ''
      return key && te(key) ? t(key) : error.message
    }
    return error instanceof Error ? error.message : String(error)
  }

  function adoptConfig(config: MafAiConfigDto) {
    if (!config.endpoint && !config.modelId) {
      current.value = null
      endpoint.value = ''
      modelId.value = ''
      return
    }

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
      const snapshot = await getMafClient().snapshot()
      adoptConfig(snapshot.ai)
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
      const config = await getMafClient().configureAi({
        endpoint: endpoint.value.trim(),
        apiKey: apiKey.value.trim(),
        modelId: modelId.value.trim(),
      })
      adoptConfig(config)
      apiKey.value = ''
      notifyMafSettingsChanged()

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
    keepsStoredKey,
    load,
    selectProvider,
    apply,
    disconnect,
  }
}
