import { Component, computed, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ManagerConnectionStatus, ManagerStatus } from '../../../core/models';

const STATUS_LABELS: Record<ManagerConnectionStatus, string> = {
  NotConnected: 'Not connected',
  Connecting: 'Connecting',
  Connected: 'Connected',
  ReconnectRequired: 'Reconnect required',
  Disconnected: 'Disconnected by Manager',
  Disabled: 'Disabled by Manager',
  Error: 'Error',
};

/** Shown whenever sync goes to a Manager other than the default; the CLI uses the same sentence. */
export const CUSTOM_ORIGIN_WARNING =
  'Your data syncs to a custom Manager server, not the default DevCraft Manager. Make sure you set this server yourself.';

export function managerStatusLabel(status: ManagerConnectionStatus): string {
  return STATUS_LABELS[status] ?? status;
}

/** The R6 status block: stored values only, held records with their reasons (R25a) and the redacted last error. */
@Component({
  selector: 'dc-manager-status',
  imports: [DatePipe],
  template: `
    @let s = status();
    <dl class="kv" data-manager-status>
      <dt class="label">Status</dt>
      <dd [class.accent]="s.status === 'Connected'" [class.warn-text]="s.status !== 'Connected'" data-connection-status>{{ label() }}</dd>
      <dt class="label">Account</dt>
      <dd>{{ s.account ?? 'Not reported by Manager' }}</dd>
      <dt class="label">Server</dt>
      <dd class="mono break">{{ s.effectiveOrigin }}@if (s.useDefaultOrigin) { <span class="muted"> (default)</span> }</dd>
      <dt class="label">Installation</dt>
      <dd>{{ s.installationName }} <span class="mono muted small">{{ s.installationKey }}</span></dd>
      @if (s.lastCycleOutcome && s.lastCycleOutcome !== 'None') {
        <div class="kv-pair">
          <dt class="label">Last sync</dt>
          <dd data-cycle-outcome [class.accent]="s.lastCycleOutcome === 'Complete'" [class.warn-text]="s.lastCycleOutcome === 'Partial'" [class.error-text]="s.lastCycleOutcome === 'Failed'">
            {{ s.lastCycleOutcome }}@if (s.lastCycleReason) { <span>: {{ s.lastCycleReason }}</span> }
            @if (s.lastCycleAt) {
              <span class="muted small">({{ s.lastCycleAt | date: 'medium' }})</span>
            }
          </dd>
        </div>
      }
      @if ((s.excludedRecordCount ?? 0) > 0) {
        <div class="kv-pair">
          <dt class="label">Kept on this computer</dt>
          <dd data-excluded-count>{{ s.excludedRecordCount }} records of local-only Projects</dd>
        </div>
      }
      <dt class="label">Last push</dt>
      <dd data-last-push>{{ s.lastPushAt ? (s.lastPushAt | date: 'medium') : 'Never' }}</dd>
      <dt class="label">Last pull</dt>
      <dd data-last-pull>{{ s.lastPullAt ? (s.lastPullAt | date: 'medium') : 'Never' }}</dd>
      <dt class="label">Next attempt</dt>
      <dd data-next-attempt>{{ s.nextAttemptAt ? (s.nextAttemptAt | date: 'medium') : 'Not scheduled' }}</dd>
      <dt class="label">Pending directives</dt>
      <dd data-pending-directives>{{ s.pendingDirectiveCount }}</dd>
      <dt class="label">Remote directives</dt>
      <dd>{{ s.directivesEnabled ? 'On' : 'Off' }} here, {{ s.serverDirectivesEnabled ? 'on' : 'off' }} in Manager</dd>
      @if (s.isCustomOrigin) {
        <div class="kv-pair">
          <dt class="label">Custom server</dt>
          <dd class="warn-text" data-custom-origin>{{ customOriginWarning }}</dd>
        </div>
      }
      @if (s.capabilityWarning) {
        <div class="kv-pair">
          <dt class="label">Warning</dt>
          <dd class="warn-text">{{ s.capabilityWarning }}</dd>
        </div>
      }
      @if (s.lastError) {
        <div class="kv-pair">
          <dt class="label">Last error</dt>
          <dd class="error-text" data-last-error>
            {{ s.lastError }}
            @if (s.lastErrorAt) {
              <span class="muted small">({{ s.lastErrorAt | date: 'medium' }})</span>
            }
          </dd>
        </div>
      }
      @if (s.heldRecordCount > 0) {
        <div class="kv-pair">
          <dt class="label">Held records</dt>
          <dd>
            <ul class="plain small">
              @for (h of s.heldRecords; track h.entityType + h.sourceId) {
                <li data-held-record>
                  {{ h.entityType }} @if (h.displayName) {<strong data-held-name>{{ h.displayName }}</strong> }<span class="mono muted">{{ h.sourceId }}</span>: <span class="warn-text">{{ h.reason }}</span>
                </li>
              }
              @if (more() > 0) {
                <li class="muted" data-held-more>… and {{ more() }} more</li>
              }
            </ul>
          </dd>
        </div>
      }
    </dl>
  `,
})
export class ManagerStatusComponent {
  readonly status = input.required<ManagerStatus>();
  protected readonly label = computed(() => managerStatusLabel(this.status().status));
  protected readonly customOriginWarning = CUSTOM_ORIGIN_WARNING;
  protected readonly more = computed(() => this.status().heldRecordCount - this.status().heldRecords.length);
}
