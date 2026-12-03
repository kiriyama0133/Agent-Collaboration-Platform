type __VLS_PublicProps = {
    /**
     * 模型执行过的命令与它们的实时输出。面板只是 store 的视图：
     * 关掉再打开、切走再回来，记录都还在，命令也不会因此中断。
     */
    modelValue?: boolean;
};
declare const _default: import("vue").DefineComponent<__VLS_PublicProps, {}, {}, {}, {}, import("vue").ComponentOptionsMixin, import("vue").ComponentOptionsMixin, {
    "update:modelValue": (value: boolean) => any;
}, string, import("vue").PublicProps, Readonly<__VLS_PublicProps> & Readonly<{
    "onUpdate:modelValue"?: ((value: boolean) => any) | undefined;
}>, {}, {}, {}, {}, string, import("vue").ComponentProvideOptions, false, {}, any>;
export default _default;
