import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AutoMerge, AutoMergeReason, FeatureCard } from '../core/models';
import { FeatureCardComponent } from '../features/board/feature-card.component';
import { AutoMergeStatusComponent } from './auto-merge-status.component';
import display from '../../../../../tests/fixtures/auto-merge-display.json';

const card = (autoMerge: AutoMerge | null): FeatureCard => ({
  id: 'f1', name: 'Solo', status: 'Approval', branch: null, isActive: false, runRequested: false, pullRequestUrl: null,
  statusChangedAt: '2026-12-01T10:00:00Z', startDate: '2026-12-01T10:00:00Z', completeDate: null,
  project: { id: 'p1', name: 'Api' },
  workItem: { id: 'w1', number: 7, name: 'Login', automationLevel: 'None', titleId: 'WI-7', externalUrl: null },
  workingCopy: null, waitingForOperator: false, waitingForCopy: false, noAgent: false, waitingForSlot: false, repoGroup: null, autoMerge,
});

@Component({
  imports: [AutoMergeStatusComponent, FeatureCardComponent],
  template: `
    <dc-feature-card [card]="card()" />
    @if (card().autoMerge; as m) {
      <dc-auto-merge-status [merge]="m" [reasons]="reasons()" />
    }
  `,
})
class HostComponent {
  readonly card = signal<FeatureCard>(card(null));
  readonly reasons = signal<AutoMergeReason[]>([]);
}

async function render(autoMerge: AutoMerge | null, reasons: AutoMergeReason[] = []): Promise<HTMLElement> {
  await TestBed.configureTestingModule({ imports: [HostComponent], providers: [provideRouter([])] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  fixture.componentInstance.card.set(card(autoMerge));
  fixture.componentInstance.reasons.set(reasons);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

// TEST-113 (WI-145 R6): the same fixture the CLI reads, shown unchanged.
describe('automatic merge status', () => {
  for (const row of display.rows) {
    it(`shows the server's text: ${row.name}`, async () => {
      const element = await render(row.autoMerge, row.reasons);
      expect(element.querySelector('dc-feature-card [data-auto-merge]')?.textContent?.trim()).toBe(row.board);
      const shown = [
        element.querySelector('[data-merge-state]')?.textContent?.trim(),
        ...Array.from(element.querySelectorAll('[data-merge-reasons] li')).map((li) => li.textContent?.trim()),
      ];
      expect(shown).toEqual(row.detail);
    });
  }

  it('shows nothing on the card outside Approval', async () => {
    const element = await render(null);
    expect(element.querySelector('[data-auto-merge]')).toBeNull();
  });
});
