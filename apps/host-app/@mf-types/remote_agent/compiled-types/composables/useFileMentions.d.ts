export interface MentionFile {
    path: string;
    name: string;
    /** 名字之外的目录部分，列表里作为次要信息显示；根目录为 `/` */
    directory: string;
}
/**
 * 文件列表按需扫描：只在第一次按 `@` 时读一次树。
 * 树变了（新建、删除、agent 落盘）要调 `invalidate()`，否则补全里会出现已经删掉的文件。
 */
export declare function useFileMentions(): {
    files: import("vue").Ref<{
        path: string;
        name: string;
        directory: string;
    }[], MentionFile[] | {
        path: string;
        name: string;
        directory: string;
    }[]>;
    loading: import("vue").Ref<boolean, boolean>;
    ensure: () => Promise<void>;
    invalidate: () => void;
};
export declare function matchMentions(files: MentionFile[], query: string, limit?: number): MentionFile[];
export interface HighlightSegment {
    text: string;
    hit: boolean;
}
/** 只高亮连续命中的那段：补全列表的字号太小，逐字符打散反而更难读 */
export declare function splitHighlight(name: string, query: string): HighlightSegment[];
