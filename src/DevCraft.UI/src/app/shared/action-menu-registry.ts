import { Injectable } from '@angular/core';

/** Something that can be closed by the registry when another menu opens. */
export interface ClosableMenu {
  dismiss(): void;
}

/** Keeps at most one action menu open, whether it was opened by mouse or keyboard (WI-150 R10). */
@Injectable({ providedIn: 'root' })
export class ActionMenuRegistry {
  private current: ClosableMenu | null = null;

  /** Records `menu` as the open one, closing any other open menu first. */
  opened(menu: ClosableMenu): void {
    if (this.current && this.current !== menu) this.current.dismiss();
    this.current = menu;
  }

  /** Forgets `menu` if it is the open one. */
  closed(menu: ClosableMenu): void {
    if (this.current === menu) this.current = null;
  }
}
