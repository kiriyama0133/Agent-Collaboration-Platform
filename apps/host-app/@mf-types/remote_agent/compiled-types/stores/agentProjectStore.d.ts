import { type AgentProject } from '@agent/fs';
/**
 * 项目是应用层实体，不是文件目录：清单由 `ProjectStore` 管（web 是 projects.json，desktop 是 sqlite），
 * 每个项目指向一片自己的文件根。
 * 当前项目同时决定 `activateProject()`——文件树、编辑器、agent 工具看到的都是它的内容。
 */
export declare const useAgentProjectStore: import("pinia").StoreDefinition<"remote-agent-projects", Pick<{
    projects: import("vue").Ref<{
        id: string;
        name: string;
        createdAt: string;
    }[], AgentProject[] | {
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    sortedProjects: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    currentId: import("vue").Ref<string | undefined, string | undefined>;
    current: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    } | undefined>;
    hasProject: import("vue").ComputedRef<boolean>;
    loading: import("vue").Ref<boolean, boolean>;
    ready: import("vue").Ref<boolean, boolean>;
    isPinned: (id: string) => boolean;
    togglePin: (id: string) => boolean;
    initialize: () => Promise<void>;
    refresh: () => Promise<void>;
    open: (id: string) => void;
    create: (name: string) => Promise<AgentProject | null>;
    rename: (id: string, name: string) => Promise<void>;
    remove: (id: string) => Promise<void>;
}, "loading" | "projects" | "currentId" | "ready">, Pick<{
    projects: import("vue").Ref<{
        id: string;
        name: string;
        createdAt: string;
    }[], AgentProject[] | {
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    sortedProjects: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    currentId: import("vue").Ref<string | undefined, string | undefined>;
    current: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    } | undefined>;
    hasProject: import("vue").ComputedRef<boolean>;
    loading: import("vue").Ref<boolean, boolean>;
    ready: import("vue").Ref<boolean, boolean>;
    isPinned: (id: string) => boolean;
    togglePin: (id: string) => boolean;
    initialize: () => Promise<void>;
    refresh: () => Promise<void>;
    open: (id: string) => void;
    create: (name: string) => Promise<AgentProject | null>;
    rename: (id: string, name: string) => Promise<void>;
    remove: (id: string) => Promise<void>;
}, "current" | "sortedProjects" | "hasProject">, Pick<{
    projects: import("vue").Ref<{
        id: string;
        name: string;
        createdAt: string;
    }[], AgentProject[] | {
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    sortedProjects: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    }[]>;
    currentId: import("vue").Ref<string | undefined, string | undefined>;
    current: import("vue").ComputedRef<{
        id: string;
        name: string;
        createdAt: string;
    } | undefined>;
    hasProject: import("vue").ComputedRef<boolean>;
    loading: import("vue").Ref<boolean, boolean>;
    ready: import("vue").Ref<boolean, boolean>;
    isPinned: (id: string) => boolean;
    togglePin: (id: string) => boolean;
    initialize: () => Promise<void>;
    refresh: () => Promise<void>;
    open: (id: string) => void;
    create: (name: string) => Promise<AgentProject | null>;
    rename: (id: string, name: string) => Promise<void>;
    remove: (id: string) => Promise<void>;
}, "open" | "remove" | "rename" | "create" | "isPinned" | "togglePin" | "initialize" | "refresh">>;
