import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, RouterOutlet } from '@angular/router';
import { ActionMenuComponent, ActionMenuItem } from './action-menu.component';

const ITEMS: ActionMenuItem[] = [
  { id: 'run', label: 'Run' },
  { id: 'open-vscode', label: 'Open in VS Code', disabled: true, reason: 'No working copy.' },
  { id: 'cancel', label: 'Cancel', danger: true },
];

@Component({
  imports: [ActionMenuComponent],
  template: `
    <div id="scroller" style="overflow: auto; height: 50px">
      <dc-action-menu [items]="items()" label="Actions for Login API" (picked)="picked.push($event)" />
      <dc-action-menu [items]="items()" label="Actions for Billing API" (picked)="picked.push($event)" />
    </div>
    <button type="button" id="outside">outside</button>
    <button type="button" id="stopper" (click)="$event.stopPropagation()">stops propagation</button>
  `,
})
class HostComponent {
  readonly items = signal<ActionMenuItem[]>(ITEMS);
  readonly picked: string[] = [];
}

async function render() {
  await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  const element = fixture.nativeElement as HTMLElement;
  document.body.appendChild(element);
  fixture.detectChanges();
  await fixture.whenStable();
  const triggers = Array.from(element.querySelectorAll('button[aria-haspopup="menu"]')) as HTMLButtonElement[];
  const trigger = triggers[0];
  const key = (target: Element, k: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };
  const click = (target: Element) => {
    target.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
  };
  /** Menu items are portaled into the overlay root, so they are queried from the document (WI-150 TASK-020). */
  const items = () => Array.from(document.querySelectorAll('[role="menuitem"]')) as HTMLButtonElement[];
  const list = () => document.querySelector('[role="menu"]') as HTMLElement | null;
  return { fixture, element, trigger, triggers, key, click, items, list };
}

describe('ActionMenuComponent', () => {
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  it('TEST-019 Enter, Space and ArrowDown open and focus first item; ArrowUp opens on the last', async () => {
    for (const k of ['Enter', ' ', 'ArrowDown']) {
      TestBed.resetTestingModule();
      const { trigger, key, items, fixture } = await render();
      trigger.focus();
      key(trigger, k);
      expect(items().length).toBe(3);
      expect(document.activeElement).toBe(items()[0]);
      fixture.destroy();
      document.body.replaceChildren();
    }
    TestBed.resetTestingModule();
    const { trigger, key, items } = await render();
    key(trigger, 'ArrowUp');
    expect(document.activeElement).toBe(items()[2]);
  });

  it('TEST-019 arrows wrap, Home and End move', async () => {
    const { trigger, key, items } = await render();
    key(trigger, 'ArrowDown');
    key(items()[0], 'ArrowUp');
    expect(document.activeElement).toBe(items()[2]);
    key(items()[2], 'ArrowDown');
    expect(document.activeElement).toBe(items()[0]);
    key(items()[0], 'End');
    expect(document.activeElement).toBe(items()[2]);
    key(items()[2], 'Home');
    expect(document.activeElement).toBe(items()[0]);
  });

  it('Escape closes and returns focus to trigger', async () => {
    const { trigger, key, items } = await render();
    key(trigger, 'Enter');
    key(items()[0], 'Escape');
    expect(items().length).toBe(0);
    expect(document.activeElement).toBe(trigger);
  });

  it('outside click closes and leaves focus where the click put it (PR #16 review S7a)', async () => {
    const { element, trigger, key, click, items } = await render();
    key(trigger, 'Enter');
    const outside = element.querySelector('#outside') as HTMLButtonElement;
    outside.focus();
    click(outside);
    expect(items().length).toBe(0);
    expect(document.activeElement).toBe(outside);
  });

  it('the list is portaled into the overlay root and placed by left, top and max-height (WI-150 TASK-020)', async () => {
    const { element, trigger, key, list } = await render();
    key(trigger, 'Enter');
    const menu = list() as HTMLElement;
    expect(menu.closest('body > .dc-overlay-root')).not.toBeNull();
    expect(element.contains(menu)).toBe(false);
    expect(menu.style.left).toMatch(/px$/);
    expect(menu.style.top).toMatch(/px$/);
    expect(menu.style.maxHeight).toMatch(/px$/);
    expect(menu.style.visibility).not.toBe('hidden');
  });

  it('TEST-018 disabled item is focusable, exposes its reason and dispatches nothing; danger styling kept', async () => {
    const { fixture, trigger, key, click, items, list } = await render();
    key(trigger, 'Enter');
    key(items()[0], 'ArrowDown');
    const disabled = items()[1];
    expect(document.activeElement).toBe(disabled);
    expect(disabled.getAttribute('aria-disabled')).toBe('true');
    expect(disabled.hasAttribute('disabled')).toBe(false);
    expect(disabled.title).toBe('No working copy.');
    expect(disabled.querySelector('.sr-only')?.textContent).toContain('No working copy.');
    click(disabled);
    key(disabled, 'Enter');
    expect(fixture.componentInstance.picked).toEqual([]);
    expect(list()).not.toBeNull();
    expect(items()[2].classList).toContain('danger');
    click(items()[2]);
    expect(fixture.componentInstance.picked).toEqual(['cancel']);
  });

  it('TEST-022 trigger and portaled list keep their ARIA roles and names', async () => {
    const { trigger, key, items, list } = await render();
    expect(trigger.getAttribute('aria-haspopup')).toBe('menu');
    expect(trigger.getAttribute('aria-label')).toBe('Actions for Login API');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(trigger.classList).toContain('icon-btn');
    key(trigger, 'Enter');
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    expect(list()?.getAttribute('aria-label')).toBe('Actions for Login API');
    expect(items().every((i) => i.getAttribute('role') === 'menuitem')).toBe(true);
  });

  it('TEST-017 each activation by click, Enter or Space dispatches exactly one action', async () => {
    const { fixture, trigger, key, click, items, list } = await render();
    key(trigger, 'Enter');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    click(items()[0]);
    expect(fixture.componentInstance.picked).toEqual(['run']);
    expect(list()).toBeNull();
    for (const k of ['Enter', ' ']) {
      key(trigger, 'Enter');
      // a real browser turns Enter and Space on a focused button into a click
      key(items()[2], k);
      click(items()[2]);
      expect(list()).toBeNull();
    }
    expect(fixture.componentInstance.picked).toEqual(['run', 'cancel', 'cancel']);
  });

  it('TEST-012 a click whose handler stops propagation still closes the menu, without taking focus', async () => {
    const { element, trigger, key, click, list } = await render();
    key(trigger, 'Enter');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    click(element.querySelector('#stopper') as HTMLElement);
    expect(list()).toBeNull();
    expect(document.activeElement).not.toBe(trigger);
  });

  it('TEST-013 a modal appearing from code closes an open menu outside it, but not a menu inside it', async () => {
    const { fixture, trigger, key, list } = await render();
    key(trigger, 'Enter');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    const backdrop = document.createElement('div');
    backdrop.className = 'modal-backdrop';
    backdrop.innerHTML = '<form role="dialog" aria-modal="true"></form>';
    document.body.appendChild(backdrop);
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    expect(list()).toBeNull();
    expect(document.activeElement).not.toBe(trigger);

    // A menu whose trigger is inside the modal is not closed when more content is added to that modal.
    const dialog = backdrop.querySelector('form') as HTMLElement;
    dialog.appendChild(fixture.nativeElement as HTMLElement);
    key(trigger, 'Enter');
    expect(list()).not.toBeNull();
    const extra = document.createElement('div');
    extra.innerHTML = '<div aria-modal="true"></div>';
    dialog.appendChild(extra);
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    expect(list()).not.toBeNull();
  });

  it('TEST-015 an outside scroll and a window resize close the menu', async () => {
    const { element, trigger, key, list, fixture } = await render();
    key(trigger, 'Enter');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    (element.querySelector('#scroller') as HTMLElement).dispatchEvent(new Event('scroll'));
    fixture.detectChanges();
    expect(list()).toBeNull();
    key(trigger, 'Enter');
    expect(list()).not.toBeNull();
    window.dispatchEvent(new Event('resize'));
    fixture.detectChanges();
    expect(list()).toBeNull();
  });

  it('TEST-023 clicks and scrolls inside the portaled list count as inside the menu', async () => {
    const { trigger, key, click, list, fixture } = await render();
    key(trigger, 'Enter');
    const menu = list() as HTMLElement;
    expect(menu.closest('.dc-overlay-root')).not.toBeNull();
    click(menu);
    expect(list()).not.toBeNull();
    (menu.querySelector('.action-menu-scroll') as HTMLElement).dispatchEvent(new Event('scroll'));
    fixture.detectChanges();
    expect(list()).not.toBeNull();
  });

  it('TEST-024 at most one menu is open, for keyboard and mouse opening', async () => {
    const { triggers, key, click } = await render();
    click(triggers[0]);
    key(triggers[1], 'Enter');
    let menus = document.querySelectorAll('[role="menu"]');
    expect(menus.length).toBe(1);
    expect(menus[0].getAttribute('aria-label')).toBe('Actions for Billing API');
    click(triggers[0]);
    menus = document.querySelectorAll('[role="menu"]');
    expect(menus.length).toBe(1);
    expect(menus[0].getAttribute('aria-label')).toBe('Actions for Login API');
  });

  it('TEST-025 destroying the host while open leaves no menu, listener or observer behind', async () => {
    const added: [EventTarget, string, unknown][] = [];
    const removed: [EventTarget, string, unknown][] = [];
    const { fixture, trigger, key, list } = await render();
    for (const target of [document, window] as EventTarget[]) {
      const add = target.addEventListener.bind(target);
      const remove = target.removeEventListener.bind(target);
      vi.spyOn(target, 'addEventListener').mockImplementation((type, fn, options) => {
        added.push([target, type, fn]);
        add(type, fn, options);
      });
      vi.spyOn(target, 'removeEventListener').mockImplementation((type, fn, options) => {
        removed.push([target, type, fn]);
        remove(type, fn, options);
      });
    }
    const disconnect = vi.spyOn(MutationObserver.prototype, 'disconnect');
    key(trigger, 'Enter');
    expect(list()?.closest('.dc-overlay-root')).not.toBeNull();
    expect(added.length).toBeGreaterThan(0);
    fixture.destroy();
    expect(document.querySelector('[role="menu"]')).toBeNull();
    expect(document.querySelector('.dc-overlay-root')).toBeNull();
    for (const [target, type, fn] of added) {
      expect(removed.some(([t, ty, f]) => t === target && ty === type && f === fn), `${type} listener removed`).toBe(true);
    }
    expect(disconnect).toHaveBeenCalled();
  });

  it('TEST-025 navigating away with a menu open leaves no menu behind', async () => {
    @Component({ imports: [ActionMenuComponent], template: `<dc-action-menu [items]="items" label="Row actions" />` })
    class MenuPage {
      readonly items = ITEMS;
    }
    @Component({ template: `<p>other</p>` })
    class OtherPage {}
    @Component({ imports: [RouterOutlet], template: `<router-outlet />` })
    class Shell {}
    await TestBed.configureTestingModule({
      imports: [Shell],
      providers: [provideRouter([{ path: 'menu', component: MenuPage }, { path: 'other', component: OtherPage }])],
    }).compileComponents();
    const fixture = TestBed.createComponent(Shell);
    document.body.appendChild(fixture.nativeElement as HTMLElement);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/menu');
    fixture.detectChanges();
    const trigger = document.querySelector('button[aria-haspopup="menu"]') as HTMLButtonElement;
    trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    fixture.detectChanges();
    expect(document.querySelector('[role="menu"]')?.closest('.dc-overlay-root')).not.toBeNull();
    await router.navigateByUrl('/other');
    fixture.detectChanges();
    expect(document.querySelector('[role="menu"]')).toBeNull();
    expect(document.querySelector('.dc-overlay-root')).toBeNull();
  });
});
