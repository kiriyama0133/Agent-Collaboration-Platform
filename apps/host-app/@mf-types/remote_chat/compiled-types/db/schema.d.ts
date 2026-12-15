import { z } from 'zod';
/**
 * Chat 自己的库（`<userData>/stores/remote-chat.db`）。表结构只属于这个应用：
 * 宿主只执行 SQL，不认识 `drafts`。
 */
export declare const drafts: import("drizzle-orm/sqlite-core").SQLiteTableWithColumns<{
    name: "drafts";
    schema: undefined;
    columns: {
        conversationId: import("drizzle-orm/sqlite-core").SQLiteColumn<{
            name: string;
            tableName: "drafts";
            dataType: "string";
            data: string;
            driverParam: string;
            notNull: true;
            hasDefault: false;
            isPrimaryKey: true;
            isAutoincrement: false;
            hasRuntimeDefault: false;
            enumValues: [string, ...string[]];
            baseColumn: never;
            identity: undefined;
            generated: undefined;
        }, {}>;
        content: import("drizzle-orm/sqlite-core").SQLiteColumn<{
            name: string;
            tableName: "drafts";
            dataType: "string";
            data: string;
            driverParam: string;
            notNull: true;
            hasDefault: false;
            isPrimaryKey: false;
            isAutoincrement: false;
            hasRuntimeDefault: false;
            enumValues: [string, ...string[]];
            baseColumn: never;
            identity: undefined;
            generated: undefined;
        }, {}>;
        updatedAt: import("drizzle-orm/sqlite-core").SQLiteColumn<{
            name: string;
            tableName: "drafts";
            dataType: "number int53";
            data: number;
            driverParam: number;
            notNull: true;
            hasDefault: false;
            isPrimaryKey: false;
            isAutoincrement: false;
            hasRuntimeDefault: false;
            enumValues: undefined;
            baseColumn: never;
            identity: undefined;
            generated: undefined;
        }, {}>;
    };
    dialect: "sqlite";
    isAlias: false;
}>;
/** 进出库都要过一遍：drizzle 只保证类型，不保证行里真的是这些值 */
export declare const draftSchema: z.ZodObject<{
    conversationId: z.ZodString;
    content: z.ZodString;
    updatedAt: z.ZodNumber;
}, z.core.$strip>;
