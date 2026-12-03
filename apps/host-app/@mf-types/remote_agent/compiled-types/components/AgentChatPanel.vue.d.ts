import type { AgentFileChange } from '@agent/fs/tools';
import '../services/markdown';
type __VLS_Props = {
    filePath?: string;
    fileName?: string;
    theme?: 'light' | 'dark';
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    fileChanged: (change: AgentFileChange) => any;
    workspaceChanged: () => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onFileChanged?: ((change: AgentFileChange) => any) | undefined;
    onWorkspaceChanged?: (() => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
