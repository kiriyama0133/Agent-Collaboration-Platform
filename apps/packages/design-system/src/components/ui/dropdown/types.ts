import type { Component } from 'vue'

export interface DropdownItem {
  /** 选中后回传的值 */
  value: string
  label: string
  icon?: Component
  /** 危险操作：红色文案，hover 用错误色浅底 */
  danger?: boolean
  disabled?: boolean
  /** 在该项之上插一条分割线 */
  separatorBefore?: boolean
}
