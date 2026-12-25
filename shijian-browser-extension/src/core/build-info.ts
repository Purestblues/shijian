import { BrowseData } from '../types';
import { PROTOCOL_VERSION } from './config';

// 构建期由 scripts/build.js 通过 esbuild `define` 注入（chrome / firefox / safari）
declare const __SHIJIAN_BROWSER__: string;

export const BUILD_TARGET: string =
  typeof __SHIJIAN_BROWSER__ === 'string' && __SHIJIAN_BROWSER__ ? __SHIJIAN_BROWSER__ : 'chrome';

/** 统一构造严格 v2 协议上报体，必填 ProtocolVersion=2 与 Browser */
export function createBrowseData(
  url: string,
  title: string,
  icon: string,
  duration: number,
  activeTime: number,
  browser: string,
): BrowseData {
  const normalizedBrowser = (browser || BUILD_TARGET || 'chrome').trim().toLowerCase();
  return {
    ProtocolVersion: PROTOCOL_VERSION,
    Url: url,
    Title: title,
    Icon: icon,
    Duration: duration,
    ActiveTime: activeTime,
    Browser: normalizedBrowser,
  };
}
