import 'markstream-vue/index.css'
import 'katex/dist/katex.min.css'
import MarkdownRender, { enableKatex, enableMermaid } from 'markstream-vue'

// katex / mermaid / stream-diffs 都是 markstream 的可选 peer：
// 不显式 enable 并传入静态 import() 时，联邦打包产物里动态解析会失败，导致公式退化或 Mermaid 渲染为空白
enableKatex()
enableMermaid(() => import('mermaid'))

export { MarkdownRender }
export default MarkdownRender
