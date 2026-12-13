import { Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FeatureCard, blockedReasonText } from '../../core/models';
import { FeatureAction, availableActions, featureActionLabels, isLaunchAction } from './feature-actions.service';

@Component({
  selector: 'dc-feature-card',
  imports: [RouterLink],
  template: `
    @let c = card();
    <article class="card" [class.running]="c.isActive" [attr.data-card-id]="c.id">
      <header class="card-head">
        <a class="card-title" [routerLink]="['/features', c.id]">{{ c.name }}</a>
        @if (c.isActive) {
          <span class="running-dot" title="An agent is running" aria-label="Running"></span>
        }
      </header>
      <dl class="card-meta">
        <dt class="label">Project</dt>
        <dd>{{ c.project.name }}</dd>
        <dt class="label">Work item</dt>
        <dd>
          <a [routerLink]="['/work-items', c.workItem.id]"><span class="accent">{{ c.workItem.titleId }}</span> {{ c.workItem.name }}</a>
        </dd>
        @if (showAssignment() && c.branch) {
          <dt class="label">Branch</dt>
          <dd class="mono small break">{{ c.branch }}</dd>
        }
        @if (showAssignment() && c.repoGroup) {
          <dt class="label">Repo Group</dt>
          <dd data-repo-group>{{ c.repoGroup }}</dd>
        }
        <dt class="label">Automation</dt>
        <dd>{{ c.workItem.automationLevel }}</dd>
      </dl>
      <div class="badges">
        @if (c.localOnly) {
          <span class="badge" data-local-only title="This repository has no remote: DevCraft reviews the branch locally and merges it locally.">Local-only — no PR</span>
        }
        @if (c.blockedReason; as reason) {
          <span class="badge warn" data-blocked-reason [attr.title]="reasons[reason].action">{{ reasons[reason].label }}</span>
        }
        @if (c.autoMerge; as merge) {
          <span class="badge sentence" data-auto-merge [attr.data-merge-status]="merge.status" [title]="merge.state">{{ merge.reason }}</span>
        }
        @if (c.isActive) {
          <span class="badge green">Running</span>
        }
        @if (c.runRequested && !c.isActive) {
          <span class="badge">Run requested</span>
        }
        @if (c.waitingForOperator) {
          <span class="badge warn">Waiting for operator</span>
        }
        @if (c.waitingForCopy) {
          <span class="badge">Waiting for a working copy</span>
        }
        @if (c.noAgent) {
          <span class="badge warn">No agent</span>
        }
        @if (c.waitingForSlot) {
          <span class="badge">Waiting for a slot</span>
        }
      </div>
      @if (actions().length) {
        <footer class="card-actions">
          @for (a of actions(); track a) {
            <button type="button" class="btn small" [class]="buttonClass(a)" (click)="action.emit(a)">{{ labels[a] }}</button>
          }
        </footer>
      }
    </article>
  `,
})
export class FeatureCardComponent {
  readonly card = input.required<FeatureCard>();
  /** Show Branch and Repo Group. Feature detail turns it off and shows them in its Status panel (WI-4 R4.2). */
  readonly showAssignment = input(true);
  readonly action = output<FeatureAction>();

  protected readonly actions = computed(() => availableActions(this.card()).filter((a) => !isLaunchAction(a)));

  protected readonly reasons = blockedReasonText;

  protected readonly labels = featureActionLabels;

  protected buttonClass(a: FeatureAction): string {
    switch (a) {
      case 'run':
      case 'complete':
      case 'unblock':
        return 'btn small primary';
      case 'cancel':
        return 'btn small danger-ghost';
      default:
        return 'btn small ghost';
    }
  }
}
