import { AfterViewChecked, Component, OnDestroy, ElementRef, inject, input, output, signal, viewChild, viewChildren } from '@angular/core';
import { ActionMenuRegistry, ClosableMenu } from './action-menu-registry';
import { OverlayDirective } from './overlay.directive';

/** One entry of a three-dot menu. A disabled entry stays focusable and says why (WI-143 TASK-027). */
export interface ActionMenuItem {
  id: string;
  label: string;
  disabled?: boolean;
  reason?: string | null;
  danger?: boolean;
}

/** Space between the trigger and the list, and the least space kept between the list and the viewport edge. */
const GAP = 4;
const EDGE = 8;

/**
 * Accessible three-dot row menu (WAI-ARIA menu button): Enter, Space and ArrowDown open it on the first item; ArrowUp
 * on the last; arrows wrap, Home and End jump; Escape closes it and returns focus to the trigger; Tab closes it and
 * moves on from the trigger; an outside click closes it and leaves focus where the click put it.
 *
 * The list renders in the app-level overlay (WI-150), so clipped panels and stacking contexts cannot hide it. It is
 * placed from its measured size: below the trigger when it fits, otherwise above, clamped inside the viewport, and
 * capped with an inner scroll when it is taller than the room. An outside scroll, a resize, or a modal opening closes
 * it, and only one menu is open at a time.
 */
@Component({
  selector: 'dc-action-menu',
  imports: [OverlayDirective],
  template: `
    <span class="action-menu">
      <button
        #trigger
        type="button"
        class="icon-btn"
        aria-haspopup="menu"
        [attr.aria-expanded]="open()"
        [attr.aria-label]="label()"
        [title]="label()"
        (click)="toggle()"
        (keydown)="onTriggerKey($event)"
      >
        <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true" fill="currentColor">
          <circle cx="8" cy="3" r="1.5" /><circle cx="8" cy="8" r="1.5" /><circle cx="8" cy="13" r="1.5" />
        </svg>
      </button>
      @if (open()) {
        <ng-template dcOverlay>
          <div #list class="action-menu-list panel" role="menu" [attr.aria-label]="label()" style="visibility: hidden">
            <div class="action-menu-scroll">
              @for (item of items(); track item.id; let i = $index) {
                <button
                  #entry
                  type="button"
                  role="menuitem"
                  class="action-menu-item"
                  [class.danger]="item.danger"
                  [attr.aria-disabled]="item.disabled ? 'true' : null"
                  [attr.data-action]="item.id"
                  [title]="item.disabled ? (item.reason ?? '') : ''"
                  tabindex="-1"
                  (click)="pick(item)"
                  (keydown)="onItemKey($event, i)"
                >
                  {{ item.label }}
                  @if (item.disabled && item.reason) {
                    <span class="sr-only">({{ item.reason }})</span>
                  }
                </button>
              }
            </div>
          </div>
        </ng-template>
      }
    </span>
  `,
})
export class ActionMenuComponent implements AfterViewChecked, OnDestroy, ClosableMenu {
  readonly items = input.required<ActionMenuItem[]>();
  /** Accessible name naming the row, for example "Actions for Login API". */
  readonly label = input.required<string>();
  /** Prefer opening upwards (for a table's last row); ignored when there is more room below and it does not fit above. */
  readonly up = input(false);
  readonly picked = output<string>();

  protected readonly open = signal(false);
  private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly list = viewChild<ElementRef<HTMLElement>>('list');
  private readonly entries = viewChildren<ElementRef<HTMLButtonElement>>('entry');
  private readonly root = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly registry = inject(ActionMenuRegistry);
  /** The entry to focus once the list has rendered and been placed. */
  private pendingFocus: number | null = null;
  /** The list element that has been placed; a new list (a new open) is placed again. */
  private placed: HTMLElement | null = null;
  private observer: MutationObserver | null = null;

  ngAfterViewChecked(): void {
    const list = this.list()?.nativeElement;
    if (list && list !== this.placed) {
      this.placed = list;
      this.position(list);
    }
    if (this.pendingFocus !== null && this.entries().length) {
      const index = this.pendingFocus;
      this.pendingFocus = null;
      this.focus(index);
    }
  }

  ngOnDestroy(): void {
    if (this.open()) this.close(false);
  }

  /** Closes the menu without moving focus; used when another menu opens. */
  dismiss(): void {
    if (this.open()) this.close(false);
  }

  protected toggle(): void {
    if (this.open()) this.close();
    else this.show(0);
  }

  protected onTriggerKey(event: KeyboardEvent): void {
    if (event.key === 'Enter' || event.key === ' ' || event.key === 'ArrowDown') {
      event.preventDefault();
      this.show(0);
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      this.show(this.items().length - 1);
    }
  }

  protected onItemKey(event: KeyboardEvent, index: number): void {
    const count = this.items().length;
    const moves: Record<string, number> = { ArrowDown: (index + 1) % count, ArrowUp: (index - 1 + count) % count, Home: 0, End: count - 1 };
    if (event.key in moves) {
      event.preventDefault();
      this.focus(moves[event.key]);
    } else if (event.key === 'Escape' || event.key === 'Tab') {
      // Tab: focus goes back to the trigger before the browser moves it on, so it continues from the trigger's place.
      if (event.key === 'Escape') event.preventDefault();
      this.close();
    }
  }

  protected pick(item: ActionMenuItem): void {
    if (item.disabled) return;
    this.close();
    this.picked.emit(item.id);
  }

  private show(index: number): void {
    if (!this.items().length) return;
    this.registry.opened(this);
    this.open.set(true);
    this.pendingFocus = index;
    // Capture phase, so a control that stops propagation (for example AI Assistance) still closes the menu (R3).
    document.addEventListener('click', this.onDocumentClick, true);
    // Scroll events do not bubble, so capture them to see a table or panel scrolling inside the page.
    document.addEventListener('scroll', this.onScroll, true);
    window.addEventListener('resize', this.onResize);
    this.observer = new MutationObserver(this.onMutations);
    this.observer.observe(document.body, { childList: true, subtree: true });
  }

  private close(restoreFocus = true): void {
    this.open.set(false);
    this.placed = null;
    this.pendingFocus = null;
    document.removeEventListener('click', this.onDocumentClick, true);
    document.removeEventListener('scroll', this.onScroll, true);
    window.removeEventListener('resize', this.onResize);
    this.observer?.disconnect();
    this.observer = null;
    this.registry.closed(this);
    if (restoreFocus) this.trigger().nativeElement.focus();
  }

  /** Inside means the trigger's host or the portaled list. */
  private contains(node: EventTarget | null): boolean {
    if (!(node instanceof Node)) return false;
    return this.root.nativeElement.contains(node) || !!this.list()?.nativeElement.contains(node);
  }

  private readonly onDocumentClick = (event: MouseEvent): void => {
    if (this.open() && !this.contains(event.target)) this.close(false);
  };

  private readonly onScroll = (event: Event): void => {
    if (this.open() && !this.list()?.nativeElement.contains(event.target as Node)) this.close(false);
  };

  /** A fixed list would drift from its trigger; close it instead (focus stays where it is). */
  private readonly onResize = (): void => {
    if (this.open()) this.close(false);
  };

  /** A modal that appears outside this menu closes it, unless the menu's own trigger is inside that modal (R3). */
  private readonly onMutations = (records: MutationRecord[]): void => {
    if (!this.open()) return;
    const trigger = this.trigger().nativeElement;
    const list = this.list()?.nativeElement;
    for (const record of records) {
      for (const node of Array.from(record.addedNodes)) {
        if (!(node instanceof Element)) continue;
        const modal = node.matches('[aria-modal="true"]') ? node : node.querySelector('[aria-modal="true"]');
        if (!modal || list?.contains(modal)) continue;
        // The trigger is inside the modal that appeared, or inside the modal the new content was added to.
        const owner = node.closest('[aria-modal="true"]') ?? modal;
        if (modal.contains(trigger) || owner.contains(trigger)) continue;
        this.close(false);
        return;
      }
    }
  };

  /** Places the rendered list from its measured size, then shows it (R4, R5). */
  private position(list: HTMLElement): void {
    const t = this.trigger().nativeElement.getBoundingClientRect();
    const width = list.offsetWidth;
    const height = list.offsetHeight;
    const viewportWidth = window.innerWidth;
    const below = window.innerHeight - t.bottom - GAP - EDGE;
    const above = t.top - GAP - EDGE;
    const up = this.up() ? height <= above || above >= below : height > below && (height <= above || above > below);
    const room = Math.max(0, up ? above : below);
    const shown = Math.min(height, room);
    const left = Math.max(EDGE, Math.min(t.right - width, viewportWidth - width - EDGE));
    list.classList.toggle('up', up);
    list.style.left = `${left}px`;
    list.style.top = `${up ? t.top - GAP - shown : t.bottom + GAP}px`;
    list.style.maxHeight = `${room}px`;
    list.style.visibility = '';
  }

  private focus(index: number): void {
    this.entries()[index]?.nativeElement.focus({ preventScroll: true });
  }
}
