import { type FileNode } from '@agent/fs';
import type { FileTreeMove } from '@agent/design-system';
import type { AgentFileChange } from '@agent/fs/tools';
export declare function languageOf(name: string): string;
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
    activePath: import("vue").Ref<string | undefined, string | undefined>;
    activeName: import("vue").ComputedRef<string>;
    content: import("vue").Ref<string, string>;
    savedContent: import("vue").Ref<string, string>;
    dirty: import("vue").ComputedRef<boolean>;
    language: import("vue").ComputedRef<string>;
    busy: import("vue").Ref<boolean, boolean>;
    errorKey: import("vue").Ref<string | undefined, string | undefined>;
    errorDetail: import("vue").Ref<string | undefined, string | undefined>;
    initialize: () => Promise<void>;
    reset: () => void;
    reload: () => Promise<void>;
    openFile: (path: string) => Promise<void>;
    saveFile: () => Promise<boolean>;
    createEntry: (kind: "file" | "directory", name: string) => Promise<void>;
    moveEntry: (move: FileTreeMove) => Promise<void>;
    deleteEntry: (path: string) => Promise<void>;
    applyExternalChange: (change: AgentFileChange) => Promise<void>;
    clearError: () => void;
};
