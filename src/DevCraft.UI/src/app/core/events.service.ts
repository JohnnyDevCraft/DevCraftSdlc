import { Injectable, OnDestroy, inject, signal } from '@angular/core';
import { Observable, Subject } from 'rxjs';
import { ConnectionService } from './connection.service';

export interface ServiceEvent {
  kind: string;
  id: string | null;
  at: string;
}

/**
 * Server-sent events from /api/events. EventSource cannot send headers, so the token goes in the query string.
 * Reconnects with a growing delay after an error. Subscribers refetch what they show on each message.
 */
@Injectable({ providedIn: 'root' })
export class EventsService implements OnDestroy {
  private readonly connection = inject(ConnectionService);
  private readonly subject = new Subject<ServiceEvent>();
  private source: EventSource | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | null = null;
  private retryDelay = 1000;
  private started = false;

  readonly connected = signal(false);

  get messages(): Observable<ServiceEvent> {
    this.start();
    return this.subject.asObservable();
  }

  start(): void {
    if (this.started || typeof EventSource === 'undefined') {
      return;
    }
    this.started = true;
    void this.open();
  }

  /** Close and reopen, for instance after the token changes. */
  restart(): void {
    this.close();
    this.started = false;
    this.start();
  }

  ngOnDestroy(): void {
    this.close();
    this.subject.complete();
  }

  private async open(): Promise<void> {
    try {
      const { baseUrl, token } = await this.connection.get();
      const source = new EventSource(`${baseUrl}/api/events?access_token=${encodeURIComponent(token)}`);
      this.source = source;
      source.onopen = () => {
        this.connected.set(true);
        this.retryDelay = 1000;
      };
      source.onmessage = (message) => {
        let event: ServiceEvent = { kind: 'unknown', id: null, at: new Date().toISOString() };
        try {
          event = JSON.parse(message.data) as ServiceEvent;
        } catch {
          // keep the generic event
        }
        this.subject.next(event);
      };
      source.onerror = () => {
        this.connected.set(false);
        source.close();
        this.scheduleReconnect();
      };
    } catch {
      this.scheduleReconnect();
    }
  }

  private scheduleReconnect(): void {
    if (this.retryTimer) {
      return;
    }
    this.retryTimer = setTimeout(() => {
      this.retryTimer = null;
      this.connection.reset();
      void this.open();
    }, this.retryDelay);
    this.retryDelay = Math.min(this.retryDelay * 2, 15000);
  }

  private close(): void {
    if (this.retryTimer) {
      clearTimeout(this.retryTimer);
      this.retryTimer = null;
    }
    this.source?.close();
    this.source = null;
    this.connected.set(false);
  }
}
