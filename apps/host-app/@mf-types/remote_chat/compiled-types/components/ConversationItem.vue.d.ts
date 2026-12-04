import type { ConversationSummary } from '../stores/chatStore';
interface Props {
    conversation: ConversationSummary;
    active?: boolean;
}
declare const _default: import("vue").DefineComponent<Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    rename: (payload: {
        id: string;
        title: string;
    }) => any;
    action: (payload: {
        id: string;
        action: string;
    }) => any;
    select: (id: string) => any;
}, string, import("vue").PublicProps, Readonly<Props> & Readonly<{
    onRename?: ((payload: {
        id: string;
        title: string;
    }) => any) | undefined;
    onAction?: ((payload: {
        id: string;
        action: string;
    }) => any) | undefined;
    onSelect?: ((id: string) => any) | undefined;
}>, {
    active: boolean;
}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
