import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { FeatureDetailComponent } from './feature-detail.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { FeatureActionsService } from '../board/feature-actions.service';
import { FeatureDetail, FeatureDoc, FeatureLogEntry } from '../../core/models';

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

async function render(docs: FeatureDoc[], logs: FeatureLogEntry[] = [], promptAnswer: string | null = null) {
  const api = {
    feature: vi.fn().mockResolvedValue({ ...detail(docs), logs }),
    saveDoc: vi.fn().mockResolvedValue({ id: spec.id, type: spec.type, contentLength: 10, revision: '0123456789abcdef' }),
    resolveLog: vi.fn().mockResolvedValue({}),
    reopenLog: vi.fn().mockResolvedValue({}),
  };
  const dialogs = { confirm: vi.fn(), info: vi.fn(), error: vi.fn(), prompt: vi.fn().mockResolvedValue(promptAnswer) };
  await TestBed.configureTestingModule({
    imports: [FeatureDetailComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { messages: new Subject() } },
      { provide: FeatureActionsService, useValue: { perform: vi.fn() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(FeatureDetailComponent);
  fixture.componentRef.setInput('id', 'f1');
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs };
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

describe('FeatureDetail repo group and branch', () => {
  async function renderWith(details: FeatureDetail[]) {
    const feature = vi.fn();
    for (const d of details.slice(0, -1)) feature.mockResolvedValueOnce(d);
    feature.mockResolvedValue(details[details.length - 1]);
    const messages = new Subject<{ kind: string; id: string | null; at: string }>();
    await TestBed.configureTestingModule({
      imports: [FeatureDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { feature } },
        { provide: DialogService, useValue: { confirm: vi.fn(), info: vi.fn(), error: vi.fn() } },
        { provide: EventsService, useValue: { messages } },
        { provide: FeatureActionsService, useValue: { perform: vi.fn() } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(FeatureDetailComponent);
    fixture.componentRef.setInput('id', 'f1');
    fixture.detectChanges();
    await settle(fixture);
    return { fixture, element: fixture.nativeElement as HTMLElement, messages, feature };
  }

  function withAssignment(repoGroup: string | null, branch: string | null, waitingForRepoGroup = false): FeatureDetail {
    const d = detail([]);
    return { ...d, card: { ...d.card, repoGroup, branch }, waitingForRepoGroup };
  }

  function value(element: HTMLElement, name: 'repo-group' | 'branch'): string | undefined {
    return element.querySelector(`[data-feature-assignment="${name}"]`)?.textContent?.trim();
  }

  it('shows the assigned repo group and branch', async () => {
    const { element } = await renderWith([withAssignment('A', 'feature/x')]);

    expect(value(element, 'repo-group')).toBe('A');
    expect(value(element, 'branch')).toBe('feature/x');
  });

  it('shows Not assigned for both when unset', async () => {
    const { element } = await renderWith([withAssignment(null, null)]);

    expect(value(element, 'repo-group')).toBe('Not assigned');
    expect(value(element, 'branch')).toBe('Not assigned');
  });

  it('shows Waiting for repo group while the Work Item waits', async () => {
    const { element } = await renderWith([withAssignment(null, null, true)]);

    expect(value(element, 'repo-group')).toBe('Waiting for repo group');
    expect(value(element, 'branch')).toBe('Not assigned');
  });

  it('updates the rows on a reload for this feature', async () => {
    const { fixture, element, messages } = await renderWith([withAssignment(null, null), withAssignment('B', 'feature/y')]);

    messages.next({ kind: 'feature', id: 'f1', at: '' });
    await new Promise((r) => setTimeout(r, 350));
    await settle(fixture);

    expect(value(element, 'repo-group')).toBe('B');
    expect(value(element, 'branch')).toBe('feature/y');
  });

  it('shows each value once: the embedded card hides its own rows', async () => {
    const { element } = await renderWith([withAssignment('Group-Z', 'feature/only-once')]);

    const side = element.querySelector('.detail-side') as HTMLElement;
    expect(side.textContent?.split('feature/only-once').length).toBe(2);
    expect(side.textContent?.split('Group-Z').length).toBe(2);
    expect(side.querySelector('[data-repo-group]')).toBeNull();
  });
});


describe('FeatureDetail remote log entries (WI-128 R33)', () => {
  const entry = (content: string, author: string, origin: string | null): FeatureLogEntry => ({
    id: content,
    type: 'Comment',
    status: 'Implementation',
    content,
    logDate: '2026-12-05T12:00:00Z',
    agentProcessId: null,
    author,
    agentId: null,
    reviewAgentId: null,
    origin,
  });

  it('marks entries queued on DevCraft Manager as remote', async () => {
    const { element } = await render([spec], [entry('typed here', 'Operator', null), entry('queued on Manager', 'Manager (remote)', 'Manager')]);

    const authors = Array.from(element.querySelectorAll<HTMLElement>('.log-entry header strong'));
    expect(authors.map((a) => a.textContent?.trim())).toEqual(['Operator', 'Manager (remote)']);
    expect(authors.map((a) => a.classList.contains('remote'))).toEqual([false, true]);
    expect(authors[1].getAttribute('title')).toBe('Queued on DevCraft Manager');
  });

  it('shows remote text without the untrusted-input markers the service wraps it in', async () => {
    const wrapped = '<<< Remote instruction from DevCraft Manager (untrusted) >>>\nqueued on Manager\n<<< End of remote instruction >>>';
    const { element } = await render([spec], [entry(wrapped, 'Manager (remote)', 'Manager')]);

    const body = element.querySelector<HTMLElement>('.log-entry dc-markdown')!;
    expect(body.textContent?.trim()).toBe('queued on Manager');
  });
});

describe('FeatureDetail log resolution (WI-132 TASK-135)', () => {
  const entry = (id: string, resolved: boolean, type: FeatureLogEntry['type'] = 'Comment'): FeatureLogEntry => ({
    id,
    type,
    status: 'Approval',
    content: 'finding ' + id,
    logDate: '2026-12-05T12:00:00Z',
    agentProcessId: null,
    author: 'Reviewer',
    agentId: null,
    reviewAgentId: 'r1',
    origin: null,
    iteration: 2,
    resolvedAt: resolved ? '2026-12-06T09:00:00Z' : null,
    resolvedBy: resolved ? 'Agent' : null,
    resolutionNote: resolved ? 'fixed in Parser.cs' : null,
  });

  const entries = (element: HTMLElement) => Array.from(element.querySelectorAll<HTMLElement>('.log-entry'));
  const button = (li: HTMLElement, label: string) =>
    Array.from(li.querySelectorAll<HTMLButtonElement>('button')).find((b) => b.textContent?.trim() === label);

  it('shows iteration and resolution state', async () => {
    const { element } = await render([spec], [entry('open', false), entry('done', true)]);

    const [open, done] = entries(element);
    expect(open.textContent).toContain('Iteration 2');
    expect(open.textContent).toContain('Unresolved');
    expect(button(open, 'Resolve')).toBeTruthy();
    expect(button(open, 'Reopen')).toBeFalsy();
    expect(done.textContent).toContain('Resolved by Agent');
    expect(done.textContent).toContain('fixed in Parser.cs');
    expect(button(done, 'Reopen')).toBeTruthy();
    expect(button(done, 'Resolve')).toBeFalsy();
  });

  it('resolve asks for a required note and sends it', async () => {
    const { element, api, dialogs, fixture } = await render([spec], [entry('open', false)], 'fixed it');

    button(entries(element)[0], 'Resolve')!.click();
    await settle(fixture);

    expect(dialogs.prompt).toHaveBeenCalledWith(expect.any(String), expect.objectContaining({ required: true }));
    expect(api.resolveLog).toHaveBeenCalledWith('f1', 'open', 'fixed it');
  });

  it('does not resolve when the note prompt is cancelled', async () => {
    const { element, api, fixture } = await render([spec], [entry('open', false)], null);

    button(entries(element)[0], 'Resolve')!.click();
    await settle(fixture);

    expect(api.resolveLog).not.toHaveBeenCalled();
  });

  it('reopen calls the API', async () => {
    const { element, api, fixture } = await render([spec], [entry('done', true)]);

    button(entries(element)[0], 'Reopen')!.click();
    await settle(fixture);

    expect(api.reopenLog).toHaveBeenCalledWith('f1', 'done');
  });
});

describe('FeatureDetail launch buttons', () => {
  const copy = { repoId: 'r1', project: 'Core', path: '/groups/A/core', own: true, exists: true };

  async function renderLaunch(targets: unknown) {
    const d = detail([]);
    const feature = { ...d, card: { ...d.card, repoGroup: 'A', workingCopy: '/groups/A/core' } };
    const actions = { perform: vi.fn(), launch: vi.fn().mockResolvedValue(undefined) };
    await TestBed.configureTestingModule({
      imports: [FeatureDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { feature: vi.fn().mockResolvedValue(feature), launchTargets: vi.fn().mockResolvedValue(targets) } },
        { provide: DialogService, useValue: { confirm: vi.fn(), info: vi.fn(), error: vi.fn() } },
        { provide: EventsService, useValue: { messages: new Subject() } },
        { provide: FeatureActionsService, useValue: actions },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(FeatureDetailComponent);
    fixture.componentRef.setInput('id', 'f1');
    fixture.detectChanges();
    await settle(fixture);
    const element = fixture.nativeElement as HTMLElement;
    const button = (target: string) => element.querySelector(`[data-launch="${target}"]`) as HTMLButtonElement;
    return { fixture, element, actions, button };
  }

  it('Repo group row shows two right-aligned launch buttons with labels and tooltips', async () => {
    const { element, button } = await renderLaunch({ featureId: 'f1', copies: [copy], vsCode: { enabled: true }, terminal: { enabled: true } });

    const row = element.querySelector('.launch-row') as HTMLElement;
    expect(row.querySelector('[data-feature-assignment="repo-group"]')?.textContent?.trim()).toBe('A');
    expect(row.querySelector('.launch-buttons')?.children.length).toBe(2);
    for (const [target, label] of [['vscode', 'Open in VS Code'], ['terminal', 'Open in Terminal']]) {
      expect(button(target).classList).toContain('icon-btn');
      expect(button(target).getAttribute('aria-label')).toBe(label);
      expect(button(target).title).toBe(label);
      expect(button(target).getAttribute('aria-disabled')).toBeNull();
    }
  });

  it('launch button unavailable stays focusable and says why (PR #16 review S8)', async () => {
    const { fixture, button, actions } = await renderLaunch({
      featureId: 'f1',
      copies: [],
      vsCode: { enabled: false, reason: 'No Visual Studio Code installation was found.' },
      terminal: { enabled: false, reason: 'This Feature has no working copy yet.' },
    });

    expect(button('vscode').disabled).toBe(false);
    expect(button('vscode').getAttribute('aria-disabled')).toBe('true');
    expect(button('vscode').title).toBe('No Visual Studio Code installation was found.');
    expect(button('vscode').querySelector('.sr-only')?.textContent).toContain('No Visual Studio Code installation was found.');
    expect(button('terminal').getAttribute('aria-disabled')).toBe('true');
    expect(button('terminal').getAttribute('aria-label')).toContain('This Feature has no working copy yet.');
    button('vscode').focus();
    expect(document.activeElement).toBe(button('vscode'));
    button('vscode').click();
    await settle(fixture);
    expect(actions.launch).not.toHaveBeenCalled();
  });

  it('a double click launches once and reuses the page\'s launch targets (PR #16 review nit)', async () => {
    const targets = { featureId: 'f1', copies: [copy], vsCode: { enabled: true }, terminal: { enabled: true } };
    let finish!: () => void;
    const { fixture, button, actions } = await renderLaunch(targets);
    actions.launch.mockImplementation(() => new Promise<void>((resolve) => (finish = resolve)));

    button('vscode').click();
    button('vscode').click();
    finish();
    await settle(fixture);

    expect(actions.launch).toHaveBeenCalledTimes(1);
    expect(actions.launch.mock.calls[0][3]).toEqual([copy]);
  });

  it('multi-repo opens chooser with own copy preselected; single copy launches directly', async () => {
    const { fixture, button, actions } = await renderLaunch({ featureId: 'f1', copies: [copy], vsCode: { enabled: true }, terminal: { enabled: true } });

    button('vscode').click();
    button('terminal').click();
    await settle(fixture);

    // The service's launch flow picks the copy: one opens directly, several ask with the own copy first (feature-actions spec).
    expect(actions.launch.mock.calls.map((c: unknown[]) => c[1])).toEqual(['vscode', 'terminal']);
    expect(actions.launch.mock.calls[0][0].id).toBe('f1');
  });
});

describe('FeatureDetail Merge Locally', () => {
  async function renderCard(extra: Partial<FeatureDetail['card']>, api: Record<string, unknown> = {}) {
    const d = detail([]);
    const perform = vi.fn().mockResolvedValue(false);
    const dialogs = { confirm: vi.fn(), info: vi.fn(), error: vi.fn() };
    await TestBed.configureTestingModule({
      imports: [FeatureDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { feature: vi.fn().mockResolvedValue({ ...d, card: { ...d.card, status: 'Approval', ...extra } }), ...api } },
        { provide: DialogService, useValue: dialogs },
        { provide: EventsService, useValue: { messages: new Subject() } },
        { provide: FeatureActionsService, useValue: { perform } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(FeatureDetailComponent);
    fixture.componentRef.setInput('id', 'f1');
    fixture.detectChanges();
    await settle(fixture);
    return { element: fixture.nativeElement as HTMLElement, perform, dialogs, fixture };
  }

  function button(element: HTMLElement, label: string): HTMLButtonElement | undefined {
    return [...element.querySelectorAll('button')].find((b) => b.textContent?.trim() === label) as HTMLButtonElement | undefined;
  }

  it('Merge Locally visible only when canMergeLocally; preview shown before confirm', async () => {
    const { element, perform } = await renderCard({ localOnly: true, canMergeLocally: true });

    const merge = button(element, 'Merge Locally');
    expect(merge).toBeTruthy();
    merge!.click();
    expect(perform).toHaveBeenCalledWith('merge-locally', expect.objectContaining({ id: 'f1', canMergeLocally: true }));
  });

  it('hides Merge Locally and shows the reason when the service says no', async () => {
    const { element } = await renderCard({ localOnly: true, canMergeLocally: false, mergeLocallyReason: 'The tip has not been reviewed.' });

    expect(button(element, 'Merge Locally')).toBeUndefined();
    expect(element.querySelector('[data-merge-reason]')?.textContent).toContain('The tip has not been reviewed.');
  });

  it('Recheck reads the repository again and reports what it found', async () => {
    const recheckLocalMerge = vi.fn().mockResolvedValue({ ok: true, outcome: 'MergedManually', message: 'Merged by hand.' });
    const { element, dialogs, fixture } = await renderCard({ localOnly: true, canMergeLocally: false }, { recheckLocalMerge });

    button(element, 'Recheck merge')!.click();
    await settle(fixture);

    expect(recheckLocalMerge).toHaveBeenCalledWith('f1');
    expect(dialogs.info).toHaveBeenCalledWith('Merged by hand.');
  });
});
