import { type InstalledRemoteAppDto, type RemoteAppInstallResult, type RemoteAppRegistryItemDto } from '@agent/platform';
import type { BuiltinPluginEntry } from './useToolsCatalog';
export declare function useRemoteAppsCatalog(getBuiltinPlugins: () => readonly BuiltinPluginEntry[], searchQuery: {
    value: string;
}): {
    hasRemoteAppsBridge: boolean;
    installedRemoteApps: import("vue").Ref<{
        id: string;
        federationName: string;
        guid: string;
        activeVersion: string;
        previousVersion: string | null;
        installRoot: string;
        entryPath: string;
        manifest: {
            id: string;
            federationName: string;
            guid: string;
            name: string;
            version: string;
            description: string;
            author?: string | undefined;
            hostApiVersion: string;
            platforms: import("@agent/platform").RemoteAppPlatformTag[];
            nav: {
                label: string | Record<string, string>;
                labelKey?: string | undefined;
                icon?: string | undefined;
                section: "primary" | "bottom";
                order: number;
            };
            settingsTab?: {
                id?: string | undefined;
                label: string | Record<string, string>;
                icon?: string | undefined;
                order: number;
            } | undefined;
            dockWidgets?: {
                id: string;
                region: "top-left" | "top-center" | "top-right" | "bottom-left" | "bottom-right";
                scope: "global" | "active-app";
                order: number;
                expose: string;
            }[] | undefined;
            exposes: {
                app: string;
                sidebar?: string | undefined;
                navActions?: string | undefined;
                settings?: string | undefined;
            };
            entry: string;
            nativeModule?: {
                entry: string;
            } | undefined;
            readme?: string | undefined;
            dependencies: {
                id: string;
                guid: string;
                name?: string | undefined;
                version?: string | undefined;
            }[];
            permissions: import("@agent/platform").RemoteAppPermissionTag[];
            sha256?: string | undefined;
        };
        enabled: boolean;
        installedAt: number;
        updatedAt: number;
    }[], InstalledRemoteAppDto[] | {
        id: string;
        federationName: string;
        guid: string;
        activeVersion: string;
        previousVersion: string | null;
        installRoot: string;
        entryPath: string;
        manifest: {
            id: string;
            federationName: string;
            guid: string;
            name: string;
            version: string;
            description: string;
            author?: string | undefined;
            hostApiVersion: string;
            platforms: import("@agent/platform").RemoteAppPlatformTag[];
            nav: {
                label: string | Record<string, string>;
                labelKey?: string | undefined;
                icon?: string | undefined;
                section: "primary" | "bottom";
                order: number;
            };
            settingsTab?: {
                id?: string | undefined;
                label: string | Record<string, string>;
                icon?: string | undefined;
                order: number;
            } | undefined;
            dockWidgets?: {
                id: string;
                region: "top-left" | "top-center" | "top-right" | "bottom-left" | "bottom-right";
                scope: "global" | "active-app";
                order: number;
                expose: string;
            }[] | undefined;
            exposes: {
                app: string;
                sidebar?: string | undefined;
                navActions?: string | undefined;
                settings?: string | undefined;
            };
            entry: string;
            nativeModule?: {
                entry: string;
            } | undefined;
            readme?: string | undefined;
            dependencies: {
                id: string;
                guid: string;
                name?: string | undefined;
                version?: string | undefined;
            }[];
            permissions: import("@agent/platform").RemoteAppPermissionTag[];
            sha256?: string | undefined;
        };
        enabled: boolean;
        installedAt: number;
        updatedAt: number;
    }[]>;
    filteredRemoteApps: import("vue").ComputedRef<{
        id: string;
        federationName: string;
        guid: string;
        activeVersion: string;
        previousVersion: string | null;
        installRoot: string;
        entryPath: string;
        manifest: {
            id: string;
            federationName: string;
            guid: string;
            name: string;
            version: string;
            description: string;
            author?: string | undefined;
            hostApiVersion: string;
            platforms: import("@agent/platform").RemoteAppPlatformTag[];
            nav: {
                label: string | Record<string, string>;
                labelKey?: string | undefined;
                icon?: string | undefined;
                section: "primary" | "bottom";
                order: number;
            };
            settingsTab?: {
                id?: string | undefined;
                label: string | Record<string, string>;
                icon?: string | undefined;
                order: number;
            } | undefined;
            dockWidgets?: {
                id: string;
                region: "top-left" | "top-center" | "top-right" | "bottom-left" | "bottom-right";
                scope: "global" | "active-app";
                order: number;
                expose: string;
            }[] | undefined;
            exposes: {
                app: string;
                sidebar?: string | undefined;
                navActions?: string | undefined;
                settings?: string | undefined;
            };
            entry: string;
            nativeModule?: {
                entry: string;
            } | undefined;
            readme?: string | undefined;
            dependencies: {
                id: string;
                guid: string;
                name?: string | undefined;
                version?: string | undefined;
            }[];
            permissions: import("@agent/platform").RemoteAppPermissionTag[];
            sha256?: string | undefined;
        };
        enabled: boolean;
        installedAt: number;
        updatedAt: number;
    }[]>;
    registryItems: import("vue").Ref<{
        id: string;
        guid?: string | undefined;
        name: string;
        version: string;
        description?: string | undefined;
        downloadUrl: string;
        sha256?: string | undefined;
        hostApiVersion?: string | undefined;
        platforms?: import("@agent/platform").RemoteAppPlatformTag[] | undefined;
    }[], RemoteAppRegistryItemDto[] | {
        id: string;
        guid?: string | undefined;
        name: string;
        version: string;
        description?: string | undefined;
        downloadUrl: string;
        sha256?: string | undefined;
        hostApiVersion?: string | undefined;
        platforms?: import("@agent/platform").RemoteAppPlatformTag[] | undefined;
    }[]>;
    loadingRemoteApps: import("vue").Ref<boolean, boolean>;
    checkingUpdates: import("vue").Ref<boolean, boolean>;
    refreshRemoteApps: () => Promise<void>;
    installDroppedRemoteApp: (file: File) => Promise<RemoteAppInstallResult>;
    installRemoteAppFromUrl: (downloadUrl: string, expectedSha256?: string) => Promise<RemoteAppInstallResult>;
    toggleRemoteApp: (appId: string) => Promise<void>;
    rollbackRemoteApp: (appId: string) => Promise<RemoteAppInstallResult>;
    uninstallRemoteApp: (appId: string) => Promise<boolean>;
    readRemoteAppReadme: (appId: string) => Promise<string | null>;
    checkRegistryUpdates: (registryUrl: string) => Promise<void>;
};
