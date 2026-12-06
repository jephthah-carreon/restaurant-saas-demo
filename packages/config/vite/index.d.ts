import type { UserConfig } from 'vite';

export interface AppConfigOptions {
  /** Dev and preview port; Caddy proxies the app's host to it in dev mode. */
  port: number;
  /** Public path the app is served under, such as `/manage/` for the back office. */
  base?: string;
}

export function defineAppConfig(options: AppConfigOptions): UserConfig;
