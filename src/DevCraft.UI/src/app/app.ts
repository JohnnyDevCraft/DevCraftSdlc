import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { EventsService } from './core/events.service';
import { DialogHostComponent } from './shared/dialog-host.component';
import { ManagerAlertBannerComponent } from './shared/manager-alert-banner.component';
import { ServiceBannerComponent } from './shared/service-banner.component';
import { APP_VERSION } from './version';

interface NavItem {
  path: string;
  label: string;
}

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, DialogHostComponent, ServiceBannerComponent, ManagerAlertBannerComponent],
  template: `
    <div class="shell">
      <nav class="sidenav" aria-label="Main">
        <a class="brand" routerLink="/board" aria-label="DevCraft home">
          <svg class="mark" viewBox="0 0 48 32" aria-hidden="true">
            <path d="M2 4 L14 16 L2 28" fill="none" stroke="var(--green)" stroke-width="4" stroke-linejoin="miter" />
            <path d="M12 4 L24 16 L12 28" fill="none" stroke="var(--purple-light)" stroke-width="4" stroke-linejoin="miter" />
            <path d="M40 4 V22 Q40 28 34 28 H29" fill="none" stroke="var(--text)" stroke-width="4" stroke-linecap="square" />
          </svg>
          <span class="wordmark">DEVCRAFT</span>
        </a>
        <div class="divider" aria-hidden="true"></div>
        <ul>
          @for (item of nav; track item.path) {
            <li>
              <a [routerLink]="item.path" routerLinkActive="active">{{ item.label }}</a>
            </li>
          }
        </ul>
        <div class="nav-foot">
          <span class="live" [class.on]="events.connected()" aria-hidden="true"></span>
          <span class="label">{{ events.connected() ? 'Live' : 'Offline' }}</span>
        </div>
        <footer class="sidenav-credits">
          <p>Designed By: JohnnyDevCraft</p>
          <p>Version: {{ version }}</p>
          <p>Copyright © 2026</p>
        </footer>
      </nav>
      <main class="content">
        <dc-service-banner />
        <dc-manager-alert />
        <router-outlet />
      </main>
    </div>
    <dc-dialog-host />
  `,
})
export class App {
  protected readonly events = inject(EventsService);
  protected readonly version = APP_VERSION;

  protected readonly nav: NavItem[] = [
    { path: '/board', label: 'Board' },
    { path: '/work-items', label: 'Work Items' },
    { path: '/projects', label: 'Projects' },
    { path: '/repo-groups', label: 'Repo Groups' },
    { path: '/agents', label: 'Agents' },
    { path: '/library', label: 'Library' },
    { path: '/situational-awareness', label: 'Situational Awareness' },
    { path: '/settings', label: 'Settings' },
  ];

  constructor() {
    this.events.start();
  }
}
