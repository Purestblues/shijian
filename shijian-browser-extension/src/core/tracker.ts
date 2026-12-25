import { BrowserAPI } from '../browser/interface';
import { BrowseData, PopupRequest, StatusSnapshot, TabInfo } from '../types';
import { normalizeBrowserOverride, probeRuntimeBrowser } from './browser-detect';
import { BUILD_TARGET, createBrowseData } from './build-info';
import { buildWsUrl, CONFIG, EXTENSION_VERSION, isValidPort } from './config';
import { Connection } from './connection';
import { Queue } from './queue';
import { State } from './state';

declare const browser: {
  runtime?: {
    onMessage?: {
      addListener: (
        listener: (
          msg: unknown,
          sender: { tab?: { id?: number } },
          sendResponse?: (response?: unknown) => void,
        ) => boolean | Promise<unknown> | void,
      ) => void;
    };
  };
};

const INTERNAL_PREFIXES = [
  'chrome://', 'chrome-extension://', 'about:',
  'edge://', 'edge-extension://', 'firefox://',
  'file://', 'data:', 'javascript:', 'blob:',
  'brave://', 'opera://', 'vivaldi://', 'safari://',
  'safari-extension://', 'safari-web-extension://',
];

const IGNORE_TITLES = [
  '新标签页', '新标签', 'new tab', 'newtab',
  'about:blank', '空白页', 'blank page',
];

function extractDomainSafe(url: string): string {
  try {
    return new URL(url).host;
  } catch {
    return url;
  }
}

export class Tracker {
  private browser: BrowserAPI;
  private connection: Connection;
  private state: State;
  private queue: Queue;
  private currentWindowId: number = -1;
  private currentTabId: number = -1;
  private urlChangeDebounceTimer: ReturnType<typeof setTimeout> | null = null;
  private isPageVisible: boolean = true;
  private isWindowFocused: boolean = false;
  private isUserIdle: boolean = false;
  private idleEventReceived: boolean = false;
  private lastSavedTime: number = 0;
  private started: boolean = false;
  private initialized: boolean = false;
  private detectedBrowser: string;

  constructor(browser: BrowserAPI) {
    this.browser = browser;
    this.state = new State(browser);
    this.queue = new Queue();
    this.detectedBrowser = probeRuntimeBrowser(BUILD_TARGET);
    this.connection = new Connection({
      onConnected: () => this.handleConnected(),
      onDisconnected: () => this.handleDisconnected(),
      onSleep: () => this.handleSleep(),
      onWake: () => this.handleWake(),
      onMessage: () => {},
    });
  }

  private getEffectiveBrowser(): string {
    return this.state.browserOverride || this.detectedBrowser || BUILD_TARGET;
  }

  private getWsUrl(): string {
    return buildWsUrl(this.state.port);
  }

  async start(): Promise<void> {
    if (this.started) return;
    this.started = true;

    await this.state.load(this.detectedBrowser);
    this.queue.setAll(this.state.notifyFailList);

    // SW 重启后非持久化态重置，等首次事件自纠
    this.isPageVisible = true;
    this.isWindowFocused = false;
    this.isUserIdle = false;
    this.idleEventReceived = false;

    try {
      const win = await this.browser.windows.getCurrent();
      if (win) this.currentWindowId = win.id;
    } catch {
      // ignore
    }

    this.connection.connect(this.getWsUrl());

    this.browser.alarms.create('heartbeat', { periodInMinutes: CONFIG.HEARTBEAT_INTERVAL_MIN });
    this.browser.alarms.create('save', { periodInMinutes: CONFIG.SAVE_INTERVAL_MIN });
    this.browser.alarms.create('renotify', { periodInMinutes: CONFIG.RENOTIFY_INTERVAL_MIN });

    this.browser.tabs.onActivated.addListener((info) => this.handleTabActivated(info));
    this.browser.tabs.onUpdated.addListener((tabId, changeInfo, tab) => this.handleTabUpdated(tabId, changeInfo, tab));
    this.browser.windows.onFocusChanged.addListener((windowId) => this.handleWindowFocusChanged(windowId));

    if (this.browser.webNavigation?.onHistoryStateUpdated) {
      this.browser.webNavigation.onHistoryStateUpdated.addListener((details) => this.handleHistoryStateUpdated(details));
    }

    this.browser.runtime.onSuspend.addListener(() => this.handleSuspend());

    this.setupIdleListener();
    this.setupMessageListener();

    await this.probeInitialState();
    this.refreshIcon();
  }

  getStatusSnapshot(): StatusSnapshot {
    const connStatus = this.connection.getStatus();
    const active = this.state.activePage;
    return {
      status: this.state.isPaused ? 'paused' : connStatus,
      connectionStatus: connStatus,
      port: this.state.port,
      wsUrl: this.getWsUrl(),
      isPaused: this.state.isPaused,
      detectedBrowser: this.detectedBrowser,
      effectiveBrowser: this.getEffectiveBrowser(),
      browserOverride: this.state.browserOverride,
      activePage: active?.url
        ? {
            url: active.url,
            title: active.title || extractDomainSafe(active.url),
            domain: extractDomainSafe(active.url),
          }
        : null,
      queueLength: this.queue.length(),
      lastError: this.connection.getLastError(),
      version: EXTENSION_VERSION,
    };
  }

  async manualReconnect(): Promise<StatusSnapshot> {
    this.state.reconnectFail = 0;
    this.state.isSleep = false;
    await this.state.save();
    this.connection.connect(this.getWsUrl());
    this.refreshIcon();
    return this.getStatusSnapshot();
  }

  async setPaused(paused: boolean): Promise<StatusSnapshot> {
    if (this.state.isPaused === paused) {
      return this.getStatusSnapshot();
    }

    if (paused) {
      // 暂停前先把已经积累的时长结算入队/发送
      this.saveActivePageDuration();
      this.state.isPaused = true;
    } else {
      this.state.isPaused = false;
      if (this.state.activePage?.url) {
        this.state.activePage.startTime = Date.now();
        this.lastSavedTime = 0;
      }
      await this.validateActivePage();
    }
    await this.state.save();
    this.refreshIcon();
    return this.getStatusSnapshot();
  }

  async updateSettings(patch: { port?: number; browserOverride?: string }): Promise<StatusSnapshot> {
    let portChanged = false;
    if (patch.port !== undefined) {
      if (!isValidPort(patch.port)) {
        throw new Error('端口必须在 1024 到 65535 之间');
      }
      const nextPort = Number(patch.port);
      if (nextPort !== this.state.port) {
        this.state.port = nextPort;
        portChanged = true;
      }
    }

    if (patch.browserOverride !== undefined) {
      this.state.browserOverride = normalizeBrowserOverride(patch.browserOverride);
    }

    await this.state.save();
    if (portChanged) {
      await this.manualReconnect();
    }
    return this.getStatusSnapshot();
  }

  private refreshIcon(): void {
    if (this.state.isPaused) {
      this.setIcon('inactive');
      return;
    }
    this.setIcon(this.connection.getStatus() === 'connected' ? 'active' : 'inactive');
  }

  private async probeInitialState(): Promise<void> {
    if (this.browser.idle?.queryState) {
      try {
        const idleState = await this.browser.idle.queryState(CONFIG.IDLE_DETECTION_SECS);
        if (!this.idleEventReceived) {
          this.isUserIdle = idleState !== 'active';
        }
      } catch {
        // ignore
      }
    }

    try {
      const win = await this.browser.windows.getLastFocused();
      if (win) {
        this.currentWindowId = win.id;
        this.isWindowFocused = !!win.focused;
        if (this.isWindowFocused && this.state.activePage?.url) {
          this.state.activePage.startTime = Date.now();
          this.lastSavedTime = 0;
          this.state.save();
        }
      }
    } catch {
      // ignore
    }

    this.initialized = true;
  }

  private setupIdleListener(): void {
    if (!this.browser.idle?.onStateChanged) return;

    if (this.browser.idle.setDetectionInterval) {
      try {
        this.browser.idle.setDetectionInterval(CONFIG.IDLE_DETECTION_SECS);
      } catch {
        // ignore
      }
    }

    this.browser.idle.onStateChanged.addListener((state) => {
      this.idleEventReceived = true;
      this.handleIdleStateChanged(state);
    });
  }

  private handleIdleStateChanged(state: 'active' | 'idle' | 'locked'): void {
    if (state === 'active') {
      if (this.isUserIdle) {
        this.isUserIdle = false;
        if (this.state.activePage?.url) {
          this.state.activePage.startTime = Date.now();
          this.lastSavedTime = 0;
          this.state.save();
        }
      }
    } else {
      if (!this.isUserIdle) {
        this.saveActivePageDuration();
        this.isUserIdle = true;
      }
    }
  }

  private async handlePopupRequest(msg: PopupRequest): Promise<{ ok: boolean; status?: StatusSnapshot; error?: string }> {
    try {
      switch (msg.type) {
        case 'getStatus':
          return { ok: true, status: this.getStatusSnapshot() };
        case 'reconnect':
          return { ok: true, status: await this.manualReconnect() };
        case 'setPaused':
          return { ok: true, status: await this.setPaused(!!msg.paused) };
        case 'updateSettings':
          return {
            ok: true,
            status: await this.updateSettings({
              port: msg.port,
              browserOverride: msg.browserOverride,
            }),
          };
      }
    } catch (e) {
      return { ok: false, error: e instanceof Error ? e.message : String(e) };
    }
  }

  private isPopupRequest(msg: unknown): msg is PopupRequest {
    if (!msg || typeof msg !== 'object') return false;
    const type = (msg as { type?: unknown }).type;
    return type === 'getStatus' || type === 'reconnect' || type === 'setPaused' || type === 'updateSettings';
  }

  private setupMessageListener(): void {
    if (typeof chrome !== 'undefined' && chrome.runtime?.onMessage) {
      chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
        if (this.isPopupRequest(msg)) {
          this.handlePopupRequest(msg).then((res) => sendResponse(res));
          return true;
        }
        const m = msg as { type?: string; state?: string; url?: string };
        if (m?.type === 'visibility' && m.state) {
          this.handleVisibilityChange(sender.tab?.id, m.state as 'visible' | 'hidden', m.url);
        }
        return false;
      });
    } else if (typeof browser !== 'undefined' && browser.runtime?.onMessage) {
      browser.runtime.onMessage.addListener((msg: unknown, sender: { tab?: { id?: number } }) => {
        if (this.isPopupRequest(msg)) {
          return this.handlePopupRequest(msg);
        }
        const m = msg as { type?: string; state?: string; url?: string };
        if (m?.type === 'visibility' && m.state) {
          this.handleVisibilityChange(sender.tab?.id, m.state as 'visible' | 'hidden', m.url);
        }
        return false;
      });
    }
  }

  private handleVisibilityChange(tabId: number | undefined, state: 'visible' | 'hidden', url: string | undefined): void {
    if (tabId === undefined || tabId !== this.currentTabId) return;
    if (!url || !this.state.activePage?.url || !this.urlsMatch(url, this.state.activePage.url)) return;

    if (state === 'hidden' && this.isPageVisible) {
      this.isPageVisible = false;
      this.saveActivePageDuration();
    } else if (state === 'visible' && !this.isPageVisible) {
      this.isPageVisible = true;
      this.resumeActivePage();
    }
  }

  private urlsMatch(url1: string, url2: string): boolean {
    try {
      const u1 = new URL(url1);
      const u2 = new URL(url2);
      return u1.href === u2.href;
    } catch {
      return url1 === url2;
    }
  }

  /** 计算 startTime 到 now 的可信时长，超过 MAX_SAVE_STEP 视为休眠/冻结，整段丢弃 */
  private computeTrustedDuration(startTime: number, now: number): number {
    const raw = Math.floor((now - startTime) / 1000);
    if (raw <= 0) return 0;
    if (raw > CONFIG.MAX_SAVE_STEP_SECS) {
      console.warn('[ShiJian] 时间跨度异常，丢弃本段', {
        rawSecs: raw,
        cap: CONFIG.MAX_SAVE_STEP_SECS,
      });
      return 0;
    }
    return raw;
  }

  private saveActivePageDuration(): void {
    if (!this.state.activePage?.url || this.state.isPaused) return;

    const now = Date.now();
    if (now - this.lastSavedTime < 1000) return;

    const duration = this.computeTrustedDuration(this.state.activePage.startTime, now);
    if (duration > 0) {
      this.lastSavedTime = now;
      const activeTime = Math.floor(this.state.activePage.startTime / 1000);
      this.notifyServer(createBrowseData(
        this.state.activePage.url,
        this.state.activePage.title,
        this.state.activePage.icon,
        duration,
        activeTime,
        this.getEffectiveBrowser(),
      ));
    }

    this.state.activePage.startTime = now;
    this.state.save();
  }

  private resumeActivePage(): void {
    if (this.state.activePage?.url) {
      this.state.activePage.startTime = Date.now();
      this.state.save();
    }
  }

  private handleConnected(): void {
    this.state.reconnectFail = 0;
    this.state.isSleep = false;
    this.refreshIcon();
    this.flushQueue();
  }

  private flushQueue(): void {
    if (this.queue.isEmpty()) return;

    let attempts = 0;
    const maxAttempts = 50;

    while (!this.queue.isEmpty() && this.connection.getStatus() === 'connected' && attempts < maxAttempts) {
      attempts++;
      const item = this.queue.peek();
      if (!item) break;
      const payload = this.normalizeOutgoingPayload(item);
      const sent = this.connection.send(JSON.stringify(payload));
      if (sent) {
        this.queue.remove();
      } else {
        break;
      }
    }

    this.state.notifyFailList = this.queue.getAll();
    this.state.save();
  }

  private normalizeOutgoingPayload(data: BrowseData): BrowseData {
    return {
      ...data,
      ProtocolVersion: CONFIG.PROTOCOL_VERSION,
      Browser: (data.Browser || this.getEffectiveBrowser()).trim().toLowerCase(),
    };
  }

  private handleDisconnected(): void {
    this.refreshIcon();
  }

  private handleSleep(): void {
    this.state.isSleep = true;
    this.saveActivePage();
    this.refreshIcon();
  }

  private handleWake(): void {
    this.state.isSleep = false;
    this.state.save();
    this.refreshIcon();
    this.validateActivePage();
  }

  private handleSuspend(): void {
    this.saveActivePage();
    this.connection.disconnect();
  }

  handleAlarm(name: string): Promise<void> {
    switch (name) {
      case 'heartbeat':
        this.doHeartbeat();
        break;
      case 'save':
        this.doPeriodicSave();
        break;
      case 'renotify':
        this.doRenotify();
        break;
    }
    return Promise.resolve();
  }

  private doHeartbeat(): void {
    const status = this.connection.getStatus();
    const url = this.getWsUrl();

    if (status === 'sleep') {
      if (this.state.reconnectFail >= 1000) {
        this.state.reconnectFail = 0;
      }
      if (this.state.reconnectFail % 10 === 0) {
        this.connection.connect(url);
      }
      this.state.reconnectFail++;
      this.state.save();
      return;
    }

    if (status !== 'connected') {
      this.state.reconnectFail++;
      this.connection.connect(url);
      if (this.state.reconnectFail >= CONFIG.RECONNECT_FAIL_SLEEP && !this.state.isSleep) {
        this.state.isSleep = true;
        console.warn('[ShiJian] 重连失败次数达到阈值，进入 sleep 模式');
        this.state.save();
      }
      return;
    }

    this.state.reconnectFail = 0;
    this.connection.send('ping');
  }

  private doPeriodicSave(): void {
    if (!this.initialized) return;
    if (this.state.isPaused) return;
    if (!this.state.activePage?.url) return;
    if (!this.isPageVisible) return;
    if (!this.isWindowFocused) return;
    if (this.isUserIdle) return;

    const now = Date.now();
    const startTime = this.state.activePage.startTime;
    const duration = this.computeTrustedDuration(startTime, now);
    this.state.activePage.startTime = now;
    this.lastSavedTime = now;

    if (duration <= 0) {
      this.state.save();
      return;
    }

    this.notifyServer(createBrowseData(
      this.state.activePage.url,
      this.state.activePage.title,
      this.state.activePage.icon,
      duration,
      Math.floor(startTime / 1000),
      this.getEffectiveBrowser(),
    ));

    this.state.save();
  }

  private doRenotify(): void {
    this.flushQueue();
  }

  private async handleWindowFocusChanged(windowId: number): Promise<void> {
    if (windowId === this.browser.windows.WINDOW_ID_NONE) {
      if (this.isWindowFocused) {
        this.isWindowFocused = false;
        this.saveActivePageDuration();
      }
      return;
    }

    try {
      const win = await this.browser.windows.get(windowId);
      if (!win || (win.type !== 'normal' && win.type !== 'popup')) return;

      const isSwitchingWindow = this.currentWindowId !== windowId;
      const isResumingFocus = !this.isWindowFocused && !isSwitchingWindow;

      if (isSwitchingWindow) {
        this.saveActivePage();
      } else if (isResumingFocus) {
        if (this.state.activePage?.url) {
          this.state.activePage.startTime = Date.now();
          this.lastSavedTime = 0;
          this.state.save();
        }
      }

      this.currentWindowId = windowId;
      this.isWindowFocused = true;
      this.isPageVisible = true;
      this.validateActivePage();
    } catch {
      // ignore
    }
  }

  private async handleTabActivated(info: { tabId: number; windowId: number }): Promise<void> {
    if (info.windowId !== this.currentWindowId) return;

    this.isPageVisible = true;

    try {
      const tab = await this.browser.tabs.get(info.tabId);
      if (tab) {
        this.currentTabId = tab.id;
        this.onActivePage(tab);
      }
    } catch {
      // ignore
    }
  }

  private handleTabUpdated(_tabId: number, changeInfo: { status?: string; url?: string }, tab: TabInfo): void {
    if (tab.windowId !== this.currentWindowId) return;
    if (!tab.active) return;

    if (changeInfo.status === 'loading' && changeInfo.url) {
      this.saveActivePage();
      this.setActive(tab);
    } else if (changeInfo.status === 'complete') {
      this.onActivePage(tab);
    }
  }

  private handleHistoryStateUpdated(details: { tabId: number; frameId: number; url: string }): void {
    if (details.frameId !== 0) return;
    if (!details.url) return;

    const tabId = details.tabId;

    if (this.urlChangeDebounceTimer) clearTimeout(this.urlChangeDebounceTimer);
    this.urlChangeDebounceTimer = setTimeout(async () => {
      this.urlChangeDebounceTimer = null;
      try {
        const tab = await this.browser.tabs.get(tabId);
        if (!tab) return;
        if (tab.windowId !== this.currentWindowId) return;
        if (!tab.active) return;
        this.saveActivePage();
        this.onActivePage(tab);
      } catch {
        // ignore
      }
    }, CONFIG.URL_CHANGE_DEBOUNCE_MS);
  }

  private onActivePage(tab: TabInfo): void {
    if (this.state.isSleep) return;
    if (!tab?.url) return;

    this.currentTabId = tab.id;

    if (this.isInternalPage(tab.url, tab.title)) {
      if (this.state.activePage && !this.isInternalPage(this.state.activePage.url, this.state.activePage.title)) {
        this.saveActivePage();
      }
      return;
    }

    if (this.state.activePage?.url) {
      if (this.state.activePage.url !== tab.url) {
        this.saveActivePage();
        this.setActive(tab);
      } else {
        if (this.state.activePage.title !== (tab.title || '')) this.state.activePage.title = tab.title || '';
        if (this.state.activePage.icon !== (tab.favIconUrl || '')) this.state.activePage.icon = tab.favIconUrl || '';
        this.state.save();
      }
    } else {
      this.setActive(tab);
    }
  }

  private setActive(tab: TabInfo): void {
    if (!tab?.url) {
      this.state.activePage = null;
      this.state.save();
      return;
    }

    this.state.activePage = {
      url: tab.url,
      title: tab.title || '',
      icon: tab.favIconUrl || '',
      startTime: Date.now(),
    };

    this.isPageVisible = true;
    this.lastSavedTime = 0;
    this.state.save();
  }

  private saveActivePage(): void {
    if (!this.state.activePage?.url) return;

    const now = Date.now();
    const startTime = this.state.activePage.startTime;
    const duration = this.state.isPaused ? 0 : this.computeTrustedDuration(startTime, now);

    const { url: Url, title: Title, icon: Icon } = this.state.activePage;
    this.state.activePage = null;
    this.lastSavedTime = 0;
    this.state.save();

    if (duration <= 0) return;

    this.notifyServer(createBrowseData(
      Url,
      Title,
      Icon,
      duration,
      Math.floor(startTime / 1000),
      this.getEffectiveBrowser(),
    ));
  }

  private notifyServer(data: BrowseData): void {
    const payload = this.normalizeOutgoingPayload(data);
    console.log('[ShiJian] 发送浏览数据:', payload);
    const sent = this.connection.send(JSON.stringify(payload));
    if (!sent) {
      console.warn('[ShiJian] 发送失败，加入队列');
      this.queue.add(payload);
      this.state.notifyFailList = this.queue.getAll();
      this.state.save();
    }
  }

  private async validateActivePage(): Promise<void> {
    try {
      const tabs = await this.browser.tabs.query({ active: true, currentWindow: true });
      const tab = tabs[0];
      if (!tab) return;

      this.currentTabId = tab.id;

      if (this.state.activePage && this.state.activePage.url !== tab.url) {
        this.saveActivePage();
      }

      if (!this.state.activePage) {
        this.onActivePage(tab);
      }
    } catch {
      // ignore
    }
  }

  private setIcon(state: 'active' | 'inactive'): void {
    const file = state === 'active' ? 'icons/socket-active.png' : 'icons/socket-inactive.png';
    this.browser.action.setIcon({ path: { 16: file, 48: file, 128: file } }).catch(() => {});
  }

  private isInternalPage(url: string, title?: string): boolean {
    if (!url) return true;
    const lower = url.toLowerCase();

    if (INTERNAL_PREFIXES.some((p) => lower.startsWith(p))) return true;

    if (title) {
      const t = title.trim().toLowerCase();
      if (IGNORE_TITLES.includes(t)) return true;
    }

    return false;
  }
}
