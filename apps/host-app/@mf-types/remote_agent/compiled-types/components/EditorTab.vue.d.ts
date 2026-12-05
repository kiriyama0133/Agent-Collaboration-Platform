import type { OpenFile } from '../composables/useAgentWorkspace';
type __VLS_Props = {
    tab: OpenFile;
    active: boolean;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    select: () => any;
    close: () => any;
    pin: () => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onSelect?: (() => any) | undefined;
    onClose?: (() => any) | undefined;
    onPin?: (() => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
