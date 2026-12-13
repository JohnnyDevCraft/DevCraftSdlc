import { AfterViewChecked, Component, ElementRef, input, signal, viewChild } from '@angular/core';
import { AssistTargetType } from '../core/models';
import { AiAssistModalComponent } from './ai-assist-modal.component';
import { OverlayDirective } from './overlay.directive';

/**
 * The AI Assistance quick action (R11.1): a sparkle icon button that opens the assist wizard for its target.
 *
 * The modal renders in the app-level overlay (WI-150 R11), so a clipped panel or table row cannot cut it off. As it no
 * longer follows the button in DOM order, opening it moves focus to the dialog's first enabled control and closing it
 * returns focus to the button (WI-150 Analysis AN-1).
 */
@Component({
  selector: 'dc-ai-assist-button',
  imports: [AiAssistModalComponent, OverlayDirective],
  template: `
    <button #button type="button" class="icon-btn" data-ai-assist title="AI Assistance" aria-label="AI Assistance" (click)="$event.stopPropagation(); show()">
      <svg viewBox="0 0 24 24" width="16" height="16" aria-hidden="true" fill="currentColor">
        <path d="M12 2l1.9 5.6L19.5 9.5l-5.6 1.9L12 17l-1.9-5.6L4.5 9.5l5.6-1.9L12 2zm7 11l.9 2.6 2.6.9-2.6.9L19 20l-.9-2.6-2.6-.9 2.6-.9L19 13zM5 15l.7 1.8 1.8.7-1.8.7L5 20l-.7-1.8-1.8-.7 1.8-.7L5 15z" />
      </svg>
    </button>
    @if (open()) {
      <ng-template dcOverlay>
        <dc-ai-assist-modal [targetType]="targetType()" [targetId]="targetId()" [label]="label()" (closed)="hide()" />
      </ng-template>
    }
  `,
  styles: [':host { display: inline-flex; }'],
})
export class AiAssistButtonComponent implements AfterViewChecked {
  readonly targetType = input.required<AssistTargetType>();
  readonly targetId = input<string | null>(null);
  readonly label = input<string>('');
  protected readonly open = signal(false);
  private readonly button = viewChild.required<ElementRef<HTMLButtonElement>>('button');
  private readonly modal = viewChild(AiAssistModalComponent, { read: ElementRef });
  /** Set when the modal opened and has not received focus yet. */
  private focusPending = false;

  ngAfterViewChecked(): void {
    const modal = this.modal()?.nativeElement as HTMLElement | undefined;
    if (!this.focusPending || !modal) return;
    this.focusPending = false;
    const controls = modal.querySelectorAll<HTMLElement>('[role="dialog"] :is(button, select, textarea, input, [tabindex]:not([tabindex="-1"]))');
    Array.from(controls).find((c) => !(c as HTMLButtonElement).disabled)?.focus({ preventScroll: true });
  }

  protected show(): void {
    this.open.set(true);
    this.focusPending = true;
  }

  protected hide(): void {
    this.open.set(false);
    this.focusPending = false;
    const button = this.button().nativeElement;
    if (button.isConnected) button.focus({ preventScroll: true });
  }
}
