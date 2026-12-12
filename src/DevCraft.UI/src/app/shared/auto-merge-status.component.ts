import { Component, input } from '@angular/core';
import { AutoMerge, AutoMergeReason } from '../core/models';

/** Why a Feature is or is not merged (WI-145 R6, R43), in the server's words: this component has no reason text of its own. */
@Component({
  selector: 'dc-auto-merge-status',
  template: `
    @let m = merge();
    <p class="small muted" data-merge-state>{{ m.state }}</p>
    @if (reasons().length) {
      <ul class="plain small" data-merge-reasons>
        @for (r of reasons(); track r.code) {
          <li [attr.data-reason-code]="r.code">{{ r.text }}</li>
        }
      </ul>
    }
  `,
})
export class AutoMergeStatusComponent {
  readonly merge = input.required<AutoMerge>();
  readonly reasons = input<AutoMergeReason[]>([]);
}
