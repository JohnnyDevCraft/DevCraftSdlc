import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { App } from './app';
import { ApiService } from './core/api.service';
import { ConnectionService } from './core/connection.service';
import { EventsService } from './core/events.service';
import { APP_VERSION } from './version';

describe('App sidebar', () => {
  it('shows the designer, the app version and the copyright in the sidebar footer', async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { health: vi.fn().mockResolvedValue({ status: 'running' }) } },
        { provide: ConnectionService, useValue: { isDesktop: false, serviceControl: vi.fn(), reset: vi.fn() } },
        { provide: EventsService, useValue: { start: vi.fn(), connected: signal(false), messages: new Subject() } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    await fixture.whenStable();

    const footer = (fixture.nativeElement as HTMLElement).querySelector('.sidenav .sidenav-credits') as HTMLElement;
    expect(footer).toBeTruthy();
    expect(footer.textContent).toContain('Designed By: JohnnyDevCraft');
    expect(APP_VERSION).toMatch(/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/);
    expect(footer.textContent).toContain(`Version: ${APP_VERSION}`);
    expect(footer.textContent).toContain('Copyright © 2026');
  });
});
