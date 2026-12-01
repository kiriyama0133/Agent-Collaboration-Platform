import type { AgentPhase, AgentStep } from '../../stores/agentChatStore';
type __VLS_Props = {
    steps: AgentStep[];
    phase: AgentPhase;
    startedAt: number;
    durationMs?: number;
    theme?: 'light' | 'dark';
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
