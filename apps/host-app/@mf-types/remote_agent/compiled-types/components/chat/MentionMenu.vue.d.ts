import { type MentionFile } from '../../composables/useFileMentions';
type __VLS_Props = {
    files: MentionFile[];
    active: number;
    query: string;
    loading: boolean;
};
declare const _default: import("vue").DefineComponent<__VLS_Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    pick: (file: MentionFile) => any;
    hover: (index: number) => any;
}, string, import("vue").PublicProps, Readonly<__VLS_Props> & Readonly<{
    onPick?: ((file: MentionFile) => any) | undefined;
    onHover?: ((index: number) => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
