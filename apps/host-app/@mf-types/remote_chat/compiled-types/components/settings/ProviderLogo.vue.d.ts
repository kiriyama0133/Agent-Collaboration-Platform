import { type HTMLAttributes } from 'vue';
interface Props {
    icon?: string;
    /** 单色图标用 mask 渲染，跟随当前文字色；彩色图标直接 img */
    mono?: boolean;
    class?: HTMLAttributes['class'];
}
declare const _default: import("vue").DefineComponent<Props, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {}, string, import("vue").PublicProps, Readonly<Props> & Readonly<{}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
