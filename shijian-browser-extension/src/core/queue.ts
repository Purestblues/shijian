import { BrowseData } from '../types';
import { CONFIG } from './config';

export class Queue {
  private items: BrowseData[] = [];
  private max: number = CONFIG.MAX_FAIL_QUEUE_SIZE;

  add(data: BrowseData): void {
    const last = this.items[this.items.length - 1];
    // 仅在确定连续（同 URL、同浏览器、gap 在 0-2s）时合并，且绝不将 gap 计入有效时长
    if (last && last.Url === data.Url && last.Browser === data.Browser) {
      const lastEndTime = last.ActiveTime + last.Duration;
      const gap = data.ActiveTime - lastEndTime;
      if (gap >= 0 && gap <= 2) {
        last.Duration += data.Duration;
        if (!last.SegmentId && data.SegmentId) {
          last.SegmentId = data.SegmentId;
        }
        return;
      }
    }

    this.items.push({ ...data });

    if (this.items.length > this.max) {
      const dropped = this.items.shift();
      if (dropped) {
        console.warn('[ShiJian] 队列溢出，丢弃最早数据:', dropped);
      }
    }
  }

  peek(): BrowseData | null {
    return this.items[0] || null;
  }

  remove(): BrowseData | null {
    return this.items.shift() || null;
  }

  length(): number {
    return this.items.length;
  }

  isEmpty(): boolean {
    return this.items.length === 0;
  }

  getAll(): BrowseData[] {
    return [...this.items];
  }

  setAll(items: BrowseData[]): void {
    this.items = [...items];
  }
}