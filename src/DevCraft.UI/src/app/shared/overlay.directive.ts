import { Directive, EmbeddedViewRef, OnDestroy, OnInit, TemplateRef, ViewContainerRef, inject } from '@angular/core';
import { OverlayRoot } from './overlay-root';

/**
 * Renders its template in the app-level overlay root instead of in place (WI-150 R1), so a popup escapes clipped
 * panels and stacking contexts. The view stays in this directive's view container, so bindings and change detection
 * work as if it were rendered in place. Use it as `<ng-template dcOverlay>` or `*dcOverlay`, usually inside an `@if`.
 */
@Directive({ selector: '[dcOverlay]' })
export class OverlayDirective implements OnInit, OnDestroy {
  private readonly template = inject(TemplateRef);
  private readonly container = inject(ViewContainerRef);
  private readonly root = inject(OverlayRoot);
  private view: EmbeddedViewRef<unknown> | null = null;

  ngOnInit(): void {
    this.view = this.container.createEmbeddedView(this.template);
    const target = this.root.get();
    for (const node of this.view.rootNodes as Node[]) target.appendChild(node);
  }

  ngOnDestroy(): void {
    if (!this.view) return;
    // Angular does not remove nodes that were moved out of their parent when that parent view is destroyed, so remove
    // them here or they stay behind as an orphaned overlay (Research Topic 2).
    for (const node of this.view.rootNodes as Node[]) (node as ChildNode).remove();
    this.view.destroy();
    this.view = null;
    this.root.release();
  }
}
