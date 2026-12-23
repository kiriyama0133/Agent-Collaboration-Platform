<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { Button, NumberInput, Switch, toaster } from '@agent/design-system'
import {
  DATABASE_DEFAULT_PORTS,
  type DatabaseConfig,
  type DatabaseConnectionStatus,
  type DatabaseEngine,
} from '@agent/platform'
import { AlertCircle, CheckCircle2, Loader2, PlugZap, Save, ShieldCheck, Sparkles } from 'lucide-vue-next'
import {
  DATABASE_ENGINE_LIST,
  useDatabaseConnection,
} from '../../composables/useDatabaseConnection'
import DatabaseIcon from '../DatabaseIcon.vue'

const { config, status, saving, testing, available, init, save, testConnection } =
  useDatabaseConnection()

const form = reactive<DatabaseConfig>({ ...config.value })
const testResult = ref<DatabaseConnectionStatus | null>(null)

function syncFromStore(source: DatabaseConfig) {
  form.enabled = source.enabled
  form.engine = source.engine
  form.host = source.host
  form.port = source.port
  form.database = source.database
  form.username = source.username
  form.password = ''
  form.hasPassword = source.hasPassword
  form.ssl = source.ssl
  form.pgvectorEnabled = source.pgvectorEnabled
  form.heartbeatIntervalSeconds = source.heartbeatIntervalSeconds
  form.maxConnections = source.maxConnections
}

watch(
  config,
  (next) => {
    syncFromStore(next)
  },
  { immediate: true }
)

onMounted(() => {
  void init()
})

function selectEngine(engine: DatabaseEngine) {
  if (form.engine === engine) return
  form.engine = engine
  form.port = DATABASE_DEFAULT_PORTS[engine]
  if (engine === 'postgresql' && !form.database) {
    form.database = 'postgres'
    form.username = form.username || 'postgres'
  }
  testResult.value = null
}

const isSqlite = computed(() => form.engine === 'sqlite')
const isPostgres = computed(() => form.engine === 'postgresql')
const displayStatus = computed(() => testResult.value ?? status.value)

async function handleTest() {
  const result = await testConnection({
    engine: form.engine,
    host: form.host,
    port: form.port,
    database: form.database,
    username: form.username,
    password: form.password,
    ssl: form.ssl,
    pgvectorEnabled: form.pgvectorEnabled,
    heartbeatIntervalSeconds: form.heartbeatIntervalSeconds,
    maxConnections: form.maxConnections,
  })
  testResult.value = result

  if (result.state === 'connected') {
    toaster.create({
      type: result.error ? 'warning' : 'success',
      title: result.error ? '数据库已连接（扩展提醒）' : '数据库连接成功',
      description:
        result.error ??
        [
          result.serverVersion,
          result.pgvectorVersion ? `pgvector v${result.pgvectorVersion}` : null,
          typeof result.latencyMs === 'number' ? `${result.latencyMs}ms` : null,
        ]
          .filter(Boolean)
          .join(' · '),
    })
  } else {
    toaster.create({
      type: 'error',
      title: '数据库连接失败',
      description: result.error ?? '请检查主机、端口、用户名与密码是否正确。',
    })
  }
}

async function handleSave() {
  const saved = await save({
    enabled: form.enabled,
    engine: form.engine,
    host: form.host,
    port: form.port,
    database: form.database,
    username: form.username,
    password: form.password,
    ssl: form.ssl,
    pgvectorEnabled: form.pgvectorEnabled,
    heartbeatIntervalSeconds: form.heartbeatIntervalSeconds,
    maxConnections: form.maxConnections,
  })
  if (!saved) return
  testResult.value = null
  toaster.create({
    type: 'success',
    title: '数据库配置已保存',
    description: form.enabled ? '正在自动检测数据库连接状态…' : '外部数据库连接已停用',
  })
}

const inputClass =
  'h-8 w-full rounded-lg border border-border bg-background px-2.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60 disabled:opacity-50'
</script>

<template>
  <div class="space-y-5 px-6 py-5">
    <!-- 顶部启用开关与实时状态 -->
    <div class="flex items-center justify-between gap-4 rounded-xl border border-border bg-muted/25 px-4 py-3">
      <div class="min-w-0 space-y-0.5">
        <div class="flex items-center gap-2">
          <span class="text-sm font-medium text-foreground">外部数据库连接</span>
          <span
            v-if="displayStatus.state === 'connected'"
            class="inline-flex items-center gap-1 rounded-full bg-emerald-500/12 px-2 py-0.5 text-[10.5px] font-medium text-emerald-600 dark:text-emerald-400"
          >
            <span class="size-1.5 rounded-full bg-emerald-500" />
            <span>已连接</span>
            <span v-if="typeof displayStatus.latencyMs === 'number'" class="font-mono">
              {{ displayStatus.latencyMs }}ms
            </span>
          </span>
          <span
            v-else-if="displayStatus.state === 'connecting'"
            class="inline-flex items-center gap-1 rounded-full bg-amber-500/12 px-2 py-0.5 text-[10.5px] font-medium text-amber-600 dark:text-amber-400"
          >
            <Loader2 class="size-3 animate-spin" />
            <span>连接中</span>
          </span>
          <span
            v-else-if="displayStatus.state === 'error'"
            class="inline-flex items-center gap-1 rounded-full bg-destructive/12 px-2 py-0.5 text-[10.5px] font-medium text-destructive"
          >
            <span class="size-1.5 rounded-full bg-destructive" />
            <span>连接失败</span>
          </span>
        </div>
        <p class="text-xs text-muted-foreground">
          密码使用系统级安全存储（safeStorage）加密落盘，支持 PostgreSQL + pgvector 向量存储探测。
        </p>
      </div>
      <Switch v-model="form.enabled" :disabled="!available" />
    </div>

    <p
      v-if="!available"
      class="rounded-xl border border-dashed border-border px-4 py-3 text-xs text-muted-foreground"
    >
      数据库连接与加密配置仅在桌面端宿主环境下可用。
    </p>

    <template v-else>
      <!-- 数据库类型选择（Devicon 彩色图标） -->
      <div class="space-y-2">
        <div class="flex items-center justify-between">
          <span class="text-xs font-medium text-foreground">数据库类型</span>
          <span class="text-[11px] text-muted-foreground">图标来源：Devicon CDN（离线自动回退）</span>
        </div>
        <div class="grid grid-cols-3 gap-2">
          <button
            v-for="item in DATABASE_ENGINE_LIST"
            :key="item.id"
            type="button"
            class="flex cursor-pointer items-center gap-2.5 rounded-xl border px-3 py-2.5 text-left transition-colors"
            :class="
              form.engine === item.id
                ? 'border-primary bg-primary/8 text-foreground shadow-2xs'
                : 'border-border bg-background text-muted-foreground hover:border-primary/40 hover:text-foreground'
            "
            @click="selectEngine(item.id)"
          >
            <DatabaseIcon :engine="item.id" size-class="size-5" />
            <div class="min-w-0 flex-1">
              <div class="truncate text-xs font-medium text-foreground">{{ item.label }}</div>
              <div v-if="item.badge" class="mt-0.5 inline-flex items-center gap-0.5 font-mono text-[10px] text-primary">
                <Sparkles class="size-2.5" />
                <span>{{ item.badge }}</span>
              </div>
              <div v-else-if="item.defaultPort > 0" class="font-mono text-[10px] text-muted-foreground">
                :{{ item.defaultPort }}
              </div>
              <div v-else class="text-[10px] text-muted-foreground">本地文件</div>
            </div>
          </button>
        </div>
      </div>

      <!-- 连接参数表单 -->
      <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <label v-if="!isSqlite" class="space-y-1">
          <span class="block text-xs font-medium text-foreground">主机地址（Host）</span>
          <input v-model="form.host" type="text" placeholder="127.0.0.1" :class="inputClass" />
        </label>

        <label v-if="!isSqlite" class="space-y-1">
          <span class="block text-xs font-medium text-foreground">端口（Port）</span>
          <NumberInput
            :model-value="form.port"
            :min="1"
            :max="65535"
            :step="1"
            class="w-full"
            @commit="(val) => (form.port = val)"
          />
        </label>

        <label :class="isSqlite ? 'sm:col-span-2 space-y-1' : 'space-y-1'">
          <span class="block text-xs font-medium text-foreground">
            {{ isSqlite ? '数据库文件路径' : '数据库名（Database）' }}
          </span>
          <input
            v-model="form.database"
            type="text"
            :placeholder="isSqlite ? 'E:\\data\\app.db' : 'postgres'"
            :class="inputClass"
          />
        </label>

        <label class="space-y-1">
          <span class="block text-xs font-medium text-foreground">心跳检测间隔（秒，0 为关闭）</span>
          <NumberInput
            :model-value="form.heartbeatIntervalSeconds"
            :min="0"
            :max="300"
            :step="5"
            class="w-full"
            @commit="(val) => (form.heartbeatIntervalSeconds = val)"
          />
        </label>

        <label v-if="!isSqlite" class="space-y-1">
          <span class="block text-xs font-medium text-foreground">用户名（Username）</span>
          <input v-model="form.username" type="text" placeholder="postgres" :class="inputClass" />
        </label>

        <label v-if="!isSqlite" class="space-y-1">
          <span class="block text-xs font-medium text-foreground">密码（Password）</span>
          <input
            v-model="form.password"
            type="password"
            autocomplete="new-password"
            :placeholder="form.hasPassword ? '已保存加密密码，留空沿用当前密码' : '输入数据库密码'"
            :class="inputClass"
          />
        </label>
      </div>

      <!-- 扩展与安全开关 -->
      <div v-if="!isSqlite" class="space-y-2.5 rounded-xl border border-border bg-background p-3.5">
        <div v-if="isPostgres" class="flex items-center justify-between gap-4">
          <div class="min-w-0">
            <div class="flex items-center gap-1.5 text-xs font-medium text-foreground">
              <Sparkles class="size-3.5 text-primary" />
              <span>启用 pgvector 向量扩展检测</span>
            </div>
            <p class="mt-0.5 text-[11px] text-muted-foreground">
              连接时自动查询 <code class="font-mono">pg_extension</code> 确认 <code class="font-mono">vector</code> 扩展版本。
            </p>
          </div>
          <Switch v-model="form.pgvectorEnabled" />
        </div>

        <div
          class="flex items-center justify-between gap-4"
          :class="isPostgres ? 'border-t border-border/70 pt-2.5' : ''"
        >
          <div class="min-w-0">
            <div class="flex items-center gap-1.5 text-xs font-medium text-foreground">
              <ShieldCheck class="size-3.5 text-muted-foreground" />
              <span>启用 SSL / TLS 加密传输</span>
            </div>
            <p class="mt-0.5 text-[11px] text-muted-foreground">
              远程云数据库建议开启；本地开发数据库一般关闭。
            </p>
          </div>
          <Switch v-model="form.ssl" />
        </div>
      </div>

      <!-- 探测结果反馈条 -->
      <div
        v-if="displayStatus.state === 'connected' || displayStatus.state === 'error'"
        class="flex items-start gap-2 rounded-xl border px-3.5 py-2.5 text-xs"
        :class="
          displayStatus.state === 'connected' && !displayStatus.error
            ? 'border-emerald-500/30 bg-emerald-500/8 text-emerald-700 dark:text-emerald-300'
            : displayStatus.state === 'connected' && displayStatus.error
              ? 'border-amber-500/30 bg-amber-500/8 text-amber-700 dark:text-amber-300'
              : 'border-destructive/30 bg-destructive/8 text-destructive'
        "
      >
        <CheckCircle2
          v-if="displayStatus.state === 'connected' && !displayStatus.error"
          class="mt-0.5 size-4 shrink-0"
        />
        <AlertCircle v-else class="mt-0.5 size-4 shrink-0" />
        <div class="min-w-0 space-y-0.5">
          <div class="font-medium">
            <template v-if="displayStatus.state === 'connected'">
              {{ displayStatus.serverVersion || displayStatus.engine }}
              <span v-if="displayStatus.pgvectorVersion" class="ml-1.5 rounded bg-primary/15 px-1.5 py-0.5 font-mono text-[10px] text-primary">
                pgvector {{ displayStatus.pgvectorVersion }}
              </span>
              <span v-if="typeof displayStatus.latencyMs === 'number'" class="ml-1.5 font-mono opacity-80">
                ({{ displayStatus.latencyMs }}ms)
              </span>
            </template>
            <template v-else>连接失败</template>
          </div>
          <p v-if="displayStatus.error" class="break-all text-[11px] opacity-90">
            {{ displayStatus.error }}
          </p>
        </div>
      </div>

      <!-- 操作按钮 -->
      <div class="flex items-center justify-end gap-2 pt-1">
        <Button variant="outline" size="sm" :disabled="testing || saving" @click="handleTest">
          <Loader2 v-if="testing" class="size-3.5 animate-spin" />
          <PlugZap v-else class="size-3.5" />
          <span>测试连接</span>
        </Button>
        <Button size="sm" :disabled="saving" @click="handleSave">
          <Loader2 v-if="saving" class="size-3.5 animate-spin" />
          <Save v-else class="size-3.5" />
          <span>保存配置</span>
        </Button>
      </div>
    </template>
  </div>
</template>
