import { z } from 'zod';
export declare const pluginRuntimeSchema: z.ZodEnum<{
    node: "node";
    browser: "browser";
}>;
export type PluginRuntime = z.infer<typeof pluginRuntimeSchema>;
/** 允许运行该插件/工具的宿主平台：desktop（Electron/Avalonia 等桌面壳）或 browser（纯 Web） */
export declare const pluginPlatformSchema: z.ZodEnum<{
    browser: "browser";
    desktop: "desktop";
}>;
export type PluginPlatform = z.infer<typeof pluginPlatformSchema>;
/** 允许注入的目标微前端客户端 ID（'*' 表示所有客户端通用） */
export declare const pluginAppIdSchema: z.ZodString;
export type PluginAppId = z.infer<typeof pluginAppIdSchema>;
export declare const pluginConfigFieldTypeSchema: z.ZodEnum<{
    string: "string";
    number: "number";
    boolean: "boolean";
    secret: "secret";
}>;
export type PluginConfigFieldType = z.infer<typeof pluginConfigFieldTypeSchema>;
export declare const pluginConfigFieldSchema: z.ZodObject<{
    key: z.ZodString;
    label: z.ZodString;
    type: z.ZodDefault<z.ZodEnum<{
        string: "string";
        number: "number";
        boolean: "boolean";
        secret: "secret";
    }>>;
    required: z.ZodDefault<z.ZodBoolean>;
    description: z.ZodOptional<z.ZodString>;
    placeholder: z.ZodOptional<z.ZodString>;
    defaultValue: z.ZodOptional<z.ZodUnion<readonly [z.ZodString, z.ZodNumber, z.ZodBoolean]>>;
}, z.core.$strip>;
export type PluginConfigField = z.infer<typeof pluginConfigFieldSchema>;
export declare const pluginToolEntrySchema: z.ZodObject<{
    name: z.ZodString;
    description: z.ZodString;
    file: z.ZodOptional<z.ZodString>;
    platforms: z.ZodOptional<z.ZodArray<z.ZodEnum<{
        browser: "browser";
        desktop: "desktop";
    }>>>;
    appIds: z.ZodOptional<z.ZodArray<z.ZodString>>;
    parameters: z.ZodRecord<z.ZodString, z.ZodUnknown>;
}, z.core.$strip>;
export type PluginToolEntry = z.infer<typeof pluginToolEntrySchema>;
export declare const pluginSkillModeSchema: z.ZodEnum<{
    "on-demand": "on-demand";
    always: "always";
}>;
export type PluginSkillMode = z.infer<typeof pluginSkillModeSchema>;
/**
 * 前置插件依赖契约：
 * - `id`: 前置插件 ID（如 com.kiriyama.fs）
 * - `guid`: 前置插件打包产物或权威声明的 UUID，防止引用错误插件或错误版本
 */
export declare const pluginDependencySchema: z.ZodObject<{
    id: z.ZodString;
    guid: z.ZodString;
    name: z.ZodOptional<z.ZodString>;
    version: z.ZodOptional<z.ZodString>;
}, z.core.$strip>;
export type PluginDependency = z.infer<typeof pluginDependencySchema>;
/**
 * 插件随附的 Skill 文档契约（渐进式披露）：
 * - on-demand（默认）：每轮仅注入 name + description 摘要，模型命中时再按需读取 SKILL.md 正文
 * - always：短规则直接随工具声明注入 System Prompt（受宿主长度保护）
 */
export declare const pluginSkillEntrySchema: z.ZodObject<{
    name: z.ZodString;
    description: z.ZodString;
    file: z.ZodOptional<z.ZodString>;
    content: z.ZodOptional<z.ZodString>;
    mode: z.ZodDefault<z.ZodEnum<{
        "on-demand": "on-demand";
        always: "always";
    }>>;
}, z.core.$strip>;
export type PluginSkillEntry = z.infer<typeof pluginSkillEntrySchema>;
/**
 * 自有工具 / 技能插件的元数据与配置契约（manifest.json）。
 * 支持：纯 Tool 插件、Tool + Skill 组合插件、纯 Skill 文档包。
 */
export declare const pluginManifestSchema: z.ZodObject<{
    id: z.ZodString;
    guid: z.ZodOptional<z.ZodString>;
    name: z.ZodString;
    version: z.ZodString;
    description: z.ZodString;
    icon: z.ZodOptional<z.ZodString>;
    author: z.ZodOptional<z.ZodString>;
    runtime: z.ZodDefault<z.ZodEnum<{
        node: "node";
        browser: "browser";
    }>>;
    platforms: z.ZodDefault<z.ZodArray<z.ZodEnum<{
        browser: "browser";
        desktop: "desktop";
    }>>>;
    appIds: z.ZodDefault<z.ZodArray<z.ZodString>>;
    dependencies: z.ZodDefault<z.ZodArray<z.ZodObject<{
        id: z.ZodString;
        guid: z.ZodString;
        name: z.ZodOptional<z.ZodString>;
        version: z.ZodOptional<z.ZodString>;
    }, z.core.$strip>>>;
    config: z.ZodDefault<z.ZodArray<z.ZodObject<{
        key: z.ZodString;
        label: z.ZodString;
        type: z.ZodDefault<z.ZodEnum<{
            string: "string";
            number: "number";
            boolean: "boolean";
            secret: "secret";
        }>>;
        required: z.ZodDefault<z.ZodBoolean>;
        description: z.ZodOptional<z.ZodString>;
        placeholder: z.ZodOptional<z.ZodString>;
        defaultValue: z.ZodOptional<z.ZodUnion<readonly [z.ZodString, z.ZodNumber, z.ZodBoolean]>>;
    }, z.core.$strip>>>;
    tools: z.ZodDefault<z.ZodArray<z.ZodObject<{
        name: z.ZodString;
        description: z.ZodString;
        file: z.ZodOptional<z.ZodString>;
        platforms: z.ZodOptional<z.ZodArray<z.ZodEnum<{
            browser: "browser";
            desktop: "desktop";
        }>>>;
        appIds: z.ZodOptional<z.ZodArray<z.ZodString>>;
        parameters: z.ZodRecord<z.ZodString, z.ZodUnknown>;
    }, z.core.$strip>>>;
    skills: z.ZodDefault<z.ZodArray<z.ZodObject<{
        name: z.ZodString;
        description: z.ZodString;
        file: z.ZodOptional<z.ZodString>;
        content: z.ZodOptional<z.ZodString>;
        mode: z.ZodDefault<z.ZodEnum<{
            "on-demand": "on-demand";
            always: "always";
        }>>;
    }, z.core.$strip>>>;
}, z.core.$strip>;
export type PluginManifest = z.infer<typeof pluginManifestSchema>;
export declare function parsePluginManifest(raw: unknown): z.ZodSafeParseResult<{
    id: string;
    name: string;
    version: string;
    description: string;
    runtime: "node" | "browser";
    platforms: ("browser" | "desktop")[];
    appIds: string[];
    dependencies: {
        id: string;
        guid: string;
        name?: string | undefined;
        version?: string | undefined;
    }[];
    config: {
        key: string;
        label: string;
        type: "string" | "number" | "boolean" | "secret";
        required: boolean;
        description?: string | undefined;
        placeholder?: string | undefined;
        defaultValue?: string | number | boolean | undefined;
    }[];
    tools: {
        name: string;
        description: string;
        parameters: Record<string, unknown>;
        file?: string | undefined;
        platforms?: ("browser" | "desktop")[] | undefined;
        appIds?: string[] | undefined;
    }[];
    skills: {
        name: string;
        description: string;
        mode: "on-demand" | "always";
        file?: string | undefined;
        content?: string | undefined;
    }[];
    guid?: string | undefined;
    icon?: string | undefined;
    author?: string | undefined;
}>;
