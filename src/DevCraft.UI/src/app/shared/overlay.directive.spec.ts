import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { OverlayDirective } from './overlay.directive';

@Component({
  imports: [OverlayDirective],
  template: `
    <div class="panel" id="host-panel">
      <ng-template dcOverlay><p id="always">{{ text() }}</p></ng-template>
      @if (open()) {
        <ng-template dcOverlay><p id="toggled">toggled</p></ng-template>
      }
    </div>
  `,
})
class HostComponent {
  readonly text = signal('first');
  readonly open = signal(false);
}

async function render() {
  await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  document.body.appendChild(fixture.nativeElement as HTMLElement);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture;
}

describe('OverlayDirective (WI-150)', () => {
  afterEach(() => document.body.replaceChildren());

  it('TEST-005 renders outside the host, keeps bindings live and cleans up on destroy', async () => {
    const fixture = await render();
    const node = document.getElementById('always') as HTMLElement;
    expect(node.closest('body > .dc-overlay-root')).not.toBeNull();
    expect((fixture.nativeElement as HTMLElement).contains(node)).toBe(false);
    fixture.componentInstance.text.set('second');
    fixture.detectChanges();
    await fixture.whenStable();
    expect(node.textContent).toBe('second');
    fixture.destroy();
    expect(document.getElementById('always')).toBeNull();
    expect(document.querySelector('.dc-overlay-root')).toBeNull();
  });

  it('TEST-006 content under a false @if is removed and never accumulates', async () => {
    const fixture = await render();
    const root = () => document.querySelector('.dc-overlay-root') as HTMLElement;
    for (let i = 0; i < 5; i++) {
      fixture.componentInstance.open.set(true);
      fixture.detectChanges();
      await fixture.whenStable();
      expect(document.querySelectorAll('#toggled').length).toBe(1);
      fixture.componentInstance.open.set(false);
      fixture.detectChanges();
      await fixture.whenStable();
      expect(document.getElementById('toggled')).toBeNull();
      expect(root().children.length).toBe(1);
    }
  });

  it('the overlay root is not a stacking context, so its children compare with app layers', async () => {
    await render();
    const root = document.querySelector('.dc-overlay-root') as HTMLElement;
    expect(root.getAttribute('style') ?? '').toBe('');
    expect(root.parentElement).toBe(document.body);
  });
});
