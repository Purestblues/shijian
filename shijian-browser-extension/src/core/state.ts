import { BrowserAPI } from '../browser/interface';
import { ActivePage, BrowseData } from '../types';
import { normalizeBrowserOverride } from './browser-detect';
import { DEFAULT_PORT, PROTOCOL_VERSION, sanitizePort } from './config';

export class State {
  private browser: BrowserAPI;

  activePage: ActivePage | null = null;
  isSleep: boolean = false;
  reconnectFail: number = 0;
  notifyFailList: BrowseData[] = [];
  port: number = DEFAULT_PORT;
  isPaused: boolean = false;
  browserOverride: string = '';

  // save 合并到 microtask，同一个 handler 内多次调用合并为 1 次 storage.set
  private pendingWrite: boolean = false;
  private flushPromise: Promise<void> | null = null;

  constructor(browser: BrowserAPI) {
    this.browser = browser;
  }

  async load(fallbackBrowser: string = 'chrome'): Promise<void> {
    try {
      const data = await this.browser.storage.get([
        'activePage',
        'isSleep',
        'reconnectFail',
        'notifyFailList',
        'port',
        'isPaused',
        'browserOverride',
      ]);
      if (data.activePage) {
        // startTime 跨 SW 生命周期没意义，拉回 now 避免冻结/休眠后灌入巨值
        this.activePage = { ...data.activePage, startTime: Date.now() };
      }
      if (typeof data.isSleep === 'boolean') this.isSleep = data.isSleep;
      if (typeof data.reconnectFail === 'number') this.reconnectFail = data.reconnectFail;
      if (typeof data.port === 'number' || typeof data.port === 'string') {
        this.port = sanitizePort(data.port);
      }
      if (typeof data.isPaused === 'boolean') this.isPaused = data.isPaused;
      if (typeof data.browserOverride === 'string') {
        this.browserOverride = normalizeBrowserOverride(data.browserOverride);
      }
      if (Array.isArray(data.notifyFailList)) {
        // 兼容升级前暂存的离线队列：补齐 v2 协议版本与浏览器标识
        this.notifyFailList = data.notifyFailList
          .filter((item) => item && typeof item.Url === 'string' && item.Duration > 0)
          .map((item) => ({
            ...item,
            ProtocolVersion: PROTOCOL_VERSION,
            Browser: (item.Browser || this.browserOverride || fallbackBrowser).trim().toLowerCase(),
          }));
      }
    } catch {
      // ignore
    }
  }

  save(): Promise<void> {
    this.pendingWrite = true;
    if (!this.flushPromise) {
      // microtask 而非 setTimeout，同步代码段结束就 flush，延迟最低
      this.flushPromise = Promise.resolve().then(() => this.flush());
    }
    return this.flushPromise;
  }

  private async flush(): Promise<void> {
    // 循环到 pending 清空，写期间被再次标记的变更不会丢
    while (this.pendingWrite) {
      this.pendingWrite = false;
      const snapshot = {
        activePage: this.activePage,
        isSleep: this.isSleep,
        reconnectFail: this.reconnectFail,
        notifyFailList: this.notifyFailList,
        port: this.port,
        isPaused: this.isPaused,
        browserOverride: this.browserOverride,
      };
      try {
        await this.browser.storage.set(snapshot);
      } catch {
        // ignore
      }
    }
    this.flushPromise = null;
  }
}
