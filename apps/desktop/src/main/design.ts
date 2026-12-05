import { mkdir, readFile, rename, rm, writeFile } from 'node:fs/promises'
import { join } from 'node:path'
import { app } from 'electron'
import type { DesignCanvasManifest, DesignStorageBridge } from '@agent/platform'

const CANVASES_DIR = 'openpencil-canvases'
const MANIFEST_FILE = 'manifest.json'

function sanitizeCanvasId(canvasId: string): string {
  const cleaned = canvasId.replaceAll(/[^a-zA-Z0-9_-]/g, '_')
  if (!cleaned) throw new Error(`Invalid canvasId: "${canvasId}"`)
  return cleaned
}

/**
 * Electron 主进程侧的 OpenPencil 画布原生磁盘持久化：
 * 将清单与每个画布的 `.fig` 二进制文件直接写入 `<userData>/openpencil-canvases/`，
 * 避免依赖渲染进程缓存或受限于浏览器存储配额。
 */
export function createDesignStorage(): DesignStorageBridge {
  const rootDir = join(app.getPath('userData'), CANVASES_DIR)
  const manifestPath = join(rootDir, MANIFEST_FILE)

  async function ensureDir(): Promise<void> {
    await mkdir(rootDir, { recursive: true })
  }

  return {
    async loadManifest(): Promise<DesignCanvasManifest | null> {
      try {
        const raw = await readFile(manifestPath, 'utf8')
        const parsed = JSON.parse(raw) as unknown
        if (
          parsed &&
          typeof parsed === 'object' &&
          Array.isArray((parsed as DesignCanvasManifest).canvases)
        ) {
          return parsed as DesignCanvasManifest
        }
        return null
      } catch {
        return null
      }
    },

    async saveManifest(manifest: DesignCanvasManifest): Promise<void> {
      await ensureDir()
      const tempPath = `${manifestPath}.tmp`
      await writeFile(tempPath, JSON.stringify(manifest, null, 2), 'utf8')
      await rename(tempPath, manifestPath)
    },

    async readFig(canvasId: string): Promise<Uint8Array | null> {
      try {
        const filePath = join(rootDir, `${sanitizeCanvasId(canvasId)}.fig`)
        const buf = await readFile(filePath)
        return new Uint8Array(buf.buffer, buf.byteOffset, buf.byteLength)
      } catch {
        return null
      }
    },

    async writeFig(canvasId: string, bytes: Uint8Array): Promise<void> {
      await ensureDir()
      const filePath = join(rootDir, `${sanitizeCanvasId(canvasId)}.fig`)
      const tempPath = `${filePath}.tmp`
      await writeFile(tempPath, Buffer.from(bytes.buffer, bytes.byteOffset, bytes.byteLength))
      await rename(tempPath, filePath)
    },

    async deleteFig(canvasId: string): Promise<void> {
      const filePath = join(rootDir, `${sanitizeCanvasId(canvasId)}.fig`)
      await rm(filePath, { force: true })
    },
  }
}
