import { Component, DestroyRef, computed, inject, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { ConnectionService, DEFAULT_BASE_URL } from '../../core/connection.service';
import { EventsService } from '../../core/events.service';
import { TrelloBoard, TrelloConnectionStatus, TrelloList } from '../../core/models';

type Step = 1 | 2 | 3 | 4 | 5;

const STEP_TITLES: Record<Step, string> = {
  1: 'connect',
  2: 'board',
  3: 'intake list',
  4: 'imported list',
  5: 'interval',
};

export const POLL_INTERVAL_MS = 2000;
/** Ten minutes of 2-second polls. */
const MAX_POLLS = (10 * 60 * 1000) / POLL_INTERVAL_MS;
const MIN_INTERVAL = 15;
const MAX_INTERVAL = 86400;
const API_KEY_PATTERN = /^[A-Za-z0-9]{32}$/;

/**
 * Five-step wizard that adds a Trello watcher: connect the Trello account, then choose the board, the list new
 * cards arrive in, the list imported cards move to, and the poll interval. Watchers are never edited; to change
 * one, remove it and add it again.
 */
@Component({
  selector: 'dc-trello-watcher-wizard',
  template: `
    <div class="modal-backdrop" (click)="close()">
      <form
        class="modal panel"
        novalidate
        role="dialog"
        aria-modal="true"
        aria-labelledby="trello-wizard-title"
        (click)="$event.stopPropagation()"
        (submit)="$event.preventDefault(); step() === 5 ? finish() : next()"
      >
        <h2 id="trello-wizard-title" class="label">Add a Trello watcher · {{ stepTitle() }}</h2>
        <p class="muted small">Step {{ step() }} of 5</p>

        @switch (step()) {
          @case (1) {
            @if (status(); as s) {
              @if (s.connected && !waiting()) {
                <p>Connected to Trello as <strong class="accent">{{ s.username }}</strong></p>
                <div class="actions left">
                  <button type="button" class="btn ghost small" (click)="connect()" [disabled]="busy()">Connect a different account</button>
                </div>
              } @else {
                @if (waiting()) {
                  <p class="small" role="status">Finish signing in to Trello in your browser…</p>
                } @else {
                  @if (showKeyInput()) {
                    <ol class="small help">
                      <li>Create a Power-Up at <span class="mono break">https://trello.com/power-ups/admin</span>.</li>
                      <li>Open the Power-Up's <strong>API key</strong> page and copy the key.</li>
                      <li>Add <span class="mono break">{{ origin() }}</span> to the Power-Up's <strong>Allowed origins</strong>.</li>
                    </ol>
                    <label class="field">
                      <span class="label">API key</span>
                      <input
                        name="apiKey"
                        class="mono"
                        type="password"
                        autocomplete="off"
                        spellcheck="false"
                        maxlength="32"
                        placeholder="32 letters and digits"
                        [value]="apiKey()"
                        (input)="apiKey.set(inputValue($event))"
                      />
                    </label>
                  } @else {
                    <p class="muted small">
                      A Trello API key is saved.
                      <button type="button" class="btn ghost small" (click)="useDifferentKey.set(true)">Use a different API key</button>
                    </p>
                  }
                }
                <div class="actions left">
                  <button type="button" class="btn primary small" (click)="connect()" [disabled]="busy()">Connect to Trello</button>
                </div>
              }
              @if (s.error) {
                <p class="warn-text small">{{ s.error }}</p>
              }
            } @else {
              <p class="muted small">Checking the Trello connection…</p>
            }
          }
          @case (2) {
            <label class="field">
              <span class="label">Board</span>
              <select name="board" (change)="chooseBoard(selectValue($event))" [disabled]="busy()">
                <option value="" [selected]="!boardId()">(choose)</option>
                @for (b of boards(); track b.id) {
                  <option [value]="b.id" [selected]="b.id === boardId()">{{ b.name }}</option>
                }
              </select>
            </label>
          }
          @case (3) {
            <p class="small muted">Board <span class="accent">{{ boardName() }}</span></p>
            <label class="field">
              <span class="label">Intake list</span>
              <select name="intakeList" (change)="chooseIntake(selectValue($event))" [disabled]="busy()">
                <option value="" [selected]="!intakeListId()">(choose)</option>
                @for (l of lists(); track l.id) {
                  <option [value]="l.id" [selected]="l.id === intakeListId()">{{ l.name }}</option>
                }
              </select>
            </label>
            <p class="muted small">New cards in this list are imported as Work Items.</p>
          }
          @case (4) {
            <p class="small muted">Board <span class="accent">{{ boardName() }}</span> · intake {{ listName(intakeListId()) }}</p>
            <label class="field">
              <span class="label">Imported list</span>
              <select name="importedList" (change)="importedListId.set(selectValue($event))">
                <option value="" [selected]="!importedListId()">(choose)</option>
                @for (l of importedChoices(); track l.id) {
                  <option [value]="l.id" [selected]="l.id === importedListId()">{{ l.name }}</option>
                }
              </select>
            </label>
            <p class="muted small">Imported cards move to this list.</p>
          }
          @case (5) {
            <p class="small muted">
              <span class="accent">{{ boardName() }}</span> · {{ listName(intakeListId()) }} → {{ listName(importedListId()) }}
            </p>
            <div class="form-grid">
              <label class="field">
                <span class="label">Interval (seconds)</span>
                <input
                  name="interval"
                  type="number"
                  min="15"
                  max="86400"
                  [value]="interval()"
                  (input)="interval.set(numberValue($event))"
                />
              </label>
              <label class="field check wide">
                <input name="autoReady" type="checkbox" [checked]="autoReady()" (change)="autoReady.set(checkedValue($event))" />
                <span class="label">Mark imported Work Items Ready</span>
              </label>
            </div>
            @if (!intervalValid()) {
              <p class="warn-text small">The interval must be between 15 and 86400 seconds.</p>
            }
            <p class="warn-text small" role="note">
              When this is on, anyone who can add a card to the intake list can start agents with full access to this computer.
            </p>
            <p class="muted small" role="note" data-label-note>
              Each card needs a label named after a DevCraft Project; every matching label links that Project. A card with no
              matching label stays in the intake list and gets one comment from DevCraft.
            </p>
          }
        }

        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }

        <div class="actions">
          <button type="button" class="btn ghost" (click)="close()" [disabled]="busy()">Cancel</button>
          @if (step() > 1) {
            <button type="button" class="btn ghost" (click)="back()" [disabled]="busy()">Back</button>
          }
          @if (step() < 5) {
            <button type="submit" class="btn primary" [disabled]="busy() || !canNext()">Next</button>
          } @else {
            <button type="submit" class="btn primary" [disabled]="busy() || !intervalValid()">{{ busy() ? 'Adding…' : 'Finish' }}</button>
          }
        </div>
      </form>
    </div>
  `,
})
export class TrelloWatcherWizardComponent {
  private readonly api = inject(ApiService);
  private readonly connection = inject(ConnectionService);

  /** The wizard was dismissed without adding a watcher. */
  readonly closed = output<void>();
  /** A watcher was added. */
  readonly created = output<void>();

  protected readonly step = signal<Step>(1);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  // Step 1
  protected readonly status = signal<TrelloConnectionStatus | null>(null);
  protected readonly apiKey = signal('');
  protected readonly useDifferentKey = signal(false);
  protected readonly waiting = signal(false);
  protected readonly showKeyInput = computed(() => !this.status()?.hasApiKey || this.useDifferentKey());
  protected readonly origin = computed(() => this.connection.current()?.baseUrl ?? DEFAULT_BASE_URL);
  private pollTimer: ReturnType<typeof setInterval> | null = null;
  private polls = 0;
  /** The account connected when a sign-in started, so a re-connect waits for the new sign-in. */
  private previousUsername: string | null = null;

  // Steps 2 to 5
  protected readonly boards = signal<TrelloBoard[]>([]);
  protected readonly boardId = signal('');
  protected readonly lists = signal<TrelloList[]>([]);
  private listsBoardId = '';
  protected readonly intakeListId = signal('');
  protected readonly importedListId = signal('');
  protected readonly interval = signal(60);
  protected readonly autoReady = signal(false);

  protected readonly stepTitle = computed(() => STEP_TITLES[this.step()]);
  protected readonly boardName = computed(() => this.boards().find((b) => b.id === this.boardId())?.name ?? '');
  protected readonly importedChoices = computed(() => this.lists().filter((l) => l.id !== this.intakeListId()));
  protected readonly intervalValid = computed(() => {
    const value = this.interval();
    return Number.isInteger(value) && value >= MIN_INTERVAL && value <= MAX_INTERVAL;
  });
  protected readonly canNext = computed(() => {
    switch (this.step()) {
      case 1:
        return !!this.status()?.connected && !this.waiting();
      case 2:
        return !!this.boardId();
      case 3:
        return !!this.intakeListId();
      case 4:
        return !!this.importedListId() && this.importedListId() !== this.intakeListId();
      default:
        return false;
    }
  });

  constructor() {
    const destroyRef = inject(DestroyRef);
    destroyRef.onDestroy(() => this.stopPolling());
    // The service publishes "trello" when a sign-in completes, which is quicker than the next poll.
    inject(EventsService)
      .messages.pipe(
        filter((e) => e.kind === 'trello'),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(() => void this.refreshStatus(true));
    void this.refreshStatus(false);
  }

  protected async connect(): Promise<void> {
    let apiKey: string | null = null;
    if (this.showKeyInput()) {
      apiKey = this.apiKey().trim();
      if (!API_KEY_PATTERN.test(apiKey)) {
        this.error.set('The Trello API key is 32 letters and digits.');
        return;
      }
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const { authorizeUrl } = await this.api.connectTrello({ apiKey });
      this.apiKey.set('');
      this.useDifferentKey.set(false);
      this.previousUsername = this.status()?.connected ? (this.status()?.username ?? null) : null;
      window.open(authorizeUrl, '_blank');
      this.startPolling();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  private startPolling(): void {
    this.stopPolling();
    this.waiting.set(true);
    this.polls = 0;
    this.pollTimer = setInterval(() => {
      this.polls++;
      if (this.polls > MAX_POLLS) {
        this.stopPolling();
        this.error.set('Trello sign-in timed out. Connect again to retry.');
        return;
      }
      void this.refreshStatus(false);
    }, POLL_INTERVAL_MS);
  }

  private stopPolling(): void {
    if (this.pollTimer) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
    this.waiting.set(false);
  }

  /** Reads the connection. While waiting for a sign-in, a new connection (or a completion event) ends the wait. */
  private async refreshStatus(signInCompleted: boolean): Promise<void> {
    try {
      const status = await this.api.trelloConnection();
      this.status.set(status);
      if (this.waiting() && status.connected && (signInCompleted || !this.previousUsername || status.username !== this.previousUsername)) {
        this.stopPolling();
      }
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async next(): Promise<void> {
    if (!this.canNext()) return;
    this.error.set(null);
    switch (this.step()) {
      case 1:
        await this.loadBoards();
        break;
      case 2:
        await this.loadLists();
        break;
      case 3:
        if (this.importedListId() === this.intakeListId()) this.importedListId.set('');
        this.step.set(4);
        break;
      case 4:
        this.step.set(5);
        break;
    }
  }

  private async loadBoards(): Promise<void> {
    this.busy.set(true);
    try {
      this.boards.set(await this.api.trelloBoards());
      this.step.set(2);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  private async loadLists(): Promise<void> {
    if (this.listsBoardId === this.boardId()) {
      this.step.set(3);
      return;
    }
    this.busy.set(true);
    try {
      const lists = await this.api.trelloLists(this.boardId());
      this.lists.set(lists);
      this.listsBoardId = this.boardId();
      this.intakeListId.set('');
      this.importedListId.set('');
      this.step.set(3);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected back(): void {
    this.error.set(null);
    const step = this.step();
    if (step > 1) this.step.set((step - 1) as Step);
  }

  protected chooseBoard(id: string): void {
    this.boardId.set(id);
  }

  protected chooseIntake(id: string): void {
    this.intakeListId.set(id);
    if (this.importedListId() === id) this.importedListId.set('');
  }

  protected listName(id: string): string {
    return this.lists().find((l) => l.id === id)?.name ?? '';
  }

  protected async finish(): Promise<void> {
    if (!this.intervalValid()) {
      this.error.set('The interval must be between 15 and 86400 seconds.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.createTrelloWatcher({
        boardId: this.boardId(),
        intakeListId: this.intakeListId(),
        importedListId: this.importedListId(),
        intervalSeconds: this.interval(),
        autoReady: this.autoReady(),
      });
      this.created.emit();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected close(): void {
    if (this.busy()) return;
    this.stopPolling();
    this.closed.emit();
  }

  protected selectValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected numberValue(event: Event): number {
    const value = (event.target as HTMLInputElement).value;
    return value === '' ? NaN : Number(value);
  }

  protected checkedValue(event: Event): boolean {
    return (event.target as HTMLInputElement).checked;
  }
}
