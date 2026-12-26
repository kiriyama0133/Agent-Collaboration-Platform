import { getCurrentScope, onScopeDispose, watch } from 'vue'
import type { RemoteTaskReporterOptions } from '../contracts/taskActivity'
import type { RemoteHostContext } from '../interfaces/host'
import type { RemoteTaskReporter } from '../interfaces/taskActivity'

function summarizeText(raw: string | undefined, maxLength = 72): string | undefined {
  if (!raw) return undefined
  const compact = raw.replace(/\s+/g, ' ').trim()
  if (!compact) return undefined
  return compact.length > maxLength ? `${compact.slice(0, maxLength)}…` : compact
}

/**
 * 统一管理微应用后台/前台任务的左侧导航栏状态角标（`setNavBadge`）与跨页面 Toast 通知（`notify`）。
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
