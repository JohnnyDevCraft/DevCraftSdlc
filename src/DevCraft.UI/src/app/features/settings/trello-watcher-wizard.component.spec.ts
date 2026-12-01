import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { TrelloWatcherWizardComponent } from './trello-watcher-wizard.component';
import { ApiError, ApiService } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { EventsService, ServiceEvent } from '../../core/events.service';
import { TrelloConnectionStatus } from '../../core/models';

const KEY = 'abcdef0123456789ABCDEF0123456789';
const connected: TrelloConnectionStatus = { hasApiKey: true, connected: true, username: 'john', error: null };
const noKey: TrelloConnectionStatus = { hasApiKey: false, connected: false, username: null, error: null };
const keyOnly: TrelloConnectionStatus = { hasApiKey: true, connected: false, username: null, error: null };

const lists = [
  { id: 'l1', name: 'Inbox' },
  { id: 'l2', name: 'To DevCraft' },
  { id: 'l3', name: 'In DevCraft' },
];

async function render(status: TrelloConnectionStatus) {
  const events = new Subject<ServiceEvent>();
  const api = {
    trelloConnection: vi.fn().mockResolvedValue(status),
    connectTrello: vi.fn().mockResolvedValue({ authorizeUrl: 'https://trello.com/1/authorize?key=x' }),
    trelloBoards: vi.fn().mockResolvedValue([
      { id: 'b1', name: 'Board One' },
      { id: 'b2', name: 'Board Two' },
    ]),
    trelloLists: vi.fn().mockResolvedValue(lists),
    createTrelloWatcher: vi.fn().mockResolvedValue({ id: 'w1' }),
  };
  await TestBed.configureTestingModule({
    imports: [TrelloWatcherWizardComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: ConnectionService, useValue: { current: signal({ baseUrl: 'http://127.0.0.1:5599', token: '' }) } },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(TrelloWatcherWizardComponent);
  const created = vi.fn();
  const closed = vi.fn();
  fixture.componentInstance.created.subscribe(created);
  fixture.componentInstance.closed.subscribe(closed);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, created, closed, events };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function setValue(element: HTMLElement, selector: string, value: string) {
  const control = element.querySelector(selector) as HTMLInputElement | HTMLSelectElement;
  expect(control, selector).toBeTruthy();
  control.value = value;
  control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? 'change' : 'input'));
}

function button(element: HTMLElement, label: string): HTMLButtonElement {
  const found = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === label);
  expect(found, `button ${label}`).toBeTruthy();
  return found as HTMLButtonElement;
}

function optionValues(element: HTMLElement, selector: string): string[] {
  const select = element.querySelector(selector) as HTMLSelectElement;
  expect(select, selector).toBeTruthy();
  return Array.from(select.options)
    .map((o) => o.value)
    .filter(Boolean);
}

async function walkToInterval(fixture: Awaited<ReturnType<typeof render>>['fixture'], element: HTMLElement) {
  button(element, 'Next').click();
  await settle(fixture);
  setValue(element, 'select[name="board"]', 'b1');
  await settle(fixture);
  button(element, 'Next').click();
  await settle(fixture);
  setValue(element, 'select[name="intakeList"]', 'l2');
  await settle(fixture);
  button(element, 'Next').click();
  await settle(fixture);
  setValue(element, 'select[name="importedList"]', 'l3');
  await settle(fixture);
  button(element, 'Next').click();
  await settle(fixture);
}

describe('TrelloWatcherWizard', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('shows the connected account and enables Next', async () => {
    const { fixture, element, api } = await render(connected);

    expect(element.textContent).toContain('Connected to Trello as john');
    expect(element.querySelector('input[name="apiKey"]')).toBeNull();
    expect(button(element, 'Connect a different account')).toBeTruthy();
    const next = button(element, 'Next');
    expect(next.disabled).toBe(false);

    next.click();
    await settle(fixture);
    expect(api.trelloBoards).toHaveBeenCalled();
    expect(optionValues(element, 'select[name="board"]')).toEqual(['b1', 'b2']);
  });

  it('asks for an API key, opens Trello and polls until connected', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const { fixture, element, api } = await render(noKey);

    expect(element.querySelector('input[name="apiKey"]')).toBeTruthy();
    expect(element.textContent).toContain('https://trello.com/power-ups/admin');
    expect(element.textContent).toContain('http://127.0.0.1:5599');
    expect(button(element, 'Next').disabled).toBe(true);

    setValue(element, 'input[name="apiKey"]', 'too-short');
    await settle(fixture);
    button(element, 'Connect to Trello').click();
    await settle(fixture);
    expect(api.connectTrello).not.toHaveBeenCalled();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('32');

    setValue(element, 'input[name="apiKey"]', KEY);
    await settle(fixture);
    button(element, 'Connect to Trello').click();
    await settle(fixture);

    expect(api.connectTrello).toHaveBeenCalledWith({ apiKey: KEY });
    expect(open).toHaveBeenCalledWith('https://trello.com/1/authorize?key=x', '_blank');
    expect(element.textContent).toContain('Finish signing in to Trello in your browser');
    const keyInput = element.querySelector('input[name="apiKey"]') as HTMLInputElement | null;
    expect(keyInput?.value ?? '').toBe('');
    expect(button(element, 'Next').disabled).toBe(true);

    api.trelloConnection.mockResolvedValue(connected);
    vi.advanceTimersByTime(2000);
    await settle(fixture);

    expect(element.textContent).toContain('Connected to Trello as john');
    expect(button(element, 'Next').disabled).toBe(false);
    const calls = api.trelloConnection.mock.calls.length;
    vi.advanceTimersByTime(6000);
    await settle(fixture);
    expect(api.trelloConnection.mock.calls.length).toBe(calls);
  });

  it('reuses a saved API key unless asked for a different one', async () => {
    vi.spyOn(window, 'open').mockReturnValue(null);
    const { fixture, element, api } = await render(keyOnly);

    expect(element.querySelector('input[name="apiKey"]')).toBeNull();
    expect(button(element, 'Use a different API key')).toBeTruthy();
    button(element, 'Connect to Trello').click();
    await settle(fixture);
    expect(api.connectTrello).toHaveBeenCalledWith({ apiKey: null });
  });

  it('shows the status error', async () => {
    const { element } = await render({ ...keyOnly, error: 'The saved token was revoked.' });
    expect(element.textContent).toContain('The saved token was revoked.');
  });

  it('walks board, intake list, imported list and interval, then posts the watcher', async () => {
    const { fixture, element, api, created } = await render(connected);

    button(element, 'Next').click();
    await settle(fixture);
    expect(button(element, 'Next').disabled).toBe(true);
    setValue(element, 'select[name="board"]', 'b1');
    await settle(fixture);
    button(element, 'Next').click();
    await settle(fixture);

    expect(api.trelloLists).toHaveBeenCalledWith('b1');
    expect(optionValues(element, 'select[name="intakeList"]')).toEqual(['l1', 'l2', 'l3']);
    setValue(element, 'select[name="intakeList"]', 'l2');
    await settle(fixture);
    button(element, 'Next').click();
    await settle(fixture);

    expect(optionValues(element, 'select[name="importedList"]')).toEqual(['l1', 'l3']);
    setValue(element, 'select[name="importedList"]', 'l3');
    await settle(fixture);
    button(element, 'Next').click();
    await settle(fixture);

    const interval = element.querySelector('input[name="interval"]') as HTMLInputElement;
    expect(interval.value).toBe('60');
    const autoReady = element.querySelector('input[name="autoReady"]') as HTMLInputElement;
    expect(autoReady.checked).toBe(false);
    expect(element.textContent).toContain('full access to this computer');

    setValue(element, 'input[name="interval"]', '10');
    await settle(fixture);
    expect(button(element, 'Finish').disabled).toBe(true);
    button(element, 'Finish').click();
    await settle(fixture);
    expect(api.createTrelloWatcher).not.toHaveBeenCalled();

    setValue(element, 'input[name="interval"]', '120');
    autoReady.click();
    await settle(fixture);
    button(element, 'Finish').click();
    await settle(fixture);

    expect(api.createTrelloWatcher).toHaveBeenCalledWith({
      boardId: 'b1',
      intakeListId: 'l2',
      importedListId: 'l3',
      intervalSeconds: 120,
      autoReady: true,
    });
    expect(created).toHaveBeenCalled();
  });

  it('goes back a step', async () => {
    const { fixture, element } = await render(connected);
    await walkToInterval(fixture, element);
    button(element, 'Back').click();
    await settle(fixture);
    expect((element.querySelector('select[name="importedList"]') as HTMLSelectElement).value).toBe('l3');
  });

  it('shows a 400 error and stays open', async () => {
    const { fixture, element, api, created, closed } = await render(connected);
    api.createTrelloWatcher.mockRejectedValue(new ApiError(400, "A watcher already watches the list 'To DevCraft'.", null));
    await walkToInterval(fixture, element);

    button(element, 'Finish').click();
    await settle(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('already watches');
    expect(element.querySelector('input[name="interval"]')).toBeTruthy();
    expect(created).not.toHaveBeenCalled();
    expect(closed).not.toHaveBeenCalled();
  });
});
