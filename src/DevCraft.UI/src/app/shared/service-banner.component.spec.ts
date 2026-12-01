import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ServiceBannerComponent } from './service-banner.component';
import { ApiService } from '../core/api.service';
import { ConnectionService } from '../core/connection.service';

async function render(health: () => Promise<unknown>, status: string | null) {
  const control = vi.fn(async (verb: string) => (verb === 'status' ? { state: status } : { ok: true, state: 'Running' }));
  TestBed.configureTestingModule({
    imports: [ServiceBannerComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: { health: vi.fn(health) } },
      { provide: ConnectionService, useValue: { isDesktop: status !== null, serviceControl: control, reset: vi.fn() } },
    ],
  });
  const fixture = TestBed.createComponent(ServiceBannerComponent);
  await fixture.componentInstance.check();
  fixture.detectChanges();
  return { fixture, control, text: () => (fixture.nativeElement as HTMLElement).textContent ?? '' };
}

describe('ServiceBanner', () => {
  it('stays hidden when the service is running', async () => {
    const { fixture } = await render(async () => ({ status: 'running' }), 'Running');
    expect((fixture.nativeElement as HTMLElement).querySelector('.service-banner')).toBeNull();
  });

  it('offers Start when the service is stopped', async () => {
    const { fixture, control, text } = await render(() => Promise.reject(new Error('down')), 'Stopped');
    expect(text()).toContain('The DevCraft service is not running');
    const button = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).find((b) => b.textContent?.includes('Start'));
    expect(button).toBeTruthy();
    button!.click();
    await Promise.resolve();
    expect(control).toHaveBeenCalledWith('start');
  });

  it('offers Install when the service is not installed', async () => {
    const { fixture, text } = await render(() => Promise.reject(new Error('down')), 'NotInstalled');
    expect(text()).toContain('not installed');
    const labels = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).map((b) => b.textContent?.trim());
    expect(labels).toContain('Install service');
  });
});
