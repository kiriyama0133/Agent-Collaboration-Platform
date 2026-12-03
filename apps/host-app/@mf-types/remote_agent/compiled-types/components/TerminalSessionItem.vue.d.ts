import type { TerminalSession } from '../stores/agentTerminalStore';
/** 一条命令的样子。分组只看状态，展示细节全在这里，免得两组各写一遍 */
type __VLS_Props = {
    session: TerminalSession;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
