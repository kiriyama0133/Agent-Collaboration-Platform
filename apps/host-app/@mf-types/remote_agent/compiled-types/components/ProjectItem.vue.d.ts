import type { AgentProject } from '@agent/fs';
interface Props {
    project: AgentProject;
    active?: boolean;
    pinned?: boolean;
}
declare const _default: import("vue").DefineComponent<Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    select: (id: string) => any;
    delete: (payload: {
        id: string;
        name: string;
    }) => any;
    rename: (payload: {
        id: string;
        name: string;
    }) => any;
    pin: (id: string) => any;
}, string, import("vue").PublicProps, Readonly<Props> & Readonly<{
    onSelect?: ((id: string) => any) | undefined;
    onDelete?: ((payload: {
        id: string;
        name: string;
    }) => any) | undefined;
    onRename?: ((payload: {
        id: string;
        name: string;
    }) => any) | undefined;
    onPin?: ((id: string) => any) | undefined;
}>, {
    active: boolean;
    pinned: boolean;
}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
