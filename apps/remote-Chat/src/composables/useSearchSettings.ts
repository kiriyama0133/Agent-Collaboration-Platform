import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { toaster } from '@agent/design-system'
import { isMafError, type MafSearchConfigDto } from '@kiriyama-agent/remote-sdk'
import { SEARCH_PROVIDERS, findSearchProvider, type SearchProviderId } from '../constants/searchProviders'
import { bindMafRuntime, getMafClient } from '../services/mafRuntime'

function normalizeEndpoint(endpoint: string): string {
  return endpoint.trim().toLowerCase().replace(/\/+$/, '')
}

const disconnect = () => undefined

export function useSearchSettings() {
  bindMafRuntime()
  const { t, te } = useI18n()

  const providerId = ref<SearchProviderId>(SEARCH_PROVIDERS[0].id)
  const endpoint = ref(SEARCH_PROVIDERS[0].endpoint)
  const maxResults = ref(5)
  const apiKey = ref('')
  const loading = ref(false)
  const saving = ref(false)
  const current = ref<MafSearchConfigDto | null>(null)

  const provider = computed(() => findSearchProvider(providerId.value))
  const keepsStoredKey = computed(() => {
    if (!current.value?.hasApiKey || current.value.providerId !== providerId.value) return false
    const currentEndpoint = current.value.endpoint || findSearchProvider(current.value.providerId).endpoint
    return normalizeEndpoint(currentEndpoint) === normalizeEndpoint(endpoint.value)
  })
  const canApply = computed(
    () =>
      !saving.value &&
      endpoint.value.trim().length > 0 &&
      maxResults.value >= 1 &&
      maxResults.value <= 50 &&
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

  function adoptConfig(config: MafSearchConfigDto) {
    current.value = config
    providerId.value = findSearchProvider(config.providerId).id
    endpoint.value = config.endpoint || findSearchProvider(config.providerId).endpoint
    maxResults.value = config.maxResults
    apiKey.value = ''
  }

  async function load() {
    loading.value = true
    try {
      const snapshot = await getMafClient().snapshot()
      adoptConfig(snapshot.search)
    } catch (error) {
      toaster.create({
        type: 'error',
        title: t('settings.search.loadFailed'),
        description: describe(error),
        duration: 9000,
      })
    } finally {
      loading.value = false
    }
  }

  function selectProvider(id: SearchProviderId) {
    providerId.value = id
    endpoint.value = findSearchProvider(id).endpoint
    apiKey.value = ''
  }

  async function apply() {
    if (!canApply.value) return

    saving.value = true
    try {
      const config = await getMafClient().configureSearch({
        providerId: providerId.value,
        apiKey: apiKey.value.trim(),
        endpoint: endpoint.value.trim(),
        maxResults: maxResults.value,
      })
      current.value = config
      apiKey.value = ''
      toaster.create({
        type: 'success',
        title: t('settings.search.applied'),
        description: `${findSearchProvider(config.providerId).name} · ${config.maxResults}`,
      })
    } catch (error) {
      toaster.create({
        type: 'error',
        title: t('settings.search.applyFailed'),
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
    maxResults,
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
