export { cn } from './lib/utils'
export { Button, buttonVariants, type ButtonVariants } from './components/ui/button'
export { Badge, badgeVariants, type BadgeVariants } from './components/ui/badge'
export { Avatar } from './components/ui/avatar'
export { Skeleton } from './components/ui/skeleton'
export { countLineChanges, type LineChangeStat } from './components/ui/diff-view/diff-stat'
export { Dropdown, type DropdownItem } from './components/ui/dropdown'
export { Drawer, type DrawerSide, type DrawerSize } from './components/ui/drawer'
export {
  FileTree,
  type FileDropPosition,
  type FileTreeContextAction,
  type FileTreeMove,
  type FileTreeNode,
} from './components/ui/file-tree'
export { SplitPane, type SplitterOrientation, type SplitterPanel } from './components/ui/splitter'
export { Tabs, type TabItem } from './components/ui/tabs'
export { TitleBar } from './components/ui/title-bar'
export { VirtualList } from './components/ui/virtual-list'
export { Toaster, toaster } from './components/ui/toast'
export { SearchInput } from './components/ui/search-input'
export { Accordion, type AccordionSection } from './components/ui/accordion'
export { Switch } from './components/ui/switch'
export { NumberInput } from './components/ui/number-input'
export {
  AgentTrace,
  AgentStepRow,
  type AgentPhase,
  type AgentStep,
  type AgentStepFileChange,
  type AgentStepImage,
  type AgentStepKind,
  type AgentStepStatus,
} from './components/ui/agent-trace'
export {
  PlanApprovalCard,
  type PlanApprovalDecision,
  type PlanApprovalOption,
  type PlanApprovalProposal,
  type PlanApprovalStep,
} from './components/ui/plan-approval'

// Re-export Ark UI headless primitives for custom composition across host and remote apps
export { ark } from '@ark-ui/vue/factory'
export { Accordion as ArkAccordion } from '@ark-ui/vue/accordion'
export { Avatar as ArkAvatar } from '@ark-ui/vue/avatar'
export { Collapsible as ArkCollapsible } from '@ark-ui/vue/collapsible'
export { Dialog as ArkDialog } from '@ark-ui/vue/dialog'
export { Drawer as ArkDrawer } from '@ark-ui/vue/drawer'
export { Menu as ArkMenu } from '@ark-ui/vue/menu'
export { NumberInput as ArkNumberInput } from '@ark-ui/vue/number-input'
export { Popover as ArkPopover } from '@ark-ui/vue/popover'
export { Select as ArkSelect } from '@ark-ui/vue/select'
export { Splitter as ArkSplitter } from '@ark-ui/vue/splitter'
export { Switch as ArkSwitch } from '@ark-ui/vue/switch'
export { Tabs as ArkTabs } from '@ark-ui/vue/tabs'
export { Toc as ArkToc } from '@ark-ui/vue/toc'
export { Tooltip as ArkTooltip } from '@ark-ui/vue/tooltip'
export { TreeView as ArkTreeView } from '@ark-ui/vue/tree-view'
export { Toast as ArkToast, createToaster } from '@ark-ui/vue/toast'
