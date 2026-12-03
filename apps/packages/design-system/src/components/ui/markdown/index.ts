import 'markstream-vue/index.css'
import 'katex/dist/katex.min.css'
import MarkdownRender, { enableKatex } from 'markstream-vue'

// katex / stream-diffs 都是 markstream 的可选 peer：
// 不 enable 时公式退化成原始 TeX 文本，装了 stream-diffs 代码块才有语法高亮
enableKatex()

export { MarkdownRender }
export default MarkdownRender
