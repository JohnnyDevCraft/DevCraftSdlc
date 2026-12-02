import { Injectable, inject } from '@angular/core';
import { ApiError, ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { FeatureCard, FeatureMoveTarget } from '../../core/models';

export type FeatureAction = 'run' | 'unblock' | 'complete' | 'return' | 'move-approval' | 'move-complete' | 'cancel' | 'release';

/** What Release working copy needs to know about a Feature (AFC-10b, AFC-10c). */
export interface ReleasableFeature {
  id: string;
  name: string;
  branch: string | null;
  workingCopy: string | null;
}

/** Which operator actions a card offers (UI-9 to UI-17). */
export function availableActions(card: FeatureCard): FeatureAction[] {
  const actions: FeatureAction[] = [];
  const open = card.status !== 'Complete' && card.status !== 'Canceled';
  if (card.waitingForOperator && !card.isActive && open) actions.push('run');
  if (card.status === 'Blocked') actions.push('unblock');
  if (card.status === 'Approval') actions.push('complete', 'return');
  if (card.status === 'Implementation') actions.push('move-approval', 'move-complete');
  if (open) actions.push('cancel');
  if (card.workingCopy && !card.isActive) actions.push('release');
  return actions;
}

/** The dialog flows behind each card action. Resolves true when the action went through. */
@Injectable({ providedIn: 'root' })
export class FeatureActionsService {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  async perform(action: FeatureAction, card: FeatureCard): Promise<boolean> {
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

  private complete(card: FeatureCard): Promise<boolean> {
    return this.confirmAndResend(
      (confirmed) => this.api.completeFeature(card.id, confirmed),
      (warning) => ({ message: `${warning}\n\nComplete "${card.name}" anyway?`, title: 'Pull request not merged', confirmLabel: 'Complete anyway' }),
    );
  }

  /** Moves an Implementation Feature by hand (WI-6 Req 23-24); the service always asks first, and its reasons are shown. */
  private move(card: FeatureCard, target: FeatureMoveTarget): Promise<boolean> {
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
