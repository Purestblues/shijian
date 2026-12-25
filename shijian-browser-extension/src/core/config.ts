export const DEFAULT_PORT = 8908;
export const MIN_PORT = 1024;
export const MAX_PORT = 65535;
export const WS_PATH = '/ws/web-sentry';
export const PROTOCOL_VERSION = 2 as const;
export const EXTENSION_VERSION = '3.0.0';

export const CONFIG = {
  DEFAULT_PORT,
  MIN_PORT,
  MAX_PORT,
  WS_PATH,
  PROTOCOL_VERSION,
  HEARTBEAT_INTERVAL_MIN: 0.5,
  SAVE_INTERVAL_MIN: 0.5,
  RENOTIFY_INTERVAL_MIN: 0.5,
  RECONNECT_FAIL_SLEEP: 5,
  URL_CHANGE_DEBOUNCE_MS: 300,
  MAX_FAIL_QUEUE_SIZE: 100,
  // 单次保存时长上限，超过就丢弃，避免休眠/SW 冻结后灌入巨值
  MAX_SAVE_STEP_SECS: 90,
  // chrome.idle 检测阈值，最小 15s
  IDLE_DETECTION_SECS: 60,
};

/** 校验并归一化端口号，非法值回退默认端口 8908 */
export function sanitizePort(value: unknown): number {
  const num = typeof value === 'string' ? Number.parseInt(value.trim(), 10) : Number(value);
  if (!Number.isInteger(num) || num < MIN_PORT || num > MAX_PORT) {
    return DEFAULT_PORT;
  }
  return num;
}

export function isValidPort(value: unknown): boolean {
  const num = typeof value === 'string' ? Number.parseInt(value.trim(), 10) : Number(value);
  return Number.isInteger(num) && num >= MIN_PORT && num <= MAX_PORT;
}

export function buildWsUrl(port: number): string {
  return `ws://127.0.0.1:${sanitizePort(port)}${WS_PATH}`;
}
