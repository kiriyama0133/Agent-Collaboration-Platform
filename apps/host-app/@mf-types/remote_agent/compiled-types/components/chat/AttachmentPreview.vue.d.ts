import type { ChatAttachmentDto } from '@agent/api-client';
type __VLS_Props = {
    attachment: ChatAttachmentDto;
    size?: 'sm' | 'md';
    removable?: boolean;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    remove: () => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onRemove?: (() => any) | undefined;
}>, {
    size: "sm" | "md";
    removable: boolean;
}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
