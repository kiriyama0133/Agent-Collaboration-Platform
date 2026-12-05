import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { activateProject, getProjectStore, type AgentProject } from '@agent/fs'
import { loadPinnedProjectIds, savePinnedProjectIds } from '../composables/usePinnedProjects'
import { setProject } from '../services/agentSession'

/**
 * 项目是应用层实体，不是文件目录：清单由 `ProjectStore` 管（web 是 projects.json，desktop 是 sqlite），
 * 每个项目指向一片自己的文件根。
 * 当前项目同时决定 `activateProject()`——文件树、编辑器、agent 工具看到的都是它的内容。
 */
export const useAgentProjectStore = defineStore('remote-agent-projects', () => {
  const projects = ref<AgentProject[]>([])
  const pinnedIds = ref<Set<string>>(loadPinnedProjectIds())
  const currentId = ref<string>()
  const loading = ref(false)
  const ready = ref(false)

  const current = computed(() => projects.value.find((project) => project.id === currentId.value))
  const hasProject = computed(() => projects.value.length > 0)

  const sortedProjects = computed(() =>
    projects.value.toSorted((a, b) => {
      const pinDiff = Number(pinnedIds.value.has(b.id)) - Number(pinnedIds.value.has(a.id))
      if (pinDiff !== 0) return pinDiff
      return Date.parse(b.createdAt) - Date.parse(a.createdAt)
    })
  )

  function isPinned(id: string): boolean {
    return pinnedIds.value.has(id)
  }

  function togglePin(id: string): boolean {
    const next = new Set(pinnedIds.value)
    const pinned = !next.has(id)
    if (pinned) next.add(id)
    else next.delete(id)
    pinnedIds.value = next
    savePinnedProjectIds(next)
    return pinned
  }

  /** 项目同时是会话的归属：打开它就把 agent 会话绑到它上面 */
  function open(id: string) {
    activateProject(id)
    setProject(id)
    currentId.value = id
  }

  async function refresh() {
    loading.value = true
    try {
      projects.value = await getProjectStore().list()
    } finally {
      loading.value = false
    }
  }

  /** 首次进入：拉清单并打开第一个项目；一个都没有就留空，由界面引导创建 */
  async function initialize() {
    if (ready.value) return
    await refresh()

    if (!currentId.value && projects.value.length > 0) open(projects.value[0].id)
    ready.value = true
  }

  /** 返回 null 表示用户在目录选择框里取消了，界面不该把它当成失败 */
  async function create(name: string) {
    const project = await getProjectStore().create(name)
    if (!project) return null

    await refresh()
    open(project.id)
    return project
  }

  async function rename(id: string, name: string) {
    await getProjectStore().rename(id, name)
    await refresh()
  }

  async function remove(id: string) {
    await getProjectStore().remove(id)
    if (pinnedIds.value.has(id)) {
      const next = new Set(pinnedIds.value)
      next.delete(id)
      pinnedIds.value = next
      savePinnedProjectIds(next)
    }
    await refresh()

    if (currentId.value !== id) return

    // 删掉的是当前项目：顺手落到下一个，没有项目就清空，等界面重建
    currentId.value = undefined
    const next = sortedProjects.value[0]
    if (next) open(next.id)
  }

  return {
    projects,
    sortedProjects,
    currentId,
    current,
    hasProject,
    loading,
    ready,
    isPinned,
    togglePin,
    initialize,
    refresh,
    open,
    create,
    rename,
    remove,
  }
})
