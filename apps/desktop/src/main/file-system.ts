import { join } from 'node:path'
import { app } from 'electron'
import { createNodeBackend, createShellRunner, type ShellRunner } from '@agent/fs-node'
import type { FileSystemBackend } from '@agent/fs'
import type { ShellOutputEvent } from '@agent/platform'
import type { AppDatabase } from './db'
import { createProjectDirectoryResolver } from './projects'
import type { SettingsStore } from './settings'

/**
 * 桌面后端：文件系统与命令执行共用同一份项目目录解析。
 * 渲染进程只给项目 id，真实路径始终留在主进程。
 */
export function createFileSystemBackend(db: AppDatabase): Promise<FileSystemBackend> {
  return createNodeBackend({
    appRoot: join(app.getPath('userData'), 'workspace'),
    resolveProject: createProjectDirectoryResolver(db),
  })
}

export function createShellBackend(
  db: AppDatabase,
  settings: SettingsStore,
  onOutput: (event: ShellOutputEvent) => void
): ShellRunner {
  return createShellRunner({
    resolveProject: createProjectDirectoryResolver(db),
    limits: () => settings.current().shell,
    onOutput,
  })
}
