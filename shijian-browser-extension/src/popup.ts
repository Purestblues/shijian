import { BROWSER_OPTIONS, browserLabel } from './core/browser-detect';
import { DEFAULT_PORT, isValidPort, MAX_PORT, MIN_PORT, WS_PATH } from './core/config';
import { PopupRequest, StatusSnapshot } from './types';

declare const browser: {
  runtime?: {
    sendMessage: (msg: unknown) => Promise<PopupResponse>;
  };
};

interface PopupResponse {
  ok: boolean;
  status?: StatusSnapshot;
  error?: string;
}

function sendMessage(msg: PopupRequest): Promise<PopupResponse> {
  if (typeof chrome !== 'undefined' && chrome.runtime?.sendMessage) {
    return new Promise((resolve) => {
      chrome.runtime.sendMessage(msg, (response: PopupResponse | undefined) => {
        if (chrome.runtime.lastError) {
          resolve({ ok: false, error: chrome.runtime.lastError.message || '后台无响应' });
          return;
        }
        resolve(response || { ok: false, error: '后台未返回状态' });
      });
    });
  }
  if (typeof browser !== 'undefined' && browser.runtime?.sendMessage) {
    return browser.runtime.sendMessage(msg).catch((e: unknown) => ({
      ok: false,
      error: e instanceof Error ? e.message : '后台无响应',
    }));
  }
  return Promise.resolve({ ok: false, error: '不支持当前浏览器运行时' });
}

function byId<T extends HTMLElement>(id: string): T {
  const el = document.getElementById(id);
  if (!el) throw new Error(`Missing element: ${id}`);
  return el as T;
}

const statusPill = byId<HTMLSpanElement>('statusPill');
const statusText = byId<HTMLSpanElement>('statusText');
const versionLabel = byId<HTMLDivElement>('versionLabel');
const pageTitle = byId<HTMLDivElement>('pageTitle');
const pageDomain = byId<HTMLDivElement>('pageDomain');
const browserBadge = byId<HTMLSpanElement>('browserBadge');
const queueCount = byId<HTMLSpanElement>('queueCount');
const errorBanner = byId<HTMLDivElement>('errorBanner');
const pauseBtn = byId<HTMLButtonElement>('pauseBtn');
const reconnectBtn = byId<HTMLButtonElement>('reconnectBtn');
const summaryPort = byId<HTMLSpanElement>('summaryPort');
const portInput = byId<HTMLInputElement>('portInput');
const savePortBtn = byId<HTMLButtonElement>('savePortBtn');
const portHint = byId<HTMLSpanElement>('portHint');
const browserSelect = byId<HTMLSelectElement>('browserSelect');

let currentStatus: StatusSnapshot | null = null;
let portDirty = false;

function populateBrowserSelect(detectedBrowser: string, selectedOverride: string): void {
  browserSelect.innerHTML = '';
  for (const option of BROWSER_OPTIONS) {
    const el = document.createElement('option');
    el.value = option.value;
    el.textContent = option.value === ''
      ? `自动识别（当前：${browserLabel(detectedBrowser)}）`
      : option.label;
    browserSelect.appendChild(el);
  }
  browserSelect.value = selectedOverride;
  if (browserSelect.value !== selectedOverride && selectedOverride) {
    const custom = document.createElement('option');
    custom.value = selectedOverride;
    custom.textContent = selectedOverride;
    browserSelect.appendChild(custom);
    browserSelect.value = selectedOverride;
  }
}

function render(snapshot: StatusSnapshot): void {
  currentStatus = snapshot;
  versionLabel.textContent = `v${snapshot.version}`;

  statusPill.className = `status-pill status-${snapshot.status}`;
  switch (snapshot.status) {
    case 'connected':
      statusText.textContent = '已连接';
      break;
    case 'paused':
      statusText.textContent = '已暂停';
      break;
    case 'sleep':
      statusText.textContent = '休眠中';
      break;
    default:
      statusText.textContent = '未连接';
      break;
  }

  if (snapshot.activePage) {
    pageTitle.textContent = snapshot.activePage.title || snapshot.activePage.domain;
    pageDomain.textContent = snapshot.activePage.domain;
  } else {
    pageTitle.textContent = snapshot.isPaused ? '已暂停统计' : '当前无活跃网页';
    pageDomain.textContent = '—';
  }

  browserBadge.textContent = browserLabel(snapshot.effectiveBrowser);
  queueCount.textContent = String(snapshot.queueLength);
  summaryPort.textContent = `127.0.0.1:${snapshot.port}`;

  if (!portDirty) {
    portInput.value = String(snapshot.port);
  }

  populateBrowserSelect(snapshot.detectedBrowser, snapshot.browserOverride);

  pauseBtn.textContent = snapshot.isPaused ? '恢复统计' : '暂停统计';

  if (snapshot.lastError && snapshot.connectionStatus !== 'connected' && !snapshot.isPaused) {
    errorBanner.textContent = snapshot.lastError;
    errorBanner.classList.remove('hidden');
  } else {
    errorBanner.classList.add('hidden');
  }
}

function showError(message: string): void {
  errorBanner.textContent = message;
  errorBanner.classList.remove('hidden');
}

function setPortHint(message: string, kind: 'default' | 'error' | 'ok' = 'default'): void {
  portHint.textContent = message;
  portHint.className = kind === 'default' ? 'field-hint' : `field-hint ${kind}`;
}

async function refresh(): Promise<void> {
  const res = await sendMessage({ type: 'getStatus' });
  if (res.ok && res.status) {
    render(res.status);
  } else {
    showError(res.error || '无法读取后台状态');
  }
}

pauseBtn.addEventListener('click', async () => {
  if (!currentStatus) return;
  pauseBtn.disabled = true;
  const res = await sendMessage({ type: 'setPaused', paused: !currentStatus.isPaused });
  pauseBtn.disabled = false;
  if (res.ok && res.status) {
    render(res.status);
  } else {
    showError(res.error || '切换统计状态失败');
  }
});

reconnectBtn.addEventListener('click', async () => {
  reconnectBtn.disabled = true;
  const res = await sendMessage({ type: 'reconnect' });
  setTimeout(async () => {
    reconnectBtn.disabled = false;
    await refresh();
  }, 450);
  if (res.ok && res.status) {
    render(res.status);
  }
});

portInput.addEventListener('input', () => {
  portDirty = true;
  setPortHint(`范围 ${MIN_PORT}–${MAX_PORT} · 默认 ${DEFAULT_PORT}`);
});

savePortBtn.addEventListener('click', async () => {
  const raw = portInput.value.trim();
  if (!isValidPort(raw)) {
    setPortHint(`请输入 ${MIN_PORT} 到 ${MAX_PORT} 之间的整数`, 'error');
    return;
  }
  const port = Number.parseInt(raw, 10);
  savePortBtn.disabled = true;
  const res = await sendMessage({ type: 'updateSettings', port });
  savePortBtn.disabled = false;
  if (res.ok && res.status) {
    portDirty = false;
    render(res.status);
    setPortHint(`已保存并重连 127.0.0.1:${port}${WS_PATH}`, 'ok');
    setTimeout(refresh, 500);
  } else {
    setPortHint(res.error || '保存端口失败', 'error');
  }
});

browserSelect.addEventListener('change', async () => {
  const res = await sendMessage({ type: 'updateSettings', browserOverride: browserSelect.value });
  if (res.ok && res.status) {
    render(res.status);
  } else {
    showError(res.error || '更新浏览器身份失败');
  }
});

refresh();
setInterval(refresh, 2000);
