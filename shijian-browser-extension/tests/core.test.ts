import assert from 'node:assert/strict';
import test from 'node:test';

import { detectAutoBrowser, detectBrowserIdentity } from '../src/core/browser-detect';
import { createBrowseData } from '../src/core/build-info';
import { buildWsUrl, DEFAULT_PORT, isValidPort, PROTOCOL_VERSION, sanitizePort, WS_PATH } from '../src/core/config';
import { Queue } from '../src/core/queue';

test('config: port sanitization and ws url building', () => {
  assert.equal(DEFAULT_PORT, 8908);
  assert.equal(WS_PATH, '/ws/web-sentry');
  assert.equal(sanitizePort(9001), 9001);
  assert.equal(sanitizePort('9002'), 9002);
  assert.equal(sanitizePort(80), DEFAULT_PORT);
  assert.equal(sanitizePort(70000), DEFAULT_PORT);
  assert.equal(sanitizePort('abc'), DEFAULT_PORT);
  assert.equal(isValidPort(1024), true);
  assert.equal(isValidPort(65535), true);
  assert.equal(isValidPort(1023), false);
  assert.equal(isValidPort(65536), false);
  assert.equal(buildWsUrl(9123), 'ws://127.0.0.1:9123/ws/web-sentry');
  assert.equal(buildWsUrl(0), 'ws://127.0.0.1:8908/ws/web-sentry');
});

test('browser-detect: detects chromium variants, firefox, safari and respects override', () => {
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', userAgent: 'Mozilla/5.0 Chrome/135.0 Edg/135.0' }),
    'edge',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', brands: [{ brand: 'Brave' }, { brand: 'Chromium' }] }),
    'brave',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', userAgent: 'Mozilla/5.0 Vivaldi/6.8 Chrome/126.0' }),
    'vivaldi',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', userAgent: 'Mozilla/5.0 Chrome/126.0 OPR/112.0' }),
    'opera',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', brands: [{ brand: 'Arc' }] }),
    'arc',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'chrome', userAgent: 'Mozilla/5.0 Chrome/135.0 Safari/537.36' }),
    'chrome',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'firefox', userAgent: 'Mozilla/5.0 Firefox/135.0' }),
    'firefox',
  );
  assert.equal(
    detectAutoBrowser({ buildTarget: 'safari', userAgent: 'Mozilla/5.0 Version/18.0 Safari/605.1.15' }),
    'safari',
  );
  assert.equal(
    detectBrowserIdentity({
      buildTarget: 'chrome',
      userAgent: 'Mozilla/5.0 Chrome/135.0 Edg/135.0',
      override: '  Vivaldi ',
    }),
    'vivaldi',
  );
});

test('build-info: creates strict v2 browse payload', () => {
  const payload = createBrowseData('https://example.com', 'Example', '', 30, 1700000000, 'Edge');
  assert.equal(payload.ProtocolVersion, PROTOCOL_VERSION);
  assert.equal(payload.ProtocolVersion, 2);
  assert.equal(payload.Browser, 'edge');
  assert.equal(payload.Url, 'https://example.com');
  assert.equal(payload.Duration, 30);
});

test('queue: merges adjacent segments and keeps v2 fields', () => {
  const q = new Queue();
  q.add(createBrowseData('https://example.com', 'Example', '', 20, 1000, 'edge'));
  q.add(createBrowseData('https://example.com', 'Example', '', 15, 1025, 'edge'));
  assert.equal(q.length(), 1);
  const item = q.peek();
  assert.ok(item);
  assert.equal(item.ProtocolVersion, 2);
  assert.equal(item.Browser, 'edge');
  assert.equal(item.Duration, 40);
  assert.equal(item.ActiveTime, 1000);
});
