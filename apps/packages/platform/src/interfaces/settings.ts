import type { AppSettings, AppSettingsPatch } from '../contracts/settings'

/** preload 注入的宿主设置通道；没有它说明当前平台不保存宿主机配置 */
export interface SettingsBridge {
  get(): Promise<AppSettings>
  update(patch: AppSettingsPatch): Promise<AppSettings>
}
