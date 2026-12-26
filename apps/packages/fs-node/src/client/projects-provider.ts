import { FileSystemError } from './errors'
import type { ProjectStore } from './projects-contract'

/**
 * 项目清单的组合根。与 `FileSystem` 一样只留一个可替换点：
 * web 用 projects.json，desktop 用 sqlite，业务代码不知道清单存在哪里。
 */
let store: ProjectStore | null = null

export function registerProjectStore(next: ProjectStore): void {
  store = next
}

export function getProjectStore(): ProjectStore {
  if (!store) {
    throw new FileSystemError('storage_unavailable', '项目清单尚未注册：启动时需要先 registerProjectStore()')
  }

  return store
}
