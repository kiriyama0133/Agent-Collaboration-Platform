/**
 * 浏览器端 unifont 轻量占位：
 * @open-pencil/core 内部用 unifont 做远程字体目录拉取，但其依赖 Node 的 node:path/url/undici；
 * 画布内置字体（Inter / Caveat / Noto / Emoji）已通过 runtime-assets/install 本地加载，此处安全降级为空列表。
 */
const noopProvider = () => ({})

export const providers = {
  google: noopProvider,
  googleicons: noopProvider,
  fontsource: noopProvider,
  bunny: noopProvider,
  fontshare: noopProvider,
}

export async function createUnifont() {
  return {
    resolveFont: async () => ({ fonts: [] }),
    listFonts: async () => [],
  }
}
