import { Injectable, inject } from '@angular/core';
import { ApiError, ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { FeatureMoveTarget, FeatureStatus, LaunchCopy, LaunchTarget, MergeLocallyPreview } from '../../core/models';

export type FeatureAction =
  | 'run'
  | 'unblock'
  | 'complete'
  | 'return'
  | 'merge-locally'
  | 'move-approval'
  | 'move-complete'
  | 'cancel'
  | 'release'
  | 'open-vscode'
  | 'open-terminal';

/** What the action list needs to know: a board card or a Work Item's Feature row (WI-143 D4, D13). */
export interface ActionableFeature {
  id: string;
  name: string;
  status: FeatureStatus;
  branch: string | null;
  isActive?: boolean;
  waitingForOperator?: boolean;
  workingCopy: string | null;
  canMergeLocally?: boolean;
}

/** The labels every surface uses for the actions (card footer, details, row menu). */
export const featureActionLabels: Record<FeatureAction, string> = {
  run: 'Run',
  unblock: 'Unblock',
  complete: 'Complete',
  return: 'Return to Implementation',
  'merge-locally': 'Merge Locally',
  'move-approval': 'Move to Approval',
  'move-complete': 'Move to Complete',
  cancel: 'Cancel',
  release: 'Release working copy',
  'open-vscode': 'Open in VS Code',
  'open-terminal': 'Open in Terminal',
};

/** Launch actions open an app; the card footer leaves them to the details view and the row menu. */
export function isLaunchAction(action: FeatureAction): boolean {
  return action === 'open-vscode' || action === 'open-terminal';
}

/** What Release working copy needs to know about a Feature (AFC-10b, AFC-10c). */
export interface ReleasableFeature {
  id: string;
  name: string;
  branch: string | null;
  workingCopy: string | null;
}

/**
 * Which operator actions a Feature offers (UI-9 to UI-17, WI-143 R2, R3, R9). The single list for the card, the details
 * view and the Work Item row menu; the CLI ports it and both are checked against tests/fixtures/feature-action-eligibility.json.
 * Launch actions are offered whenever a copy is recorded, in any status; the service says why one cannot open.
 */
export function availableActions(card: ActionableFeature): FeatureAction[] {
  const actions: FeatureAction[] = [];
  const open = card.status !== 'Complete' && card.status !== 'Canceled';
  if (card.waitingForOperator && !card.isActive && open) actions.push('run');
  if (card.status === 'Blocked') actions.push('unblock');
  if (card.status === 'Approval') actions.push('complete', 'return');
  if (card.status === 'Approval' && card.canMergeLocally) actions.push('merge-locally');
  if (card.status === 'Implementation') actions.push('move-approval', 'move-complete');
  if (open) actions.push('cancel');
  if (card.workingCopy && !card.isActive) actions.push('release');
  if (card.workingCopy) actions.push('open-vscode', 'open-terminal');
  return actions;
}

/** The dialog flows behind each card action. Resolves true when the action went through. */
@Injectable({ providedIn: 'root' })
export class FeatureActionsService {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  /** Resolves true when the Feature changed (the caller reloads); launches change nothing and resolve false. */
  async perform(action: FeatureAction, card: ActionableFeature): Promise<boolean> {
    try {
      switch (action) {
        case 'run':
          await this.api.runFeature(card.id);
          this.dialogs.info(`Run requested for ${card.name}.`);
          return true;
        case 'unblock': {
          const comment = await this.dialogs.prompt(`Unblock "${card.name}". Add an optional comment for the agent.`, {
            title: 'Unblock',
            confirmLabel: 'Unblock',
            placeholder: 'What changed? (optional)',
          });
          if (comment === null) return false;
          await this.api.unblockFeature(card.id, comment.trim() || null);
          return true;
        }
        case 'return': {
          const comment = await this.dialogs.prompt(`Return "${card.name}" to Implementation. Tell the agent what to change.`, {
            title: 'Return to Implementation',
            confirmLabel: 'Return',
            required: true,
            placeholder: 'What needs to change',
          });
          if (comment === null || !comment.trim()) return false;
          await this.api.returnFeature(card.id, comment.trim());
          return true;
        }
        case 'complete':
          return await this.complete(card);
        case 'move-approval':
          return await this.move(card, 'Approval');
        case 'move-complete':
          return await this.move(card, 'Complete');
        case 'release':
          return await this.release(card);
        case 'open-vscode':
          await this.launch(card, 'vscode');
          return false;
        case 'open-terminal':
          await this.launch(card, 'terminal');
          return false;
        case 'merge-locally':
          return await this.mergeLocally(card);
        case 'cancel': {
          const ok = await this.dialogs.confirm(`Cancel "${card.name}"? Any running agent is stopped.`, {
            title: 'Cancel Feature',
            confirmLabel: 'Cancel Feature',
            danger: true,
          });
          if (!ok) return false;
          await this.api.cancelFeature(card.id);
          return true;
        }
      }
    } catch (e) {
      this.dialogs.error(errorMessage(e));
      return false;
    }
  }

  /**
   * Release working copy. When work could be stranded the service refuses with the reason, and for a Feature on its
   * own branch the operator can choose Make safe and release instead (ANALYSIS-003, ANALYSIS-006).
   */
  async release(feature: ReleasableFeature): Promise<boolean> {
    const ok = await this.dialogs.confirm(
      `Release the working copy ${feature.workingCopy ?? ''} from "${feature.name}"? No git command runs; the Feature gets a copy again when work resumes.`,
      { title: 'Release working copy', confirmLabel: 'Release' },
    );
    if (!ok) return false;
    try {
      await this.api.releaseCopy(feature.id);
      return true;
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 409 && e.error && feature.branch)) {
        this.dialogs.error(errorMessage(e));
        return false;
      }
      const safe = await this.dialogs.confirm(
        `${e.error}\n\nMake safe and release runs in the copy:\n` +
          `git add -A\ngit commit -m "<Work Item> ${feature.name}: work in progress, released by DevCraft"\n` +
          `git push -u origin ${feature.branch}\ngit switch <base branch>\n\nThen the copy is released.`,
        { title: 'Make safe and release', confirmLabel: 'Make safe and release', danger: true },
      );
      if (!safe) return false;
      try {
        const result = (await this.api.makeSafeRelease(feature.id)) as { warning?: string | null } | null;
        // The work was pushed and released, but the copy could not return to its base branch and is held back.
        if (result?.warning) this.dialogs.info(result.warning);
        return true;
      } catch (inner) {
        this.dialogs.error(errorMessage(inner));
        return false;
      }
    }
  }

  /**
   * Opens VS Code or a terminal at one of the copies the Feature's Work Item holds (R2.1-R2.3): one copy opens at once;
   * several ask, own copy first and preselected. The service's refusal is shown as is. A caller that already holds the
   * Feature's copies passes them, so they are not fetched again.
   */
  async launch(card: Pick<ActionableFeature, 'id' | 'name'>, target: LaunchTarget, repoId?: string, known?: LaunchCopy[]): Promise<void> {
    try {
      let chosen = repoId;
      if (!chosen) {
        const listed = known ?? (await this.api.launchTargets(card.id)).copies;
        const copies = [...listed].sort((a, b) => Number(b.own) - Number(a.own));
        if (copies.length > 1) {
          const picked = await this.dialogs.choose(
            `Which working copy of "${card.name}" should open?`,
            copies.map((c) => ({ value: c.repoId, label: c.own ? `${c.project} (this Feature)` : c.project, detail: c.path })),
            { title: target === 'vscode' ? 'Open in VS Code' : 'Open in Terminal', confirmLabel: 'Open' },
          );
          if (picked === null) return;
          chosen = picked;
        } else {
          chosen = copies[0]?.repoId;
        }
      }
      await this.api.launch(chosen ? { target, featureId: card.id, repoId: chosen } : { target, featureId: card.id });
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }

  /**
   * Merge Locally (WI-143 R10.2): the unconfirmed call answers with the preview: repository, branch, base, reviewed
   * commit, method and that success completes the Feature. Confirming sends the previewed commit, so a branch that moved
   * in between is refused. A branch already merged by hand is recorded without a merge.
   */
  private async mergeLocally(card: ActionableFeature): Promise<boolean> {
    let preview: MergeLocallyPreview;
    try {
      const recorded = await this.api.mergeLocally(card.id, { confirmed: false });
      this.dialogs.info(recorded.message);
      return true;
    } catch (e) {
      const candidate = e instanceof ApiError && e.status === 409 && e.warning ? (e.body['preview'] as MergeLocallyPreview | undefined) : undefined;
      if (!candidate) throw e;
      preview = candidate;
    }

    const message = [
      `Merge "${card.name}" locally?`,
      '',
      `Repository: ${preview.repository}`,
      `Branch: ${preview.featureBranch}`,
      `Into: ${preview.baseBranch}`,
      `Reviewed commit: ${preview.reviewedCommit ?? preview.tip}`,
      `Method: ${preview.method} ${preview.featureBranch}`,
      '',
      'The branch is kept. A successful merge completes the Feature.',
    ].join('\n');
    const ok = await this.dialogs.confirm(message, { title: 'Merge Locally', confirmLabel: 'Merge', danger: true });
    if (!ok) return false;
    const merged = await this.api.mergeLocally(card.id, { confirmed: true, expectedCommit: preview.tip });
    this.dialogs.info(merged.message);
    return true;
  }

  private complete(card: ActionableFeature): Promise<boolean> {
    return this.confirmAndResend(
      (confirmed) => this.api.completeFeature(card.id, confirmed),
      (warning) => ({ message: `${warning}\n\nComplete "${card.name}" anyway?`, title: 'Pull request not merged', confirmLabel: 'Complete anyway' }),
    );
  }

  /** Moves an Implementation Feature by hand (WI-6 Req 23-24); the service always asks first, and its reasons are shown. */
  private move(card: ActionableFeature, target: FeatureMoveTarget): Promise<boolean> {
    return this.confirmAndResend(
      (confirmed) => this.api.moveFeature(card.id, target, confirmed),
      (warning) => ({ message: warning, title: `Move to ${target}`, confirmLabel: `Move to ${target}` }),
    );
  }

  /**
   * Sends the request unconfirmed; when the service answers 409 with a warning, shows it and, if the operator accepts,
   * sends it again confirmed. Declining sends nothing further.
   */
  private async confirmAndResend(
    send: (confirmed: boolean) => Promise<unknown>,
    dialog: (warning: string) => { message: string; title: string; confirmLabel: string },
  ): Promise<boolean> {
    try {
      await send(false);
      return true;
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.warning) {
        const { message, title, confirmLabel } = dialog(e.warning);
        const ok = await this.dialogs.confirm(message, { title, confirmLabel, danger: true });
        if (!ok) return false;
        await send(true);
        return true;
      }
      throw e;
    }
  }
}
