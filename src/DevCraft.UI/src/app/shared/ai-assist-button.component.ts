import { Component, input, signal } from '@angular/core';
import { AssistTargetType } from '../core/models';
import { AiAssistModalComponent } from './ai-assist-modal.component';

/** The AI Assistance quick action (R11.1): a sparkle icon button that opens the assist wizard for its target. */
@Component({
  selector: 'dc-ai-assist-button',
  imports: [AiAssistModalComponent],
  template: `
    <button type="button" class="icon-btn" data-ai-assist title="AI Assistance" aria-label="AI Assistance" (click)="$event.stopPropagation(); open.set(true)">
      <svg viewBox="0 0 24 24" width="16" height="16" aria-hidden="true" fill="currentColor">
        <path d="M12 2l1.9 5.6L19.5 9.5l-5.6 1.9L12 17l-1.9-5.6L4.5 9.5l5.6-1.9L12 2zm7 11l.9 2.6 2.6.9-2.6.9L19 20l-.9-2.6-2.6-.9 2.6-.9L19 13zM5 15l.7 1.8 1.8.7-1.8.7L5 20l-.7-1.8-1.8-.7 1.8-.7L5 15z" />
      </svg>
    </button>
    @if (open()) {
      <dc-ai-assist-modal [targetType]="targetType()" [targetId]="targetId()" [label]="label()" (closed)="open.set(false)" />
    }
  `,
  styles: [':host { display: inline-flex; }'],
})
export class AiAssistButtonComponent {
  readonly targetType = input.required<AssistTargetType>();
  readonly targetId = input<string | null>(null);
  readonly label = input<string>('');
  protected readonly open = signal(false);
}
