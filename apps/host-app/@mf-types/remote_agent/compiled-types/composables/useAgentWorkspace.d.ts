import { type FileNode } from '@agent/fs';
import type { FileTreeMove } from '@agent/design-system';
import type { AgentFileChange } from '@agent/tools';
export declare function languageOf(name: string): string;
/** 打开着的一个文件。content 与 saved 分开存，标签切走再切回来改动还在 */
export interface OpenFile {
    path: string;
    content: string;
    saved: string;
    pinned: boolean;
}
export declare function useAgentWorkspace(): {
    nodes: import("vue").Ref<{
        path: string;
        name: string;
        type: "file" | "directory";
        children?: /*elided*/ any[] | undefined;
    }[], FileNode[] | {
        path: string;
        name: string;
        type: "file" | "directory";
        children?: /*elided*/ any[] | undefined;
    }[]>;
    expanded: import("vue").Ref<string[], string[]>;
    tabs: import("vue").Ref<{
        path: string;
        content: string;
        saved: string;
        pinned: boolean;
    }[], OpenFile[] | {
        path: string;
        content: string;
        saved: string;
        pinned: boolean;
    }[]>;
    activePath: import("vue").Ref<string | undefined, string | undefined>;
    activeName: import("vue").ComputedRef<string>;
    clipboard: import("vue").Ref<{
        path: string;
        name: string;
        type: "file" | "directory";
        children?: /*elided*/ any[] | undefined;
    } | null, FileNode | {
        path: string;
        name: string;
        type: "file" | "directory";
        children?: /*elided*/ any[] | undefined;
    } | null>;
    content: import("vue").WritableComputedRef<string, string>;
    dirty: import("vue").ComputedRef<boolean>;
    language: import("vue").ComputedRef<string>;
    busy: import("vue").Ref<boolean, boolean>;
    errorKey: import("vue").Ref<string | undefined, string | undefined>;
    errorDetail: import("vue").Ref<string | undefined, string | undefined>;
    initialize: () => Promise<void>;
    reset: () => void;
    reload: () => Promise<void>;
    openFile: (path: string) => Promise<void>;
    closeFile: (path?: string | undefined) => void;
    togglePin: (path: string) => void;
    saveFile: () => Promise<boolean>;
    createEntry: (kind: "file" | "directory", name: string) => Promise<void>;
    moveEntry: (move: FileTreeMove) => Promise<void>;
    copyNode: (node: FileNode) => void;
    renameNode: (path: string, newName: string) => Promise<string | null>;
    pasteNode: (targetNode: FileNode | null) => Promise<string | null>;
    deleteEntry: (path: string) => Promise<boolean>;
    applyExternalChange: (change: AgentFileChange) => Promise<void>;
    clearError: () => void;
};
