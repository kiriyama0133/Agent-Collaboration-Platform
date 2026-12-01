import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { activateProject, createJsonProjectStore, getAppFileSystem, type AgentProject } from '@agent/fs'
import { setProject } from '../services/agentSession'

/** 清单落在应用根的 projects.json；desktop 换成配置目录时只换这一个实现 */
const store = createJsonProjectStore(getAppFileSystem)

/**
 * 项目是应用层实体，不是文件目录：清单单独存，每个项目有自己的文件根。
 * 当前项目同时决定 `activateProject()`——文件树、编辑器、agent 工具看到的都是它的内容。
 */
export const useAgentProjectStore = defineStore('remote-agent-projects', () => {
  const projects = ref<AgentProject[]>([])
  const currentId = ref<string>()
  const loading = ref(false)
  const ready = ref(false)

  const current = computed(() => projects.value.find((project) => project.id === currentId.value))
  const hasProject = computed(() => projects.value.length > 0)

  /** 项目同时是会话的归属：打开它就把 agent 会话绑到它上面 */
  function open(id: string) {
    activateProject(id)
    setProject(id)
    currentId.value = id
  }

  async function refresh() {
    loading.value = true
    try {
      projects.value = await store.list()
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

  async function create(name: string) {
    const project = await store.create(name)
    await refresh()
    open(project.id)
    return project
  }

  async function rename(id: string, name: string) {
    await store.rename(id, name)
    await refresh()
  }

  async function remove(id: string) {
    await store.remove(id)
    await refresh()

    if (currentId.value !== id) return

    // 删掉的是当前项目：顺手落到下一个，没有项目就清空，等界面重建
    currentId.value = undefined
    const next = projects.value[0]
    if (next) open(next.id)
  }

  return { projects, currentId, current, hasProject, loading, ready, initialize, refresh, open, create, rename, remove }
})
