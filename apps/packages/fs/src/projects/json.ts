import type { FileSystem } from '../contract'
import { FileSystemError } from '../errors'
import { MANIFEST_PATH, PROJECTS_DIR } from '../layout'
import { removeEntry } from '../operations'
import { joinPath } from '../paths'
import type { AgentProject, ProjectStore } from './contract'

interface Manifest {
  version: number
  projects: AgentProject[]
}

/**
 * projects.json 实现：清单和应用数据放在应用根，项目文件各占 projects/<id>。
 *
 * 清单只有一个文件，任何一次增删都要重写整份，所以所有操作串行——
 * 两个请求同时读改写会互相覆盖，最终丢掉刚建的那个项目。
 */
export function createJsonProjectStore(app: () => Promise<FileSystem>): ProjectStore {
  let queue: Promise<unknown> = Promise.resolve()

  function serial<T>(task: () => Promise<T>): Promise<T> {
    const run = queue.then(task, task)
    queue = run.catch(() => undefined)
    return run
  }

  async function read(): Promise<Manifest> {
    const fs = await app()
    if (!(await fs.exists(MANIFEST_PATH))) return { version: 1, projects: [] }

    try {
      const parsed = JSON.parse(await fs.readText(MANIFEST_PATH)) as Partial<Manifest>
      const projects = Array.isArray(parsed.projects) ? parsed.projects.filter(isProject) : []
      return { version: 1, projects }
    } catch {
      // 清单坏了也不能把项目一起判死：目录还在，按空清单起来还能手工恢复
      return { version: 1, projects: [] }
    }
  }

  async function write(manifest: Manifest): Promise<void> {
    const fs = await app()
    await fs.writeText(MANIFEST_PATH, `${JSON.stringify(manifest, null, 2)}\n`)
  }

  async function find(id: string): Promise<{ manifest: Manifest; project: AgentProject }> {
    const manifest = await read()
    const project = manifest.projects.find((candidate) => candidate.id === id)

    if (!project) throw new FileSystemError('not_found', `项目不存在：${id}`)
    return { manifest, project }
  }

  return {
    list: () =>
      serial(async () => {
        const { projects } = await read()
        return projects.toSorted((left, right) => right.createdAt.localeCompare(left.createdAt))
      }),

    create: (name) =>
      serial(async () => {
        const trimmed = requireName(name)
        const manifest = await read()

        const project: AgentProject = {
          id: newProjectId(),
          name: trimmed,
          createdAt: new Date().toISOString(),
        }

        const fs = await app()
        await ensureDir(fs, PROJECTS_DIR)
        await ensureDir(fs, joinPath(PROJECTS_DIR, project.id))

        manifest.projects.push(project)
        await write(manifest)

        return project
      }),

    rename: (id, name) =>
      serial(async () => {
        const trimmed = requireName(name)
        const { manifest, project } = await find(id)

        project.name = trimmed
        await write(manifest)
      }),

    remove: (id) =>
      serial(async () => {
        const { manifest } = await find(id)

        // 先删目录：失败就抛出去，清单不动，用户还能重试。反过来会留下看不见的孤儿目录
        const fs = await app()
        const dir = joinPath(PROJECTS_DIR, id)
        if (await fs.exists(dir)) await removeEntry(fs, dir)

        manifest.projects = manifest.projects.filter((project) => project.id !== id)
        await write(manifest)
      }),
  }
}

function requireName(name: string): string {
  const trimmed = name.trim()
  if (!trimmed) throw new FileSystemError('invalid_path', '项目名不能为空')
  return trimmed
}

async function ensureDir(fs: FileSystem, path: string): Promise<void> {
  if (!(await fs.exists(path))) await fs.mkdir(path)
}

/** OPFS 目录名不会展示给用户，用随机 id 就不会撞名，改项目名也不用动目录 */
function newProjectId(): string {
  return `p_${crypto.randomUUID().replaceAll('-', '').slice(0, 12)}`
}

function isProject(value: unknown): value is AgentProject {
  if (!value || typeof value !== 'object') return false

  const candidate = value as Partial<AgentProject>
  return typeof candidate.id === 'string' && typeof candidate.name === 'string' && typeof candidate.createdAt === 'string'
}
