import { AfterViewChecked, Component, ElementRef, HostListener, inject, input, output, signal, viewChild, viewChildren } from '@angular/core';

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
 * wrap, Home and End jump; Escape and an outside click close it and return focus to the trigger.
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
        <div class="action-menu-list panel" role="menu" [attr.aria-label]="label()" [class.up]="up()">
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
export class ActionMenuComponent implements AfterViewChecked {
  readonly items = input.required<ActionMenuItem[]>();
  /** Accessible name naming the row, for example "Actions for Login API". */
  readonly label = input.required<string>();
  /** Open upwards, so the last table row is not clipped. */
  readonly up = input(false);
  readonly picked = output<string>();

  protected readonly open = signal(false);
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
    if (this.open() && !this.root.nativeElement.contains(event.target as Node)) this.close();
  }

  private show(index: number): void {
    if (!this.items().length) return;
    this.open.set(true);
    this.pendingFocus = index;
  }

  private focus(index: number): void {
    this.entries()[index]?.nativeElement.focus();
  }

  private close(): void {
    this.open.set(false);
    this.host().nativeElement.focus();
  }
}
