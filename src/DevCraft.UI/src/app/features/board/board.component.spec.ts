import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { BoardComponent } from './board.component';
import { ApiService } from '../../core/api.service';
import { EventsService } from '../../core/events.service';
import { BoardResponse, FeatureCard, FeatureStatus } from '../../core/models';

function card(id: string, status: FeatureStatus, extra: Partial<FeatureCard> = {}): FeatureCard {
  return {
    id,
    name: `Feature ${id}`,
    status,
    branch: `feature/${id}`,
    isActive: false,
    runRequested: false,
    pullRequestUrl: null,
    statusChangedAt: '2026-11-30T10:00:00Z',
    startDate: '2026-11-30T10:00:00Z',
    completeDate: null,
    project: { id: 'p1', name: 'Core' },
    workItem: { id: 'w1', number: 7, name: 'Login page', automationLevel: 'Gated', titleId: 'WI-7', externalUrl: null },
    workingCopy: null,
    waitingForOperator: false,
    waitingForCopy: false,
    noAgent: false,
    waitingForSlot: false,
    repoGroup: null,
    ...extra,
  };
}

const lifecycle: FeatureStatus[] = [
  'Discovery',
  'Clarification',
  'Research',
  'Planning',
  'Analysis',
  'Implementation',
  'Approval',
  'Blocked',
];

function boardWith(cards: FeatureCard[]): BoardResponse {
  // The service may send columns in any order; the board must show lifecycle order.
  const shuffled: FeatureStatus[] = ['Blocked', 'Approval', 'Discovery', 'Implementation', 'Research', 'Analysis', 'Planning', 'Clarification'];
  return {
    columns: shuffled.map((status) => ({ status, cards: cards.filter((c) => c.status === status) })),
    report: null,
  };
}

async function render(cards: FeatureCard[]) {
  const api = { board: vi.fn().mockResolvedValue(boardWith(cards)) };
  const events = { messages: new Subject<unknown>() };
  await TestBed.configureTestingModule({
    imports: [BoardComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: events }],
  }).compileComponents();
  const fixture = TestBed.createComponent(BoardComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return { fixture, element: fixture.nativeElement as HTMLElement, api };
}

function cardElement(element: HTMLElement, id: string): HTMLElement {
  const found = element.querySelector<HTMLElement>(`[data-card-id="${id}"]`);
  if (!found) {
    throw new Error(`card ${id} not rendered`);
  }
  return found;
}

function buttonLabels(card: HTMLElement): string[] {
  return Array.from(card.querySelectorAll('button')).map((b) => (b.textContent ?? '').trim());
}

describe('BoardComponent', () => {
  it('groups features by status', async () => {
    const { element } = await render([card('a', 'Discovery'), card('b', 'Implementation'), card('c', 'Implementation'), card('d', 'Blocked')]);

    const columns = Array.from(element.querySelectorAll<HTMLElement>('[data-column]'));
    expect(columns.map((c) => c.dataset['column'])).toEqual(lifecycle);

    const idsIn = (status: string) =>
      Array.from(element.querySelectorAll<HTMLElement>(`[data-column="${status}"] [data-card-id]`)).map((c) => c.dataset['cardId']);
    expect(idsIn('Discovery')).toEqual(['a']);
    expect(idsIn('Implementation')).toEqual(['b', 'c']);
    expect(idsIn('Blocked')).toEqual(['d']);
    expect(idsIn('Approval')).toEqual([]);
    expect(cardElement(element, 'b').textContent).toContain('WI-7');
    expect(cardElement(element, 'b').textContent).toContain('Login page');
  });

  it('shows Unblock only in Blocked', async () => {
    const { element } = await render([card('blocked', 'Blocked'), card('impl', 'Implementation'), card('appr', 'Approval')]);

    expect(buttonLabels(cardElement(element, 'blocked'))).toContain('Unblock');
    expect(buttonLabels(cardElement(element, 'impl'))).not.toContain('Unblock');
    expect(buttonLabels(cardElement(element, 'appr'))).not.toContain('Unblock');
  });

  it('shows Run only when waiting for operator', async () => {
    const { element } = await render([
      card('waiting', 'Research', { waitingForOperator: true }),
      card('idle', 'Research', { waitingForOperator: false }),
      card('running', 'Planning', { isActive: true }),
    ]);

    expect(buttonLabels(cardElement(element, 'waiting'))).toContain('Run');
    expect(buttonLabels(cardElement(element, 'idle'))).not.toContain('Run');
    expect(buttonLabels(cardElement(element, 'running'))).not.toContain('Run');
    expect(cardElement(element, 'waiting').textContent?.toLowerCase()).toContain('waiting for operator');
  });

  it('does not put AI Assistance on board cards', async () => {
    const { element } = await render([card('a', 'Discovery'), card('b', 'Implementation')]);
    expect(element.querySelector('[data-card-id]')).toBeTruthy();
    expect(element.querySelector('[data-ai-assist]')).toBeNull();
  });

  it('Refresh reloads the board and shows a moved card in its new column', async () => {
    const { fixture, element, api } = await render([card('a', 'Research')]);
    api.board.mockResolvedValue(boardWith([card('a', 'Implementation')]));

    (element.querySelector('[data-refresh]') as HTMLButtonElement).click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(api.board).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[data-column="Implementation"] [data-card-id="a"]')).toBeTruthy();
    expect(element.querySelector('[data-column="Research"] [data-card-id="a"]')).toBeNull();
    expect(element.querySelector('[data-refresh]')?.textContent?.trim()).toBe('Refresh');
  });
});
