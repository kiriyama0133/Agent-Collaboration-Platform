import { getCurrentScope, onScopeDispose, watch } from 'vue'
import type { RemoteHostContext } from './hostContract'

export interface RemoteTaskReporterOptions {
  /** 通知标题中展示的微应用名称（如 'OpenPencil' / 'Agent' / 'Chat'） */
  appLabel: string
}

export interface RemoteTaskReporter {
  reportThinking(detail?: string): void
  reportToolCall(toolName: string): void
  reportGenerating(detail?: string): void
  reportPlanWaiting(planTitle?: string): void
  reportFinished(summary?: string): void
  reportFailed(errorMessage?: string): void
  clear(): void
  dispose(): void
}

function summarizeText(raw: string | undefined, maxLength = 72): string | undefined {
  if (!raw) return undefined
  const compact = raw.replace(/\s+/g, ' ').trim()
  if (!compact) return undefined
  return compact.length > maxLength ? `${compact.slice(0, maxLength)}…` : compact
}

/**
 * 统一管理微应用后台/前台任务的左侧导航栏状态角标（`setNavBadge`）与跨页面 Toast 通知（`notify`）：
 * - 运行期间实时同步 `思考中` / `Calling…` / `生成中` / `待确认` 角标；
 * - 若用户已切换到其他微应用（`!host.isActive.value`），在任务完成、失败或等待 Plan 审批时自动发送带「查看」跳转动作的 Toast，
 *   并保留未读完成/失败角标直至用户切回本微应用。
 */
export function createRemoteTaskReporter(
  host: RemoteHostContext | null,
  options: RemoteTaskReporterOptions
): RemoteTaskReporter {
  let state: 'idle' | 'running' | 'waiting_plan' | 'unread_done' | 'unread_error' = 'idle'

  const stopWatch = host
    ? watch(host.isActive, (active) => {
        if (active && (state === 'unread_done' || state === 'unread_error')) {
          state = 'idle'
          host.setNavBadge(null)
        }
      })
    : null

  if (stopWatch && getCurrentScope()) {
    onScopeDispose(stopWatch)
  }

  return {
    reportThinking(detail) {
      state = 'running'
      host?.setNavBadge({
        label: '思考中',
        tone: 'busy',
        tooltip: detail ?? `${options.appLabel} 正在思考…`,
      })
    },

    reportToolCall(toolName) {
      state = 'running'
      const cleanName = toolName.trim() || 'tool'
      host?.setNavBadge({
        label: 'Calling…',
        tone: 'busy',
        tooltip: `${options.appLabel} 正在调用 ${cleanName}`,
      })
    },

    reportGenerating(detail) {
      state = 'running'
      host?.setNavBadge({
        label: '生成中',
        tone: 'busy',
        tooltip: detail ?? `${options.appLabel} 正在生成回复…`,
      })
    },

    reportPlanWaiting(planTitle) {
      state = 'waiting_plan'
      const summary = summarizeText(planTitle)
      host?.setNavBadge({
        label: '待确认',
        tone: 'warning',
        tooltip: summary ? `等待确认方案：${summary}` : `${options.appLabel} 等待确认执行方案`,
      })

      if (host && !host.isActive.value) {
        host.notify({
          type: 'warning',
          title: `${options.appLabel} · 等待方案确认`,
          description: summary ?? '执行方案已就绪，请切回确认后继续执行',
          action: {
            label: '去确认',
            onClick: () => {
              void host.navigate(host.appId)
            },
          },
        })
      }
    },

    reportFinished(summary) {
      if (!host) {
        state = 'idle'
        return
      }

      if (host.isActive.value) {
        state = 'idle'
        host.setNavBadge(null)
        return
      }

      state = 'unread_done'
      const preview = summarizeText(summary)
      host.setNavBadge({
        label: '已完成',
        tone: 'success',
        tooltip: preview ?? `${options.appLabel} 后台任务已完成`,
      })
      host.notify({
        type: 'success',
        title: `${options.appLabel} · 任务已完成`,
        description: preview ?? '点击返回查看执行结果',
        action: {
          label: '查看',
          onClick: () => {
            void host.navigate(host.appId)
          },
        },
      })
    },

    reportFailed(errorMessage) {
      if (!host) {
        state = 'idle'
        return
      }

      if (host.isActive.value) {
        state = 'idle'
        host.setNavBadge(null)
        return
      }

      state = 'unread_error'
      const preview = summarizeText(errorMessage)
      host.setNavBadge({
        label: '失败',
        tone: 'error',
        tooltip: preview ?? `${options.appLabel} 后台任务执行失败`,
      })
      host.notify({
        type: 'error',
        title: `${options.appLabel} · 任务执行失败`,
        description: preview ?? '点击返回查看错误详情',
        action: {
          label: '查看',
          onClick: () => {
            void host.navigate(host.appId)
          },
        },
      })
    },

    clear() {
      state = 'idle'
      host?.setNavBadge(null)
    },

    dispose() {
      stopWatch?.()
      state = 'idle'
      host?.setNavBadge(null)
    },
  }
}
