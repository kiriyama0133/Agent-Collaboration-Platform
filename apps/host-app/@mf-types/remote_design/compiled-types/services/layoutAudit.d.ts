import type { Editor } from '@open-pencil/core';
import type { LayoutAuditOptions, LayoutAuditReportDto, TextMeasurementResult } from '../types/canvas';
/**
 * 文本精确度量：基于 Canvas 2D 字体测量计算单行/折行后的像素宽高，
 * 避免 AI 盲猜按钮文字宽度或文本高度导致截断与溢出。
 */
export declare function measureTextMetrics(text: string, fontSize: number, maxWidth?: number): TextMeasurementResult;
/**
 * 布局体检器：在 AI 视觉自检前发现文字溢出、子元素越界、未嵌套进父 Frame 的浮层、
 * 以及非 Auto Layout 容器内的同级重叠；自动排除“文字/图标刻意叠在按钮底板上”的误报噪音，
 * 并支持按规则与严重级别过滤。
 */
export declare function auditCurrentPageLayout(editor: Editor, options?: LayoutAuditOptions): LayoutAuditReportDto;
