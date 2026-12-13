import { DOCUMENT, Injectable, inject } from '@angular/core';

/**
 * The single app-level overlay layer (WI-150 R1): one `div.dc-overlay-root` under `body`, outside every clipping
 * (`.panel` clip-path) and stacking ancestor. It deliberately has no z-index, position, transform, filter, opacity or
 * isolation, so it is not a stacking context: each child takes its own layer from the `--layer-*` tokens and compares
 * with modals and notices in the root stacking context (Decision P3).
 */
@Injectable({ providedIn: 'root' })
export class OverlayRoot {
  private readonly document = inject(DOCUMENT);
  private element: HTMLElement | null = null;

  /** The overlay root, created on first use. */
  get(): HTMLElement {
    if (!this.element || !this.element.isConnected) {
      this.element = this.document.createElement('div');
      this.element.className = 'dc-overlay-root';
      this.document.body.appendChild(this.element);
    }
    return this.element;
  }

  /** Removes the root once nothing is left in it. */
  release(): void {
    if (this.element && !this.element.hasChildNodes()) {
      this.element.remove();
      this.element = null;
    }
  }
}
