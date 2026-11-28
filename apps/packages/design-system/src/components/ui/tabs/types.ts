import type { Component } from 'vue'

export interface TabItem {
  value: string
  label: string
  icon?: Component
  disabled?: boolean
}
