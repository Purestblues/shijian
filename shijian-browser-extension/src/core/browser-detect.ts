export interface BrowserOption {
  value: string;
  label: string;
}

export const BROWSER_OPTIONS: BrowserOption[] = [
  { value: '', label: '自动识别' },
  { value: 'chrome', label: 'Chrome' },
  { value: 'edge', label: 'Edge' },
  { value: 'brave', label: 'Brave' },
  { value: 'vivaldi', label: 'Vivaldi' },
  { value: 'opera', label: 'Opera' },
  { value: 'arc', label: 'Arc' },
  { value: 'chromium', label: 'Chromium' },
  { value: 'firefox', label: 'Firefox' },
  { value: 'safari', label: 'Safari' },
];

export interface DetectBrowserParams {
  buildTarget: string;
  userAgent?: string;
  brands?: ReadonlyArray<{ brand: string }>;
  override?: string;
}

export function normalizeBrowserOverride(raw: unknown): string {
  if (typeof raw !== 'string') return '';
  return raw.trim().toLowerCase();
}

/** 根据构建目标、UserAgentData brands 与 UA 自动识别具体浏览器标识 */
export function detectAutoBrowser(params: Omit<DetectBrowserParams, 'override'>): string {
  const target = (params.buildTarget || '').trim().toLowerCase();
  const ua = params.userAgent || '';
  const brandNames = (params.brands || []).map((b) => (b.brand || '').toLowerCase());

  if (target === 'firefox' || /Firefox\//i.test(ua)) {
    return 'firefox';
  }
  if (target === 'safari' || (/Safari\//i.test(ua) && !/Chrom(e|ium)\//i.test(ua))) {
    return 'safari';
  }

  // Chromium 系按品牌与 UA 精细识别
  if (brandNames.some((b) => b.includes('microsoft edge')) || /\bEdg\//i.test(ua)) {
    return 'edge';
  }
  if (brandNames.some((b) => b.includes('brave')) || /\bBrave\b/i.test(ua)) {
    return 'brave';
  }
  if (brandNames.some((b) => b.includes('vivaldi')) || /\bVivaldi\//i.test(ua)) {
    return 'vivaldi';
  }
  if (brandNames.some((b) => b.includes('opera')) || /\b(OPR|Opera)\//i.test(ua)) {
    return 'opera';
  }
  if (brandNames.some((b) => b === 'arc') || /\bArc\//i.test(ua)) {
    return 'arc';
  }

  return 'chrome';
}

/** 返回最终生效的浏览器标识（手动覆盖优先于自动识别） */
export function detectBrowserIdentity(params: DetectBrowserParams): string {
  const override = normalizeBrowserOverride(params.override);
  if (override) {
    return override;
  }
  return detectAutoBrowser(params);
}

export function browserLabel(id: string): string {
  const found = BROWSER_OPTIONS.find((item) => item.value === id);
  return found ? found.label : id;
}

/** 在扩展运行时环境中探测当前浏览器的 UA / userAgentData 信息 */
export function probeRuntimeBrowser(buildTarget: string): string {
  const nav = typeof navigator !== 'undefined'
    ? (navigator as Navigator & { userAgentData?: { brands?: Array<{ brand: string }> } })
    : undefined;
  return detectAutoBrowser({
    buildTarget,
    userAgent: nav?.userAgent || '',
    brands: nav?.userAgentData?.brands || [],
  });
}
