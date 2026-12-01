import { Injectable, signal } from '@angular/core';
import { Connection, ServiceResult, ServiceVerb } from './models';

export const DEFAULT_BASE_URL = 'http://127.0.0.1:5517';
export const TOKEN_STORAGE_KEY = 'devcraft.token';

/**
 * Where the Local DevCraft API lives and the token to call it with. Inside Electron the preload bridge reads
 * AppConfig.json and the api-token file; in a plain browser (ng serve) it falls back to the default port and a
 * token pasted into Settings.
 */
@Injectable({ providedIn: 'root' })
export class ConnectionService {
  private cached: Promise<Connection> | null = null;

  /** The last resolved connection, for synchronous uses such as image URLs. */
  readonly current = signal<Connection | null>(null);

  get isDesktop(): boolean {
    return typeof window !== 'undefined' && !!window.devcraft;
  }

  get(): Promise<Connection> {
    if (!this.cached) {
      this.cached = this.resolve().then((connection) => {
        this.current.set(connection);
        return connection;
      });
      this.cached.catch(() => (this.cached = null));
    }
    return this.cached;
  }

  /** Forget the cached connection (after a token change or a service install). */
  reset(): void {
    this.cached = null;
  }

  storedToken(): string {
    try {
      return localStorage.getItem(TOKEN_STORAGE_KEY) ?? '';
    } catch {
      return '';
    }
  }

  saveToken(token: string): void {
    try {
      localStorage.setItem(TOKEN_STORAGE_KEY, token.trim());
    } catch {
      // storage unavailable; the token lives only for this session
    }
    this.reset();
  }

  serviceControl(verb: ServiceVerb): Promise<ServiceResult> {
    if (!window.devcraft) {
      return Promise.resolve({ ok: false, error: 'Service control is only available in the desktop app.' });
    }
    return window.devcraft.serviceControl(verb).finally(() => this.reset());
  }

  private async resolve(): Promise<Connection> {
    if (typeof window !== 'undefined' && window.devcraft) {
      const connection = await window.devcraft.getConnection();
      return { baseUrl: connection.baseUrl.replace(/\/+$/, ''), token: connection.token ?? '' };
    }
    return { baseUrl: DEFAULT_BASE_URL, token: this.storedToken() };
  }
}
