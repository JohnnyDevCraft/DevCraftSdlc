import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FeatureCardComponent } from './feature-card.component';
import { FeatureCard } from '../../core/models';

function card(extra: Partial<FeatureCard> = {}): FeatureCard {
  return {
    id: 'f1',
    name: 'Login API',
    status: 'Research',
    branch: null,
    isActive: false,
    runRequested: false,
    pullRequestUrl: null,
    statusChangedAt: '2026-11-30T10:00:00Z',
    startDate: '2026-11-30T10:00:00Z',
    completeDate: null,
    project: { id: 'p1', name: 'Api' },
    workItem: { id: 'w1', number: 7, name: 'Login', automationLevel: 'None', titleId: 'WI-7', externalUrl: null },
    workingCopy: null,
    waitingForOperator: false,
    waitingForCopy: false,
    noAgent: false,
    waitingForSlot: false,
    repoGroup: null,
    ...extra,
  };
}

@Component({
  imports: [FeatureCardComponent],
  template: `<dc-feature-card [card]="card()" [showAssignment]="show()" />`,
})
class HostComponent {
  readonly card = signal(card());
  readonly show = signal(true);
}

async function render(value: FeatureCard, show?: boolean): Promise<HTMLElement> {
  await TestBed.configureTestingModule({ imports: [HostComponent], providers: [provideRouter([])] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  fixture.componentInstance.card.set(value);
  if (show !== undefined) fixture.componentInstance.show.set(show);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

function labels(element: HTMLElement): string[] {
  return Array.from(element.querySelectorAll('.card-meta dt')).map((dt) => dt.textContent?.trim() ?? '');
}

describe('FeatureCard', () => {
  it('shows Branch and Repo Group by default when set', async () => {
    const element = await render(card({ branch: 'feature/x', repoGroup: 'A' }));

    expect(labels(element)).toContain('Branch');
    expect(element.querySelector('[data-repo-group]')?.textContent?.trim()).toBe('A');
  });

  it('shows the Local-only — no PR badge on a local-only card only', async () => {
    const local = await render(card({ localOnly: true }));
    expect(local.querySelector('[data-local-only]')?.textContent?.trim()).toBe('Local-only — no PR');
    TestBed.resetTestingModule();

    const remote = await render(card({ localOnly: false }));
    expect(remote.querySelector('[data-local-only]')).toBeNull();
  });

  it('shows neither row by default when unset, so the card does not grow', async () => {
    const element = await render(card());

    expect(labels(element)).not.toContain('Branch');
    expect(labels(element)).not.toContain('Repo Group');
  });

  it('hides both rows with showAssignment false', async () => {
    const element = await render(card({ branch: 'feature/x', repoGroup: 'A' }), false);

    expect(labels(element)).not.toContain('Branch');
    expect(element.querySelector('[data-repo-group]')).toBeNull();
  });
  it('shows both move buttons on an Implementation card', async () => {
    const element = await render(card({ status: 'Implementation' }));

    const buttons = Array.from(element.querySelectorAll('.card-actions button')).map((b) => b.textContent?.trim());
    expect(buttons).toContain('Move to Approval');
    expect(buttons).toContain('Move to Complete');
  });

  it('board card shows blocked reason', async () => {
    const element = await render(card({ status: 'Blocked', blockedReason: 'LimitReached' }));

    const badge = element.querySelector('[data-blocked-reason]');
    expect(badge?.textContent?.trim()).toBe('Blocked: resolution limit reached');
    expect(badge?.getAttribute('title')).toContain('Unblock');
  });

  it('shows no blocked reason for an open Feature', async () => {
    const element = await render(card({ blockedReason: null }));

    expect(element.querySelector('[data-blocked-reason]')).toBeNull();
  });
});
