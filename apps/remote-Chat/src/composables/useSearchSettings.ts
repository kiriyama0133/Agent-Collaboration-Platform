import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { toaster } from '@agent/design-system'
import {
  HubConnectionTimeoutError,
  configureSearchProvider,
  createSettingsConnection,
  fetchSearchProviderConfig,
  parseServerError,
  startHubConnection,
  type HubConnection,
  type SearchProviderConfigDto,
} from '@agent/api-client'
import { SEARCH_PROVIDERS, findSearchProvider, type SearchProviderId } from '../constants/searchProviders'

/**
 * 搜索配置与模型配置共用 /hubs/ai，各自建连、各自断开。
 * ApiKey 只停留在内存：读回来的是 hasApiKey 布尔值，留空提交表示沿用旧值。
 */
export function useSearchSettings() {
  const { t, te } = useI18n()

  const providerId = ref<SearchProviderId>(SEARCH_PROVIDERS[0].id)
  const endpoint = ref(SEARCH_PROVIDERS[0].endpoint)
  const maxResults = ref(5)
  const apiKey = ref('')
  const loading = ref(false)
  const saving = ref(false)
  const current = ref<SearchProviderConfigDto | null>(null)

  let connection: HubConnection | null = null

  const provider = computed(() => findSearchProvider(providerId.value))
  const keepsStoredKey = computed(
    () => !!current.value?.hasApiKey && current.value.providerId === providerId.value
  )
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
    if (error instanceof HubConnectionTimeoutError) return t('settings.search.timeout')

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

  function adoptConfig(config: SearchProviderConfigDto) {
    current.value = config
    providerId.value = findSearchProvider(config.providerId).id
    endpoint.value = config.endpoint || findSearchProvider(config.providerId).endpoint
    maxResults.value = config.maxResults
    apiKey.value = ''
  }

  async function load() {
    loading.value = true
    try {
      adoptConfig(await fetchSearchProviderConfig(await ensureConnection()))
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

  /** 换服务商必然换账号，输入框里的旧 Key 不能顺手发过去 */
  function selectProvider(id: SearchProviderId) {
    providerId.value = id
    endpoint.value = findSearchProvider(id).endpoint
    apiKey.value = ''
  }

  async function apply() {
    if (!canApply.value) return

    saving.value = true
    try {
      const config = await configureSearchProvider(await ensureConnection(), {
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

  function disconnect() {
    const active = connection
    connection = null
    if (active) void active.stop()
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
