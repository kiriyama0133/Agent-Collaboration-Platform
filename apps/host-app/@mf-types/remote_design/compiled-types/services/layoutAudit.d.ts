import type { Editor } from '@open-pencil/core';
export interface LayoutAuditIssue {
    code: 'child-out-of-bounds' | 'text-likely-overflow' | 'overlapping-siblings' | 'missing-parent' | 'non-autolayout-container';
    severity: 'warning' | 'info';
    nodeId: string;
    nodeName: string;
    message: string;
}
export interface LayoutAuditReport {
    ok: boolean;
    nodeCount: number;
    issueCount: number;
    issues: LayoutAuditIssue[];
}
/**
 * 布局体检器：在 AI 截图自检前发现文字溢出、子元素越界、未嵌套进父 Frame 的浮层、
 * 以及非 Auto Layout 容器内的同级重叠，帮助模型主动修复版面问题。
 */
export declare function auditCurrentPageLayout(editor: Editor): LayoutAuditReport;
