import { AfterViewChecked, Component, OnDestroy, ElementRef, HostListener, inject, input, output, signal, viewChild, viewChildren } from '@angular/core';

/** One entry of a three-dot menu. A disabled entry stays focusable and says why (WI-143 TASK-027). */
export interface ActionMenuItem {
  id: string;
  label: string;
  disabled?: boolean;
  reason?: string | null;
  danger?: boolean;
}

/**
 * Accessible three-dot row menu (WAI-ARIA menu button): Enter, Space and ArrowDown open it on the first item; arrows
 * wrap, Home and End jump; Escape closes it and returns focus to the trigger; an outside click closes it and leaves focus
 * where the click put it. The list is fixed to the trigger's place on screen, so a scrolling table never clips it, and it
 * opens upwards when there is no room below; scrolling or resizing closes it (PR #16 review S7).
 */
@Component({
  selector: 'dc-action-menu',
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
        <div
          class="action-menu-list panel"
          role="menu"
          [attr.aria-label]="label()"
          [class.up]="placement().up"
          [style.position]="'fixed'"
          [style.right.px]="placement().right"
          [style.top.px]="placement().top"
          [style.bottom.px]="placement().bottom"
        >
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
      }
    </span>
  `,
})
export class ActionMenuComponent implements AfterViewChecked, OnDestroy {
  readonly items = input.required<ActionMenuItem[]>();
  /** Accessible name naming the row, for example "Actions for Login API". */
  readonly label = input.required<string>();
  /** Always open upwards; otherwise it opens upwards only when there is no room below. */
  readonly up = input(false);
  readonly picked = output<string>();

  protected readonly open = signal(false);
  /** Where the list sits on screen, from the trigger's position when it opened. */
  protected readonly placement = signal<{ up: boolean; right: number; top: number | null; bottom: number | null }>({
    up: false,
    right: 0,
    top: null,
    bottom: null,
  });
  private readonly host = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly entries = viewChildren<ElementRef<HTMLButtonElement>>('entry');
  private readonly root = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The entry to focus once the list has rendered. */
  private pendingFocus: number | null = null;

  ngAfterViewChecked(): void {
    if (this.pendingFocus !== null && this.entries().length) {
      const index = this.pendingFocus;
      this.pendingFocus = null;
      this.focus(index);
    }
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
      if (event.key === 'Escape') event.preventDefault();
      this.close();
    }
  }

  protected pick(item: ActionMenuItem): void {
    if (item.disabled) return;
    this.close();
    this.picked.emit(item.id);
  }

  @HostListener('document:click', ['$event'])
  protected onDocumentClick(event: MouseEvent): void {
    if (this.open() && !this.root.nativeElement.contains(event.target as Node)) this.close(false);
  }

  /** A fixed list would drift from its row; close it instead (focus stays where it is). */
  @HostListener('window:resize')
  protected onViewportChange(): void {
    if (this.open()) this.close(false);
  }

  /** Any scroll, including a table or panel scrolling inside the page: scroll events do not bubble, so capture them. */
  private readonly onScroll = (event: Event): void => {
    const list = this.root.nativeElement.querySelector('[role="menu"]');
    if (this.open() && !(list && list.contains(event.target as Node))) this.close(false);
  };

  ngOnDestroy(): void {
    document.removeEventListener('scroll', this.onScroll, true);
  }
  private show(index: number): void {
    if (!this.items().length) return;
    this.placement.set(this.place());
    this.open.set(true);
    document.addEventListener('scroll', this.onScroll, true);
    this.pendingFocus = index;
  }

  private place(): { up: boolean; right: number; top: number | null; bottom: number | null } {
    const rect = this.host().nativeElement.getBoundingClientRect();
    const height = this.items().length * 32 + 12;
    const below = window.innerHeight - rect.bottom;
    const up = this.up() || (below < height && rect.top > below);
    const right = Math.max(0, window.innerWidth - rect.right);
    return up ? { up, right, top: null, bottom: window.innerHeight - rect.top + 4 } : { up, right, top: rect.bottom + 4, bottom: null };
  }

  private focus(index: number): void {
    this.entries()[index]?.nativeElement.focus();
  }

  private close(restoreFocus = true): void {
    this.open.set(false);
    document.removeEventListener('scroll', this.onScroll, true);
    if (restoreFocus) this.host().nativeElement.focus();
  }
}
