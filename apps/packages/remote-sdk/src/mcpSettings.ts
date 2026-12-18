import { computed, defineComponent, h, onMounted, reactive, ref, type PropType } from 'vue'
import { Badge, Button, Switch, toaster } from '@agent/design-system'
import type { MafMcpServerDto, MafMcpTransport } from '@agent/platform'
import type { MafClient } from './maf'

export interface McpServerPreset {
  id: string
  name: string
  description: string
  transport: MafMcpTransport
  command?: string
  args?: string[]
  env?: Record<string, string>
  endpoint?: string
  headers?: Record<string, string>
  builtin?: boolean
}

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

function statusBadgeVariant(status: MafMcpServerDto['status']): 'default' | 'secondary' | 'destructive' | 'outline' {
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
      return `已连接 · ${server.toolCount} 工具`
    case 'error':
      return '连接失败'
    case 'disabled':
      return '已禁用'
    default:
      return '按需连接'
  }
}

/**
 * 微应用专属 C# Native MCP 管理面板：
 * 由各微应用自身的 C# Native 模块（Maf.Agent / Maf.Chat / Maf.Design）直接持久化到专属 SQLite 并管理连接池。
 */
export const McpSettingsPanel = defineComponent({
  name: 'McpSettingsPanel',
  props: {
    client: {
      type: Object as PropType<MafClient>,
      required: true,
    },
    presets: {
      type: Array as PropType<McpServerPreset[]>,
      default: () => [],
    },
  },
  setup(props) {
    const servers = ref<MafMcpServerDto[]>([])
    const loading = ref(false)
    const saving = ref(false)
    const applyingPresetId = ref<string | null>(null)
    const formOpen = ref(false)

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
          title: '加载 Native MCP 列表失败',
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
        toaster.warning({ title: '请填写 MCP 服务名称' })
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
            title: `已保存「${saved.name}」，但当前连接失败`,
            description: saved.lastError,
          })
        } else {
          toaster.success({
            title: `已保存 Native MCP 服务「${saved.name}」`,
            description:
              saved.status === 'connected' ? `已发现 ${saved.toolCount} 个 MCP 工具` : undefined,
          })
        }
      } catch (error) {
        toaster.error({
          title: '保存 MCP 服务失败',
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
          title: '切换 MCP 状态失败',
          description: error instanceof Error ? error.message : String(error),
        })
      }
    }

    async function deleteServer(server: MafMcpServerDto) {
      try {
        const removed = await props.client.removeMcpServer(server.id)
        if (removed) {
          servers.value = servers.value.filter((item) => item.id !== server.id)
          toaster.success({ title: `已移除 MCP 服务「${server.name}」` })
        }
      } catch (error) {
        toaster.error({
          title: '移除 MCP 服务失败',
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
            title: `已添加预设「${saved.name}」，但当前连接失败`,
            description: saved.lastError,
          })
        } else {
          toaster.success({
            title: `已启用预设 MCP 服务「${saved.name}」`,
            description:
              saved.status === 'connected' ? `已发现 ${saved.toolCount} 个 MCP 工具` : undefined,
          })
        }
      } catch (error) {
        toaster.error({
          title: '添加预设 MCP 服务失败',
          description: error instanceof Error ? error.message : String(error),
        })
      } finally {
        applyingPresetId.value = null
      }
    }

    onMounted(() => {
      void load()
    })

    const fieldClass =
      'w-full rounded-md border border-input bg-background px-3 py-1.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25'

    return () => {
      if (!props.client.bridge.isAvailable) {
        return h(
          'div',
          { class: 'p-6 text-xs text-muted-foreground' },
          'Native MCP 工具仅在桌面端原生运行时内可用。'
        )
      }

      return h('div', { class: 'space-y-4 p-6' }, [
        h('div', { class: 'flex items-start justify-between gap-4' }, [
          h('div', { class: 'space-y-1' }, [
            h('p', { class: 'text-sm font-medium text-foreground' }, '原生 MCP 服务（C# Native）'),
            h(
              'p',
              { class: 'text-xs leading-relaxed text-muted-foreground' },
              '由当前微应用自身的 C# Native 模块独立管理连接并直接注入模型工具链，与其他微应用严格隔离。'
            ),
          ]),
            !formOpen.value
              ? h(
                  Button,
                  { size: 'sm', onClick: openCreate },
                  { default: () => '添加 MCP 服务' }
                )
              : null,
          ]),

        availablePresets.value.length > 0
          ? h(
              'div',
              { class: 'space-y-2 rounded-xl border border-border/80 bg-muted/20 p-3.5' },
              [
                h(
                  'p',
                  { class: 'text-xs font-medium text-foreground' },
                  '推荐 WebMCP 预设（一键接入）'
                ),
                h(
                  'div',
                  { class: 'space-y-2' },
                  availablePresets.value.map((preset) =>
                    h(
                      'div',
                      {
                        key: preset.id,
                        class:
                          'flex items-center justify-between gap-3 rounded-lg border border-border/70 bg-card px-3 py-2',
                      },
                      [
                        h('div', { class: 'min-w-0 flex-1 space-y-0.5' }, [
                          h('div', { class: 'flex items-center gap-1.5' }, [
                            h(
                              'span',
                              { class: 'text-xs font-medium text-foreground' },
                              preset.name
                            ),
                            h(
                              Badge,
                              { variant: 'outline', class: 'font-mono text-[10px]' },
                              () => preset.transport
                            ),
                          ]),
                          h(
                            'p',
                            { class: 'text-[11px] text-muted-foreground' },
                            preset.description
                          ),
                        ]),
                        h(
                          Button,
                          {
                            variant: 'outline',
                            size: 'sm',
                            class: 'h-7 shrink-0 px-2.5 text-xs',
                            disabled: applyingPresetId.value !== null,
                            onClick: () => {
                              void applyPreset(preset)
                            },
                          },
                          {
                            default: () =>
                              applyingPresetId.value === preset.id ? '接入中…' : '一键接入',
                          }
                        ),
                      ]
                    )
                  )
                ),
              ]
            )
          : null,

        formOpen.value
          ? h(
              'form',
              {
                class: 'space-y-3 rounded-xl border border-border bg-muted/25 p-4',
                onSubmit: (e: Event) => {
                  e.preventDefault()
                  void saveForm()
                },
              },
              [
                h('div', { class: 'grid gap-3 sm:grid-cols-2' }, [
                  h('div', { class: 'space-y-1' }, [
                    h('label', { class: 'text-xs font-medium text-foreground' }, '服务名称'),
                    h('input', {
                      value: form.name,
                      type: 'text',
                      placeholder: '如 GitHub / SQLite / Context7',
                      class: fieldClass,
                      onInput: (e: Event) => {
                        form.name = (e.target as HTMLInputElement).value
                      },
                    }),
                  ]),
                  h('div', { class: 'space-y-1' }, [
                    h('label', { class: 'text-xs font-medium text-foreground' }, '传输协议'),
                    h(
                      'select',
                      {
                        value: form.transport,
                        class: fieldClass,
                        onChange: (e: Event) => {
                          form.transport = (e.target as HTMLSelectElement).value as MafMcpTransport
                        },
                      },
                      [
                        h('option', { value: 'stdio' }, 'Stdio（本地子进程）'),
                        h('option', { value: 'http' }, 'HTTP / SSE（自动协商）'),
                        h('option', { value: 'streamable-http' }, 'Streamable HTTP'),
                        h('option', { value: 'sse' }, 'SSE'),
                      ]
                    ),
                  ]),
                ]),

                form.transport === 'stdio'
                  ? h('div', { class: 'space-y-3' }, [
                      h('div', { class: 'space-y-1' }, [
                        h('label', { class: 'text-xs font-medium text-foreground' }, '启动命令 (Command)'),
                        h('input', {
                          value: form.command,
                          type: 'text',
                          placeholder: '如 npx 或 uvx 或 node',
                          class: `${fieldClass} font-mono`,
                          onInput: (e: Event) => {
                            form.command = (e.target as HTMLInputElement).value
                          },
                        }),
                      ]),
                      h('div', { class: 'grid gap-3 sm:grid-cols-2' }, [
                        h('div', { class: 'space-y-1' }, [
                          h('label', { class: 'text-xs font-medium text-foreground' }, '参数列表（每行一个参数）'),
                          h('textarea', {
                            value: form.argsText,
                            rows: 3,
                            placeholder: '-y\n@modelcontextprotocol/server-memory',
                            class: `${fieldClass} font-mono`,
                            onInput: (e: Event) => {
                              form.argsText = (e.target as HTMLTextAreaElement).value
                            },
                          }),
                        ]),
                        h('div', { class: 'space-y-1' }, [
                          h('label', { class: 'text-xs font-medium text-foreground' }, '环境变量（每行 KEY=VALUE，可选）'),
                          h('textarea', {
                            value: form.envText,
                            rows: 3,
                            placeholder: 'GITHUB_TOKEN=ghp_xxx',
                            class: `${fieldClass} font-mono`,
                            onInput: (e: Event) => {
                              form.envText = (e.target as HTMLTextAreaElement).value
                            },
                          }),
                        ]),
                      ]),
                    ])
                  : h('div', { class: 'space-y-3' }, [
                      h('div', { class: 'space-y-1' }, [
                        h('label', { class: 'text-xs font-medium text-foreground' }, 'Endpoint URL'),
                        h('input', {
                          value: form.endpoint,
                          type: 'url',
                          placeholder: 'https://mcp.example.com/mcp',
                          class: `${fieldClass} font-mono`,
                          onInput: (e: Event) => {
                            form.endpoint = (e.target as HTMLInputElement).value
                          },
                        }),
                      ]),
                      h('div', { class: 'space-y-1' }, [
                        h('label', { class: 'text-xs font-medium text-foreground' }, '请求头（每行 Header=Value，可选）'),
                        h('textarea', {
                          value: form.headersText,
                          rows: 2,
                          placeholder: 'Authorization=Bearer sk-xxx',
                          class: `${fieldClass} font-mono`,
                          onInput: (e: Event) => {
                            form.headersText = (e.target as HTMLTextAreaElement).value
                          },
                        }),
                      ]),
                    ]),

                h('div', { class: 'flex items-center justify-end gap-2 pt-1' }, [
                  h(
                    Button,
                    {
                      type: 'button',
                      variant: 'outline',
                      size: 'sm',
                      disabled: saving.value,
                      onClick: () => {
                        formOpen.value = false
                      },
                    },
                    { default: () => '取消' }
                  ),
                  h(
                    Button,
                    { type: 'submit', size: 'sm', disabled: saving.value },
                    { default: () => (saving.value ? '连接并保存中…' : '保存') }
                  ),
                ]),
              ]
            )
          : null,

        loading.value
          ? h('p', { class: 'py-6 text-center text-xs text-muted-foreground' }, '正在加载 MCP 服务…')
          : servers.value.length === 0
            ? h(
                'div',
                {
                  class:
                    'rounded-xl border border-dashed border-border bg-card/40 py-8 text-center text-xs text-muted-foreground',
                },
                '当前微应用暂未配置任何 MCP 服务。点击右上角「添加 MCP 服务」即可接入 Stdio 或 HTTP/SSE 工具源。'
              )
            : h(
                'div',
                { class: 'space-y-2.5' },
                servers.value.map((server) =>
                  h(
                    'div',
                    {
                      key: server.id,
                      class: 'space-y-2 rounded-xl border border-border bg-card p-3.5',
                    },
                    [
                      h('div', { class: 'flex items-start justify-between gap-3' }, [
                        h('div', { class: 'min-w-0 flex-1 space-y-1' }, [
                          h('div', { class: 'flex flex-wrap items-center gap-1.5' }, [
                            h('span', { class: 'text-sm font-medium text-foreground' }, server.name),
                            builtinIds.value.has(server.id)
                              ? h(
                                  Badge,
                                  { variant: 'secondary', class: 'text-[10px]' },
                                  () => '默认预置'
                                )
                              : null,
                            h(Badge, { variant: 'outline', class: 'font-mono text-[10px]' }, () => server.transport),
                            h(
                              Badge,
                              { variant: statusBadgeVariant(server.status), class: 'text-[10px]' },
                              () => statusLabel(server)
                            ),
                          ]),
                          h(
                            'p',
                            { class: 'truncate font-mono text-[11px] text-muted-foreground' },
                            server.transport === 'stdio'
                              ? [server.command, ...server.args].filter(Boolean).join(' ')
                              : (server.endpoint ?? '')
                          ),
                          server.lastError
                            ? h(
                                'p',
                                { class: 'text-[11px] text-destructive break-words' },
                                server.lastError
                              )
                            : null,
                          server.toolNames.length > 0
                            ? h(
                                'div',
                                { class: 'flex flex-wrap gap-1 pt-0.5' },
                                server.toolNames.map((toolName) =>
                                  h(
                                    Badge,
                                    {
                                      key: toolName,
                                      variant: 'secondary',
                                      class: 'font-mono text-[10px]',
                                    },
                                    () => toolName
                                  )
                                )
                              )
                            : null,
                        ]),
                        h('div', { class: 'flex shrink-0 items-center gap-2' }, [
                          h(Switch, {
                            modelValue: server.enabled,
                            ariaLabel: server.enabled ? '禁用 MCP' : '启用 MCP',
                            'onUpdate:modelValue': () => {
                              void toggleServer(server)
                            },
                          }),
                          h(
                            Button,
                            {
                              variant: 'ghost',
                              size: 'sm',
                              class: 'h-7 px-2 text-xs',
                              onClick: () => openEdit(server),
                            },
                            { default: () => '编辑' }
                          ),
                          h(
                            Button,
                            {
                              variant: 'ghost',
                              size: 'sm',
                              class: 'h-7 px-2 text-xs text-destructive hover:text-destructive',
                              onClick: () => {
                                void deleteServer(server)
                              },
                            },
                            { default: () => '删除' }
                          ),
                        ]),
                      ]),
                    ]
                  )
                )
              ),
      ])
    }
  },
})
