const PINNED_PROJECTS_KEY = 'agent.projects.pinned.v1'

export function loadPinnedProjectIds(): Set<string> {
  try {
    const raw = localStorage.getItem(PINNED_PROJECTS_KEY)
    if (!raw) return new Set()
    const parsed = JSON.parse(raw) as unknown
    if (Array.isArray(parsed)) {
      return new Set(parsed.filter((item): item is string => typeof item === 'string'))
    }
  } catch {
    // 忽略损坏的本地缓存
  }
  return new Set()
}

export function savePinnedProjectIds(ids: ReadonlySet<string>): void {
  try {
    localStorage.setItem(PINNED_PROJECTS_KEY, JSON.stringify(Array.from(ids)))
  } catch {
    // 配额受限或隐私模式下静默忽略
  }
}
