import { ref } from 'vue'
import { getFileSystem } from '@agent/fs'
import { toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'

/**
 * 把当前项目导出成 zip 下载到本地。
 *
 * 打包器按需加载：zip 写入与目录遍历只在用户真的点导出时进包，
 * 首屏不该为它付体积；FS 仍然从端口取，导出不认识 OPFS。
 */
export function useWorkspaceExport() {
  const { t } = useI18n()
  const exporting = ref(false)

  async function exportWorkspace(projectName: string): Promise<void> {
    if (exporting.value) return
    exporting.value = true

    try {
      const [archive, fs] = await Promise.all([import('@agent/fs/archive'), getFileSystem()])
      const result = await archive.exportWorkspace(fs, projectName)

      download(result.blob, result.fileName)
      toaster.create({ type: 'success', title: t('agent.export.done', { count: result.fileCount }) })
    } catch (error) {
      toaster.create({
        type: 'error',
        title: t('agent.export.failed'),
        description: error instanceof Error ? error.message : String(error),
      })
    } finally {
      exporting.value = false
    }
  }

  return { exporting, exportWorkspace }
}

function download(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  link.rel = 'noopener'
  // Firefox 只认已经挂进文档的 <a download>
  document.body.append(link)
  link.click()
  link.remove()
  // 立刻 revoke 会让部分浏览器还没读到数据就失效，给一拍再释放
  window.setTimeout(() => URL.revokeObjectURL(url), 1000)
}
