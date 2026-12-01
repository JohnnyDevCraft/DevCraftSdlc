import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { ConnectionService } from '../core/connection.service';
import { ServiceState, ServiceVerb } from '../core/models';

/**
 * The desktop app needs the DevCraft service. When the service does not answer, this banner says so and offers to
 * install or start it (through the CLI, in the desktop app).
 */
@Component({
  selector: 'dc-service-banner',
  imports: [RouterLink],
  template: `
    @if (down()) {
      <div class="service-banner" role="alert">
        <div class="message">
          <strong>The DevCraft service is not running.</strong>
          @if (state() === 'NotInstalled') {
            It is not installed on this computer. The desktop app needs it.
          } @else {
            The desktop app needs it to show your work.
          }
          @if (error()) {
            <span class="error">{{ error() }}</span>
          }
        </div>
        @if (connection.isDesktop) {
          @if (state() === 'NotInstalled') {
            <button type="button" class="primary" [disabled]="busy()" (click)="run('install')">Install service</button>
          } @else {
            <button type="button" class="primary" [disabled]="busy()" (click)="run('start')">Start service</button>
          }
        } @else {
          <span class="hint">Run <code>devcraft service start</code> in a terminal.</span>
        }
        <a routerLink="/settings">Settings</a>
      </div>
    }
  `,
  styles: `
    .service-banner {
      display: flex;
      align-items: center;
      gap: 16px;
      flex-wrap: wrap;
      margin: 0 0 20px;
      padding: 14px 18px;
      background: var(--green-surface, #0f3622);
      border: 1px solid var(--green, #22d85f);
      clip-path: polygon(0 0, calc(100% - 14px) 0, 100% 14px, 100% 100%, 14px 100%, 0 calc(100% - 14px));
      color: var(--text, #e2eef1);
    }
    .message { flex: 1 1 320px; }
    .error { display: block; margin-top: 6px; color: #ff8f8f; }
    a { color: var(--green, #22d85f); }
  `,
})
export class ServiceBannerComponent implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  protected readonly connection = inject(ConnectionService);
  private timer: ReturnType<typeof setInterval> | null = null;

  protected readonly down = signal(false);
  protected readonly state = signal<ServiceState | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    void this.check();
    this.timer = setInterval(() => void this.check(), 10000);
  }

  ngOnDestroy(): void {
    if (this.timer) {
      clearInterval(this.timer);
    }
  }

  async check(): Promise<void> {
    try {
      await this.api.health();
      this.down.set(false);
      this.error.set(null);
      return;
    } catch {
      this.down.set(true);
    }

    if (this.connection.isDesktop) {
      try {
        const result = await this.connection.serviceControl('status');
        this.state.set(result.state ?? null);
      } catch {
        this.state.set(null);
      }
    }
  }

  protected async run(verb: ServiceVerb): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await this.connection.serviceControl(verb);
      if (result.ok === false) {
        this.error.set(result.error ?? `Could not ${verb} the service.`);
      }

      this.connection.reset();
      await new Promise((resolve) => setTimeout(resolve, 1500));
      await this.check();
    } catch (failure) {
      this.error.set(failure instanceof Error ? failure.message : String(failure));
    } finally {
      this.busy.set(false);
    }
  }
}
