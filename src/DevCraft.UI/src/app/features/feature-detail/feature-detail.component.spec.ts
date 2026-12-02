import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { FeatureDetailComponent } from './feature-detail.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { FeatureActionsService } from '../board/feature-actions.service';
import { FeatureDetail, FeatureDoc } from '../../core/models';

function detail(docs: FeatureDoc[]): FeatureDetail {
  return {
    card: {
      id: 'f1',
      name: 'Device checklist',
      status: 'Discovery',
      branch: null,
      isActive: false,
      runRequested: false,
      pullRequestUrl: null,
      statusChangedAt: '2026-11-30T10:00:00Z',
      startDate: '2026-11-30T10:00:00Z',
      completeDate: null,
      project: { id: 'p1', name: 'Core' },
      workItem: { id: 'w1', number: 7, name: 'Checklist', automationLevel: 'None', titleId: 'WI-7', externalUrl: null },
      workingCopy: null,
      waitingForOperator: false,
      waitingForCopy: false,
      noAgent: false,
      waitingForSlot: false,
      repoGroup: null,
    },
    description: '',
    docs,
    logs: [],
    runs: [],
  };
}

const spec: FeatureDoc = { id: 'd1', type: 'Spec', fileName: null, contents: '# The spec' };
const attachmentA: FeatureDoc = { id: 'a1', type: 'Attachment', fileName: 'notes/device-checklist.md', contents: '# Device checklist' };
const attachmentB: FeatureDoc = { id: 'a2', type: 'Attachment', fileName: 'research/vendors.md', contents: '# Vendors' };

async function render(docs: FeatureDoc[]) {
  const api = {
    feature: vi.fn().mockResolvedValue(detail(docs)),
    saveDoc: vi.fn().mockResolvedValue(spec),
  };
  await TestBed.configureTestingModule({
    imports: [FeatureDetailComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: { confirm: vi.fn(), info: vi.fn(), error: vi.fn() } },
      { provide: EventsService, useValue: { messages: new Subject() } },
      { provide: FeatureActionsService, useValue: { perform: vi.fn() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(FeatureDetailComponent);
  fixture.componentRef.setInput('id', 'f1');
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function tabs(element: HTMLElement): HTMLButtonElement[] {
  return Array.from(element.querySelectorAll<HTMLButtonElement>('[role="tab"]'));
}

function tab(element: HTMLElement, label: string): HTMLButtonElement {
  const found = tabs(element).find((t) => t.textContent?.trim() === label);
  if (!found) throw new Error(`tab ${label} not rendered`);
  return found;
}

function hasEdit(element: HTMLElement): boolean {
  return Array.from(element.querySelectorAll('button')).some((b) => b.textContent?.trim() === 'Edit');
}

describe('FeatureDetail', () => {
  it('shows attachments as read-only tabs labelled by file name after the document types', async () => {
    const { fixture, element } = await render([spec, attachmentA, attachmentB]);

    const labels = tabs(element).map((t) => t.textContent?.trim());
    expect(labels).not.toContain('Attachment');
    expect(labels.slice(-2)).toEqual(['notes/device-checklist.md', 'research/vendors.md']);
    expect(labels.indexOf('Results')).toBeLessThan(labels.indexOf('notes/device-checklist.md'));

    tab(element, 'research/vendors.md').click();
    await settle(fixture);
    const shown = element.querySelector('.markdown')?.textContent ?? '';
    expect(shown).toContain('Vendors');
    expect(shown).not.toContain('Device checklist');
    expect(tab(element, 'research/vendors.md').getAttribute('aria-selected')).toBe('true');
    expect(tab(element, 'notes/device-checklist.md').getAttribute('aria-selected')).toBe('false');
    expect(hasEdit(element)).toBe(false);
    expect(element.textContent).toContain('Read-only');

    tab(element, 'notes/device-checklist.md').click();
    await settle(fixture);
    expect(element.querySelector('.markdown')?.textContent).toContain('Device checklist');
    expect(hasEdit(element)).toBe(false);
  });

  it('keeps normal documents editable', async () => {
    const { fixture, element, api } = await render([spec, attachmentA]);

    expect(tab(element, 'Spec').getAttribute('aria-selected')).toBe('true');
    expect(element.textContent).toContain('The spec');
    expect(hasEdit(element)).toBe(true);

    tab(element, 'notes/device-checklist.md').click();
    await settle(fixture);
    tab(element, 'Spec').click();
    await settle(fixture);
    expect(hasEdit(element)).toBe(true);

    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Edit')!
      .click();
    await settle(fixture);
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Save')!
      .click();
    await settle(fixture);
    expect(api.saveDoc).toHaveBeenCalledWith('f1', 'Spec', '# The spec');
  });

  it('shows no attachment tabs when there are none', async () => {
    const { element } = await render([spec]);
    const labels = tabs(element).map((t) => t.textContent?.trim());
    expect(labels.length).toBe(9);
    expect(labels).not.toContain('Attachment');
  });

  it('selects the first attachment when a feature has only attachments', async () => {
    const { element } = await render([attachmentB]);
    expect(tab(element, 'research/vendors.md').getAttribute('aria-selected')).toBe('true');
    expect(hasEdit(element)).toBe(false);
  });

  it('shows the AI Assistance button in the header', async () => {
    const { element } = await render([spec]);
    expect(element.querySelector('.page-head [data-ai-assist]')).toBeTruthy();
  });
});
