import { randomUUID } from 'node:crypto'
import { basename } from 'node:path'
import { desc, eq } from 'drizzle-orm'
import { dialog, type BrowserWindow } from 'electron'
import type { AgentProject } from '@agent/fs'
import type { ProjectRequest, ProjectResult } from '@agent/fs/bridge'
import type { AppDatabase } from './db'
import { projects, type ProjectRow } from './db/schema'

/**
 * 项目清单：sqlite 里只存"这个项目指向哪个文件夹"。
 * 文件内容不进库，agent 的 fs 直接读写该目录。
 */
export function createProjectHandler(db: AppDatabase, getWindow: () => BrowserWindow | null) {
  return async function handleProjectRequest(request: ProjectRequest): Promise<ProjectResult> {
    try {
      switch (request.method) {
        case 'list':
          return { ok: true, value: await list() }
        case 'create':
          return { ok: true, value: await create(request.name) }
        case 'rename':
          await rename(request.id, request.name)
          return { ok: true, value: null }
        case 'remove':
          await remove(request.id)
          return { ok: true, value: null }
      }
    } catch (error) {
      return { ok: false, error: { code: 'unknown', message: messageOf(error) } }
    }
  }

  async function list(): Promise<AgentProject[]> {
    const rows = await db.select().from(projects).orderBy(desc(projects.createdAt)).all()
    return rows.map(toAgentProject)
  }

  async function create(name: string): Promise<AgentProject | null> {
    const directory = await pickDirectory()
    if (!directory) return null

    // 同一个文件夹再选一次就是"打开"，不是"再建一个"
    const existing = await db.select().from(projects).where(eq(projects.path, directory)).get()
    if (existing) return toAgentProject(existing)

    const now = new Date()
    const row: ProjectRow = {
      id: newProjectId(),
      name: name.trim() || basename(directory),
      path: directory,
      createdAt: now,
      updatedAt: now,
    }

    await db.insert(projects).values(row)
    return toAgentProject(row)
  }

  async function rename(id: string, name: string): Promise<void> {
    const trimmed = name.trim()
    if (!trimmed) throw new Error('项目名不能为空')

    await db.update(projects).set({ name: trimmed, updatedAt: new Date() }).where(eq(projects.id, id))
  }

  /** 只删记录：文件夹是用户的，应用无权删除 */
  async function remove(id: string): Promise<void> {
    await db.delete(projects).where(eq(projects.id, id))
  }

  async function pickDirectory(): Promise<string | null> {
    const window = getWindow()
    const options = {
      title: '选择项目文件夹',
      buttonLabel: '打开',
      properties: ['openDirectory', 'createDirectory'] as const,
    }

    const result = window
      ? await dialog.showOpenDialog(window, { ...options, properties: [...options.properties] })
      : await dialog.showOpenDialog({ ...options, properties: [...options.properties] })

    return result.canceled ? null : (result.filePaths[0] ?? null)
  }
}

function toAgentProject(row: ProjectRow): AgentProject {
  return { id: row.id, name: row.name, path: row.path, createdAt: row.createdAt.toISOString() }
}

/** 项目 id → 文件夹。fs 与命令执行共用这一份，工作目录和文件树才不会指向两个地方 */
export function createProjectDirectoryResolver(db: AppDatabase) {
  return async (projectId: string): Promise<string | null> => {
    const row = await db.select().from(projects).where(eq(projects.id, projectId)).get()
    return row?.path ?? null
  }
}

export function newProjectId(): string {
  return `p_${randomUUID().replaceAll('-', '').slice(0, 12)}`
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}
