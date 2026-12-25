export interface ActivePage {
  url: string;
  title: string;
  icon: string;
  startTime: number;
}

export interface BrowseData {
  /** 严格 v2 协议版本：服务端拒绝不携带该字段或版本不匹配的旧插件消息 */
  ProtocolVersion: 2;
  Url: string;
  Title: string;
  Icon: string;
  Duration: number;
  ActiveTime: number;
  /** 浏览器标识（如 chrome / edge / brave / vivaldi / opera / arc / firefox / safari） */
  Browser: string;
}

export interface ExtensionSettings {
  port: number;
  isPaused: boolean;
  browserOverride: string;
}

export interface SavedState {
  activePage?: ActivePage | null;
  isSleep?: boolean;
  reconnectFail?: number;
  notifyFailList?: BrowseData[];
  port?: number;
  isPaused?: boolean;
  browserOverride?: string;
}

export type EffectiveStatus = 'connected' | 'disconnected' | 'sleep' | 'paused';

export interface StatusSnapshot {
  status: EffectiveStatus;
  connectionStatus: 'connected' | 'disconnected' | 'sleep';
  port: number;
  wsUrl: string;
  isPaused: boolean;
  detectedBrowser: string;
  effectiveBrowser: string;
  browserOverride: string;
  activePage: {
    url: string;
    title: string;
    domain: string;
  } | null;
  queueLength: number;
  lastError: string;
  version: string;
}

export interface TabInfo {
  id: number;
  windowId: number;
  url?: string;
  title?: string;
  favIconUrl?: string;
  active: boolean;
}

export interface EventListener<T> {
  addListener: (callback: (arg: T, ...args: unknown[]) => void) => void;
  removeListener?: (callback: (arg: T, ...args: unknown[]) => void) => void;
}

export interface IconDetails {
  path: { [key: string]: string };
}

export interface AlarmInfo {
  periodInMinutes?: number;
  delayInMinutes?: number;
}

export interface Alarm {
  name: string;
}

export interface TabActiveInfo {
  tabId: number;
  windowId: number;
}

export interface TabChangeInfo {
  status?: string;
  url?: string;
}

export interface NavigationDetails {
  tabId: number;
  frameId: number;
  url: string;
}

export type BrowserType = 'chrome' | 'firefox' | 'safari';

export interface VisibilityMessage {
  type: 'visibility';
  state: 'visible' | 'hidden';
  url?: string;
}

export type PopupRequest =
  | { type: 'getStatus' }
  | { type: 'reconnect' }
  | { type: 'setPaused'; paused: boolean }
  | { type: 'updateSettings'; port?: number; browserOverride?: string };
