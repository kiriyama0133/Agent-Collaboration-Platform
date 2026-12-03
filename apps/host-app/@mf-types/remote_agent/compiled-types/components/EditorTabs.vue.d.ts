import type { OpenFile } from '../composables/useAgentWorkspace';
type __VLS_Props = {
    tabs: OpenFile[];
    activePath?: string;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    select: (path: string) => any;
    close: (path: string) => any;
    pin: (path: string) => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onSelect?: ((path: string) => any) | undefined;
    onClose?: ((path: string) => any) | undefined;
    onPin?: ((path: string) => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
