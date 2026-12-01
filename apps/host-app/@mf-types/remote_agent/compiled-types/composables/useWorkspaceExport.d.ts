/**
 * 把当前项目导出成 zip 下载到本地。
 *
 * 打包器按需加载：zip 写入与目录遍历只在用户真的点导出时进包，
 * 首屏不该为它付体积；FS 仍然从端口取，导出不认识 OPFS。
 */
export declare function useWorkspaceExport(): {
    exporting: import("vue").Ref<boolean, boolean>;
    exportWorkspace: (projectName: string) => Promise<void>;
};
