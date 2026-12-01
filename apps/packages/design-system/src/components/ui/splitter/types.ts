/**
 * 面板尺寸约束，单位是百分比（0-100）。
 *
 * 不要传 '180px' 这种字符串：zag 只在生成 CSS 时经 toCssPanelSize 转换，
 * 拖拽时的算术（minSize - collapsedSize、clamp）仍拿原值参与运算，字符串会算出 NaN。
 */
export interface SplitterPanel {
  /** 同时用作具名插槽名：<template #tree> 对应 { id: 'tree' } */
  id: string
  /** 最小占比，百分比 */
  minSize?: number
  /** 最大占比，百分比 */
  maxSize?: number
}

export type SplitterOrientation = 'horizontal' | 'vertical'
