import { Component, computed, input } from '@angular/core';
import { Validation, ValidationCommand } from '../core/models';

const short = (commit: string): string => commit.slice(0, 7);

function result(c: ValidationCommand): string {
  if (c.status === 'exited') return `exit code ${c.exitCode}`;
  return c.status === 'timedOut' ? 'timed out' : c.status;
}

/** What DevCraft recorded about a Build & Test run (WI-145 R34, R42). The CLI shows the same lines. */
@Component({
  selector: 'dc-validation-evidence',
  template: `
    @let v = validation();
    <p class="small" data-line [class.error-text]="v.passed === false">{{ headline() }}</p>
    <p class="small muted" data-line>Commit {{ head() }} merged with {{ v.baseBranch }} {{ base() }}.</p>
    @if (v.commands.length) {
      <p class="small muted" data-line>The agent chose these commands. DevCraft ran them and recorded the results.</p>
      <ul class="plain small">
        @for (c of v.commands; track c.id) {
          <li>
            <span class="mono break" data-line>{{ c.kind }}: {{ c.command }}: {{ resultOf(c) }}, {{ seconds(c) }} s</span><br />
            <span class="muted break" data-line>Log: {{ c.logAvailable ? c.logPath : 'removed' }}</span>
          </li>
        }
      </ul>
    }
    @if (v.testsPassed !== null || v.testsFailed !== null) {
      <p class="small muted" data-line>Tests reported by the agent: {{ v.testsPassed ?? '?' }} passed, {{ v.testsFailed ?? '?' }} failed. DevCraft did not check these counts.</p>
    }
  `,
})
export class ValidationEvidenceComponent {
  readonly validation = input.required<Validation>();

  protected readonly headline = computed(() => {
    const v = this.validation();
    if (v.passed === null) return 'Build & Test is running.';
    return v.passed ? 'Build & Test passed.' : `Build & Test failed: ${v.reason}`;
  });
  protected readonly head = computed(() => short(this.validation().head));
  protected readonly base = computed(() => short(this.validation().baseCommit));
  protected readonly resultOf = result;
  protected readonly seconds = (c: ValidationCommand): string => String(Math.round(c.durationSeconds * 10) / 10);
}
