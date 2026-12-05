import type { AgentPrompt } from '../../services/agentTurn';
type __VLS_Props = {
    disabled?: boolean;
    placeholder?: string;
};
/** 把一段文字填进输入框（空状态里的示例提示用），直接可发送 */
declare function fill(text: string): void;
declare const _default: import("vue").DefineComponent<__VLS_Props, {
    fill: typeof fill;
}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    submit: (prompt: AgentPrompt) => any;
    stop: () => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onSubmit?: ((prompt: AgentPrompt) => any) | undefined;
    onStop?: (() => any) | undefined;
}>, {
    disabled: boolean;
}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
