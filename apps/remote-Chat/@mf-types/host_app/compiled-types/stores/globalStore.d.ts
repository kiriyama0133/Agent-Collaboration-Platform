import { type SupportedLocale } from '@agent/locales';
export type ThemeMode = 'light' | 'dark';
export type LocaleCode = SupportedLocale;
export type FontSize = 'sm' | 'md' | 'lg';
export type UserStatus = 'active' | 'inactive' | 'unactivated';
export interface GlobalUserProfile {
    userId: string;
    username: string;
    email: string;
    tenantId: string;
    companyName: string;
    status: UserStatus;
    avatarUrl?: string;
}
/**
 * 字号通过 CSS 变量落到 <html> 上，由 design-system 的
 * `html { font-size: var(--app-font-size, 16px) }` 消费，Tailwind 的 rem 尺寸随之等比缩放。
 */
export declare const FONT_SIZE_PX: Record<FontSize, string>;
export declare const globalStore: import("pinia").Store<"host-global", Pick<{
    user: import("vue").Ref<{
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null, GlobalUserProfile | {
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null>;
    theme: import("vue").Ref<ThemeMode, ThemeMode>;
    fontSize: import("vue").Ref<FontSize, FontSize>;
    locale: import("vue").Ref<SupportedLocale, SupportedLocale>;
    isAuthenticated: import("vue").ComputedRef<boolean>;
    setTheme: (nextTheme: ThemeMode) => void;
    toggleTheme: () => void;
    setFontSize: (nextFontSize: FontSize) => void;
    setLocale: (nextLocale: LocaleCode) => void;
    toggleLocale: () => void;
    setUser: (nextUser: GlobalUserProfile | null) => void;
}, "locale" | "user" | "theme" | "fontSize">, Pick<{
    user: import("vue").Ref<{
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null, GlobalUserProfile | {
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null>;
    theme: import("vue").Ref<ThemeMode, ThemeMode>;
    fontSize: import("vue").Ref<FontSize, FontSize>;
    locale: import("vue").Ref<SupportedLocale, SupportedLocale>;
    isAuthenticated: import("vue").ComputedRef<boolean>;
    setTheme: (nextTheme: ThemeMode) => void;
    toggleTheme: () => void;
    setFontSize: (nextFontSize: FontSize) => void;
    setLocale: (nextLocale: LocaleCode) => void;
    toggleLocale: () => void;
    setUser: (nextUser: GlobalUserProfile | null) => void;
}, "isAuthenticated">, Pick<{
    user: import("vue").Ref<{
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null, GlobalUserProfile | {
        userId: string;
        username: string;
        email: string;
        tenantId: string;
        companyName: string;
        status: UserStatus;
        avatarUrl?: string | undefined;
    } | null>;
    theme: import("vue").Ref<ThemeMode, ThemeMode>;
    fontSize: import("vue").Ref<FontSize, FontSize>;
    locale: import("vue").Ref<SupportedLocale, SupportedLocale>;
    isAuthenticated: import("vue").ComputedRef<boolean>;
    setTheme: (nextTheme: ThemeMode) => void;
    toggleTheme: () => void;
    setFontSize: (nextFontSize: FontSize) => void;
    setLocale: (nextLocale: LocaleCode) => void;
    toggleLocale: () => void;
    setUser: (nextUser: GlobalUserProfile | null) => void;
}, "setTheme" | "toggleTheme" | "setFontSize" | "setLocale" | "toggleLocale" | "setUser">>;
export type GlobalStoreInstance = typeof globalStore;
export default globalStore;
