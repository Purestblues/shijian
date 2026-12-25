export type ConnectionStatus = 'connected' | 'disconnected' | 'sleep';

export interface ConnectionCallbacks {
  onConnected: () => void;
  onDisconnected: () => void;
  onSleep: () => void;
  onWake: () => void;
  onMessage: (data: string) => void;
}

export class Connection {
  private ws: WebSocket | null = null;
  private isConnected: boolean = false;
  private isSleep: boolean = false;
  private lastError: string = '';
  private currentUrl: string = '';
  private callbacks: ConnectionCallbacks;

  constructor(callbacks: ConnectionCallbacks) {
    this.callbacks = callbacks;
  }

  connect(url: string): void {
    this.currentUrl = url;
    // 先清理旧连接，防止旧 WebSocket 的回调干扰新连接
    this.teardownSocket();

    // 重置状态
    this.isConnected = false;
    this.isSleep = false;

    let socket: WebSocket;
    try {
      socket = new WebSocket(url);
    } catch (e) {
      this.lastError = e instanceof Error ? e.message : '无法建立连接';
      return;
    }
    this.ws = socket;

    socket.onopen = () => {
      if (this.ws !== socket) return;
      this.isConnected = true;
      this.lastError = '';
      console.log('[ShiJian] WebSocket 已连接:', url);
      this.callbacks.onConnected();
    };

    socket.onmessage = (event) => {
      if (this.ws !== socket) return;
      if (event.data === 'sleep') {
        this.isSleep = true;
        console.log('[ShiJian] 进入睡眠模式');
        this.callbacks.onSleep();
      } else if (event.data === 'wake') {
        this.isSleep = false;
        console.log('[ShiJian] 唤醒');
        this.callbacks.onWake();
      } else if (event.data === 'pong') {
        this.lastError = '';
      } else {
        this.callbacks.onMessage(event.data);
      }
    };

    socket.onclose = (event) => {
      if (this.ws !== socket) return;
      const wasConnected = this.isConnected;
      this.isConnected = false;
      this.ws = null;
      if (!wasConnected && !this.lastError) {
        this.lastError = `无法连接到本地服务（code ${event.code}）`;
      }
      if (wasConnected) {
        console.warn('[ShiJian] WebSocket 连接断开');
        this.callbacks.onDisconnected();
      }
    };

    socket.onerror = () => {
      if (this.ws !== socket) return;
      this.lastError = '连接失败，请确认桌面端已开启网站浏览统计且端口一致';
      console.warn('[ShiJian] WebSocket 连接错误:', url);
    };
  }

  disconnect(): void {
    this.teardownSocket();
    this.isConnected = false;
  }

  send(data: string): boolean {
    if (!this.isConnected || !this.ws || this.ws.readyState !== WebSocket.OPEN) {
      return false;
    }
    try {
      this.ws.send(data);
      return true;
    } catch {
      return false;
    }
  }

  getStatus(): ConnectionStatus {
    if (this.isSleep) return 'sleep';
    if (this.isConnected) return 'connected';
    return 'disconnected';
  }

  getLastError(): string {
    return this.lastError;
  }

  getCurrentUrl(): string {
    return this.currentUrl;
  }

  isSleeping(): boolean {
    return this.isSleep;
  }

  setSleep(value: boolean): void {
    this.isSleep = value;
  }

  private teardownSocket(): void {
    if (!this.ws) return;
    try {
      this.ws.onopen = null;
      this.ws.onmessage = null;
      this.ws.onclose = null;
      this.ws.onerror = null;
      this.ws.close();
    } catch {
      // ignore
    }
    this.ws = null;
  }
}
