import type { ConversationSummary } from '../stores/chatStore';
interface Props {
    conversation: ConversationSummary;
    active?: boolean;
}
declare const _default: import("vue").DefineComponent<Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    select: (id: string) => any;
    rename: (payload: {
        id: string;
        title: string;
    }) => any;
    action: (payload: {
        id: string;
        action: string;
    }) => any;
}, string, import("vue").PublicProps, Readonly<Props> & Readonly<{
    onSelect?: ((id: string) => any) | undefined;
    onRename?: ((payload: {
        id: string;
        title: string;
    }) => any) | undefined;
    onAction?: ((payload: {
        id: string;
        action: string;
    }) => any) | undefined;
}>, {
    active: boolean;
}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
