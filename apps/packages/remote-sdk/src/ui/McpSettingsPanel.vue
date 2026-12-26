<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { Badge, Button, Switch, toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import type { MafMcpServerDto, MafMcpTransport } from '@agent/platform'
import type { McpServerPreset } from '../contracts/mcp'
import type { MafClient } from '../interfaces/maf'

const props = withDefaults(
  defineProps<{
    client: MafClient
    presets?: McpServerPreset[]
  }>(),
  {
    presets: () => [],
  }
)

const { t } = useI18n()

const FIELD_CLASS =
  'w-full rounded-md border border-input bg-background px-3 py-1.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25'

const servers = ref<MafMcpServerDto[]>([])
const loading = ref(false)
const saving = ref(false)
const applyingPresetId = ref<string | null>(null)
const formOpen = ref(false)

const form = reactive<{
  id: string
  name: string
  transport: MafMcpTransport
  command: string
  argsText: string
  envText: string
  endpoint: string
  headersText: string
  enabled: boolean
}>({
  id: '',
  name: '',
  transport: 'stdio',
  command: '',
  argsText: '',
  envText: '',
  endpoint: '',
  headersText: '',
  enabled: true,
})

function parseLinesToList(raw: string): string[] {
  return raw
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean)
}

function parseKeyValueLines(raw: string): Record<string, string> {
  const result: Record<string, string> = {}
  for (const line of parseLinesToList(raw)) {
    const idx = line.indexOf('=')
    if (idx <= 0) continue
    const key = line.slice(0, idx).trim()
    const val = line.slice(idx + 1).trim()
    if (key) result[key] = val
  }
  return result
}

function formatKeyValueLines(map: Record<string, string> | undefined): string {
  if (!map) return ''
  return Object.entries(map)
    .map(([k, v]) => `${k}=${v}`)
    .join('\n')
}

function statusBadgeVariant(
  status: MafMcpServerDto['status']
): 'default' | 'secondary' | 'destructive' | 'outline' {
  switch (status) {
    case 'connected':
      return 'default'
    case 'error':
      return 'destructive'
    case 'disabled':
      return 'outline'
    default:
      return 'secondary'
  }
}

function statusLabel(server: MafMcpServerDto): string {
  switch (server.status) {
    case 'connected':
      return t('mcpSettings.status.connected', { count: server.toolCount })
    case 'error':
      return t('mcpSettings.status.error')
    case 'disabled':
      return t('mcpSettings.status.disabled')
    default:
      return t('mcpSettings.status.idle')
  }
}

function isPresetInstalled(preset: McpServerPreset): boolean {
  return servers.value.some((server) => {
    if (server.id === preset.id) return true
    if (preset.transport === 'stdio' && server.transport === 'stdio') {
      return (
        server.command === preset.command &&
        server.args.join(' ') === (preset.args ?? []).join(' ')
      )
    }
    if (preset.endpoint && server.endpoint) {
      return server.endpoint.replace(/\/+$/, '') === preset.endpoint.replace(/\/+$/, '')
    }
    return false
  })
}

const availablePresets = computed(() =>
  props.presets.filter((preset) => !isPresetInstalled(preset))
)

const builtinIds = computed(
  () => new Set(props.presets.filter((p) => p.builtin).map((p) => p.id))
)

function resetForm(server?: MafMcpServerDto) {
  form.id = server?.id ?? ''
  form.name = server?.name ?? ''
  form.transport = server?.transport ?? 'stdio'
  form.command = server?.command ?? ''
  form.argsText = (server?.args ?? []).join('\n')
  form.envText = formatKeyValueLines(server?.env)
  form.endpoint = server?.endpoint ?? ''
  form.headersText = formatKeyValueLines(server?.headers)
  form.enabled = server?.enabled ?? true
}

async function load() {
  if (!props.client.bridge.isAvailable) return
  loading.value = true
  try {
    servers.value = await props.client.listMcpServers()
  } catch (error) {
    toaster.error({
      title: t('mcpSettings.toast.loadFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  } finally {
    loading.value = false
  }
}

function openCreate() {
  resetForm()
  formOpen.value = true
}

function openEdit(server: MafMcpServerDto) {
  resetForm(server)
  formOpen.value = true
}

async function saveForm() {
  if (!form.name.trim()) {
    toaster.warning({ title: t('mcpSettings.toast.nameRequired') })
    return
  }
  saving.value = true
  try {
    const isStdio = form.transport === 'stdio'
    const saved = await props.client.upsertMcpServer({
      id: form.id || null,
      name: form.name.trim(),
      transport: form.transport,
      command: isStdio ? form.command.trim() : null,
      args: isStdio ? parseLinesToList(form.argsText) : null,
      env: isStdio ? parseKeyValueLines(form.envText) : null,
      endpoint: isStdio ? null : form.endpoint.trim(),
      headers: isStdio ? null : parseKeyValueLines(form.headersText),
      enabled: form.enabled,
    })
    const idx = servers.value.findIndex((item) => item.id === saved.id)
    if (idx >= 0) servers.value.splice(idx, 1, saved)
    else servers.value.unshift(saved)

    formOpen.value = false
    if (saved.status === 'error' && saved.lastError) {
      toaster.warning({
        title: t('mcpSettings.toast.savedWithError', { name: saved.name }),
        description: saved.lastError,
      })
    } else {
      toaster.success({
        title: t('mcpSettings.toast.saved', { name: saved.name }),
        description:
          saved.status === 'connected'
            ? t('mcpSettings.toast.toolsDiscovered', { count: saved.toolCount })
            : undefined,
      })
    }
  } catch (error) {
    toaster.error({
      title: t('mcpSettings.toast.saveFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  } finally {
    saving.value = false
  }
}

async function toggleServer(server: MafMcpServerDto) {
  try {
    const updated = await props.client.setMcpServerEnabled(server.id, !server.enabled)
    const idx = servers.value.findIndex((item) => item.id === updated.id)
    if (idx >= 0) servers.value.splice(idx, 1, updated)
  } catch (error) {
    toaster.error({
      title: t('mcpSettings.toast.toggleFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function deleteServer(server: MafMcpServerDto) {
  try {
    const removed = await props.client.removeMcpServer(server.id)
    if (removed) {
      servers.value = servers.value.filter((item) => item.id !== server.id)
      toaster.success({ title: t('mcpSettings.toast.removed', { name: server.name }) })
    }
  } catch (error) {
    toaster.error({
      title: t('mcpSettings.toast.removeFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function applyPreset(preset: McpServerPreset) {
  applyingPresetId.value = preset.id
  try {
    const isStdio = preset.transport === 'stdio'
    const saved = await props.client.upsertMcpServer({
      id: preset.id,
      name: preset.name,
      transport: preset.transport,
      command: isStdio ? (preset.command ?? null) : null,
      args: isStdio ? (preset.args ?? []) : null,
      env: isStdio ? (preset.env ?? {}) : null,
      endpoint: isStdio ? null : (preset.endpoint ?? null),
      headers: isStdio ? null : (preset.headers ?? {}),
      enabled: true,
    })
    const idx = servers.value.findIndex((item) => item.id === saved.id)
    if (idx >= 0) servers.value.splice(idx, 1, saved)
    else servers.value.unshift(saved)

    if (saved.status === 'error' && saved.lastError) {
      toaster.warning({
        title: t('mcpSettings.toast.presetAddedWithError', { name: saved.name }),
        description: saved.lastError,
      })
    } else {
      toaster.success({
        title: t('mcpSettings.toast.presetEnabled', { name: saved.name }),
        description:
          saved.status === 'connected'
            ? t('mcpSettings.toast.toolsDiscovered', { count: saved.toolCount })
            : undefined,
      })
    }
  } catch (error) {
    toaster.error({
      title: t('mcpSettings.toast.presetFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  } finally {
    applyingPresetId.value = null
  }
}

onMounted(() => {
  void load()
})
</script>

<template>
  <div v-if="!client.bridge.isAvailable" class="p-6 text-xs text-muted-foreground">
    {{ t('mcpSettings.desktopOnly') }}
  </div>

  <div v-else class="space-y-4 p-6">
    <div class="flex items-start justify-between gap-4">
      <div class="space-y-1">
        <p class="text-sm font-medium text-foreground">{{ t('mcpSettings.title') }}</p>
        <p class="text-xs leading-relaxed text-muted-foreground">
          {{ t('mcpSettings.subtitle') }}
        </p>
      </div>
      <Button v-if="!formOpen" size="sm" @click="openCreate">
        {{ t('mcpSettings.addButton') }}
      </Button>
    </div>

    <div
      v-if="availablePresets.length > 0"
      class="space-y-2 rounded-xl border border-border/80 bg-muted/20 p-3.5"
    >
      <p class="text-xs font-medium text-foreground">{{ t('mcpSettings.presetsTitle') }}</p>
      <div class="space-y-2">
        <div
          v-for="preset in availablePresets"
          :key="preset.id"
          class="flex items-center justify-between gap-3 rounded-lg border border-border/70 bg-card px-3 py-2"
        >
          <div class="min-w-0 flex-1 space-y-0.5">
            <div class="flex items-center gap-1.5">
              <span class="text-xs font-medium text-foreground">{{ preset.name }}</span>
              <Badge variant="outline" class="font-mono text-[10px]">
                {{ preset.transport }}
              </Badge>
            </div>
            <p class="text-[11px] text-muted-foreground">{{ preset.description }}</p>
          </div>
          <Button
            variant="outline"
            size="sm"
            class="h-7 shrink-0 px-2.5 text-xs"
            :disabled="applyingPresetId !== null"
            @click="void applyPreset(preset)"
          >
            {{
              applyingPresetId === preset.id
                ? t('mcpSettings.presetApplying')
                : t('mcpSettings.presetApply')
            }}
          </Button>
        </div>
      </div>
    </div>

    <form
      v-if="formOpen"
      class="space-y-3 rounded-xl border border-border bg-muted/25 p-4"
      @submit.prevent="void saveForm()"
    >
      <div class="grid gap-3 sm:grid-cols-2">
        <div class="space-y-1">
          <label class="text-xs font-medium text-foreground">
            {{ t('mcpSettings.form.name') }}
          </label>
          <input
            v-model="form.name"
            type="text"
            :placeholder="t('mcpSettings.form.namePlaceholder')"
            :class="FIELD_CLASS"
          />
        </div>
        <div class="space-y-1">
          <label class="text-xs font-medium text-foreground">
            {{ t('mcpSettings.form.transport') }}
          </label>
          <select v-model="form.transport" :class="FIELD_CLASS">
            <option value="stdio">{{ t('mcpSettings.form.transportStdio') }}</option>
            <option value="http">{{ t('mcpSettings.form.transportHttp') }}</option>
            <option value="streamable-http">
              {{ t('mcpSettings.form.transportStreamableHttp') }}
            </option>
            <option value="sse">{{ t('mcpSettings.form.transportSse') }}</option>
          </select>
        </div>
      </div>

      <div v-if="form.transport === 'stdio'" class="space-y-3">
        <div class="space-y-1">
          <label class="text-xs font-medium text-foreground">
            {{ t('mcpSettings.form.command') }}
          </label>
          <input
            v-model="form.command"
            type="text"
            :placeholder="t('mcpSettings.form.commandPlaceholder')"
            :class="`${FIELD_CLASS} font-mono`"
          />
        </div>
        <div class="grid gap-3 sm:grid-cols-2">
          <div class="space-y-1">
            <label class="text-xs font-medium text-foreground">
              {{ t('mcpSettings.form.args') }}
            </label>
            <textarea
              v-model="form.argsText"
              rows="3"
              :placeholder="t('mcpSettings.form.argsPlaceholder')"
              :class="`${FIELD_CLASS} font-mono`"
            />
          </div>
          <div class="space-y-1">
            <label class="text-xs font-medium text-foreground">
              {{ t('mcpSettings.form.env') }}
            </label>
            <textarea
              v-model="form.envText"
              rows="3"
              :placeholder="t('mcpSettings.form.envPlaceholder')"
              :class="`${FIELD_CLASS} font-mono`"
            />
          </div>
        </div>
      </div>

      <div v-else class="space-y-3">
        <div class="space-y-1">
          <label class="text-xs font-medium text-foreground">
            {{ t('mcpSettings.form.endpoint') }}
          </label>
          <input
            v-model="form.endpoint"
            type="url"
            :placeholder="t('mcpSettings.form.endpointPlaceholder')"
            :class="`${FIELD_CLASS} font-mono`"
          />
        </div>
        <div class="space-y-1">
          <label class="text-xs font-medium text-foreground">
            {{ t('mcpSettings.form.headers') }}
          </label>
          <textarea
            v-model="form.headersText"
            rows="2"
            :placeholder="t('mcpSettings.form.headersPlaceholder')"
            :class="`${FIELD_CLASS} font-mono`"
          />
        </div>
      </div>

      <div class="flex items-center justify-end gap-2 pt-1">
        <Button
          type="button"
          variant="outline"
          size="sm"
          :disabled="saving"
          @click="formOpen = false"
        >
          {{ t('mcpSettings.form.cancel') }}
        </Button>
        <Button type="submit" size="sm" :disabled="saving">
          {{ saving ? t('mcpSettings.form.saving') : t('mcpSettings.form.save') }}
        </Button>
      </div>
    </form>

    <p v-if="loading" class="py-6 text-center text-xs text-muted-foreground">
      {{ t('mcpSettings.loading') }}
    </p>

    <div
      v-else-if="servers.length === 0"
      class="rounded-xl border border-dashed border-border bg-card/40 py-8 text-center text-xs text-muted-foreground"
    >
      {{ t('mcpSettings.empty') }}
    </div>

    <div v-else class="space-y-2.5">
      <div
        v-for="server in servers"
        :key="server.id"
        class="space-y-2 rounded-xl border border-border bg-card p-3.5"
      >
        <div class="flex items-start justify-between gap-3">
          <div class="min-w-0 flex-1 space-y-1">
            <div class="flex flex-wrap items-center gap-1.5">
              <span class="text-sm font-medium text-foreground">{{ server.name }}</span>
              <Badge v-if="builtinIds.has(server.id)" variant="secondary" class="text-[10px]">
                {{ t('mcpSettings.builtinBadge') }}
              </Badge>
              <Badge variant="outline" class="font-mono text-[10px]">
                {{ server.transport }}
              </Badge>
              <Badge :variant="statusBadgeVariant(server.status)" class="text-[10px]">
                {{ statusLabel(server) }}
              </Badge>
            </div>
            <p class="truncate font-mono text-[11px] text-muted-foreground">
              {{
                server.transport === 'stdio'
                  ? [server.command, ...server.args].filter(Boolean).join(' ')
                  : (server.endpoint ?? '')
              }}
            </p>
            <p v-if="server.lastError" class="break-words text-[11px] text-destructive">
              {{ server.lastError }}
            </p>
            <div v-if="server.toolNames.length > 0" class="flex flex-wrap gap-1 pt-0.5">
              <Badge
                v-for="toolName in server.toolNames"
                :key="toolName"
                variant="secondary"
                class="font-mono text-[10px]"
              >
                {{ toolName }}
              </Badge>
            </div>
          </div>

          <div class="flex shrink-0 items-center gap-2">
            <Switch
              :model-value="server.enabled"
              :aria-label="
                server.enabled
                  ? t('mcpSettings.actions.disableAria')
                  : t('mcpSettings.actions.enableAria')
              "
              @update:model-value="void toggleServer(server)"
            />
            <Button variant="ghost" size="sm" class="h-7 px-2 text-xs" @click="openEdit(server)">
              {{ t('mcpSettings.actions.edit') }}
            </Button>
            <Button
              variant="ghost"
              size="sm"
              class="h-7 px-2 text-xs text-destructive hover:text-destructive"
              @click="void deleteServer(server)"
            >
              {{ t('mcpSettings.actions.delete') }}
            </Button>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
