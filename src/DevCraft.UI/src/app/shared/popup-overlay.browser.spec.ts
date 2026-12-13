import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { userEvent } from 'vitest/browser';
import { ActionMenuComponent, ActionMenuItem } from './action-menu.component';
import { AiAssistButtonComponent } from './ai-assist-button.component';
import { AssistApiStub, provideAssistApiStub } from './api-stub.testing';
import { expectInsideViewport, expectTopmost, settle } from './popup-testing.browser';

/**
 * Real-browser regression tests for WI-150: the app's real styles.css, real clipped `.panel`s, a scrolling table and
 * overlapping content below it. Each test proves an item is usable by hit-testing it or clicking it for real; DOM
 * presence or a high z-index is never the proof.
 */

const ITEMS: ActionMenuItem[] = [
  { id: 'details', label: 'Details' },
  { id: 'rescan', label: 'Rescan Repos' },
  { id: 'edit', label: 'Edit' },
  { id: 'lock', label: 'Lock', disabled: true, reason: 'Already locked.' },
  { id: 'delete', label: 'Delete', danger: true },
];

/** The Repo Groups & Repos shape: a short clipped panel with a scrolling table, and the Repos panel straight below it. */
@Component({
  imports: [ActionMenuComponent, AiAssistButtonComponent],
  template: `
    <div style="padding: 16px">
      @if (above()) {
        <section class="panel pad" id="above" [style.height.px]="above()"><p>Content above the Repo Groups panel</p></section>
      }
      <section class="panel crud" id="groups">
        <header class="panel-head"><h2 class="label">Repo Groups</h2></header>
        <div class="table-wrap" id="groups-scroll" style="max-height: 120px; overflow-y: auto">
          <table class="table">
            <tbody>
              @for (row of rows; track row; let last = $last) {
                <tr>
                  <td>Group {{ row }}</td>
                  <td class="right" style="width: 320px">
                    <dc-ai-assist-button targetType="Repo" [targetId]="'g' + row" [label]="'Group ' + row" />
                  </td>
                  <td class="cell-actions">
                    <dc-action-menu [items]="items" [label]="'Actions for Group ' + row" [up]="last" (picked)="picked.push($event)" />
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
      <section class="panel pad" id="repos" style="height: 1200px">
        <h2 class="label">Repos</h2>
        <p>Repos list that sits directly below the Repo Groups panel.</p>
      </section>
    </div>
  `,
})
class RepoGroupsShapeHost {
  readonly rows = [1, 2, 3, 4, 5, 6, 7, 8];
  readonly items = ITEMS;
  readonly picked: string[] = [];
  /** Height of a panel above the groups, so the groups panel can sit at the bottom of the viewport. */
  readonly above = signal(0);
}

/** A panel whose triggers sit flush with the left and right viewport edges, with another panel below. */
@Component({
  imports: [ActionMenuComponent],
  template: `
    <section class="panel" id="edges" style="height: 90px">
      <span style="position: absolute; left: 0; top: 20px"><dc-action-menu [items]="items" label="Actions at left edge" /></span>
      <span style="position: absolute; right: 0; top: 20px"><dc-action-menu [items]="items" label="Actions at right edge" /></span>
    </section>
    <section class="panel pad" id="below" style="height: 1000px"><p>Content below</p></section>
  `,
})
class EdgesHost {
  readonly items = ITEMS;
}

/** A notice in the corner with a menu that opens over it, and a modal whose own content holds a menu. */
@Component({
  imports: [ActionMenuComponent],
  template: `
    <span style="position: fixed; right: 20px; bottom: 200px"><dc-action-menu [items]="items" label="Actions near the notice" /></span>
    <div class="notices" aria-live="polite"><div class="notice error" style="width: 320px; height: 70px">Something failed</div></div>
    @if (modal()) {
      <div class="modal-backdrop">
        <div class="modal panel" role="dialog" aria-modal="true" aria-label="Modal with a menu">
          <h2>Modal</h2>
          <dc-action-menu [items]="items" label="Actions in the modal" (picked)="picked.push($event)" />
        </div>
      </div>
    }
  `,
})
class LayersHost {
  readonly items = ITEMS;
  readonly modal = signal(false);
  readonly picked: string[] = [];
}

let fixture: ComponentFixture<unknown>;

async function render<T>(host: new () => T): Promise<{ fixture: ComponentFixture<T>; stub: AssistApiStub }> {
  const stub = new AssistApiStub();
  await TestBed.configureTestingModule({ imports: [host], providers: provideAssistApiStub(stub) }).compileComponents();
  const f = TestBed.createComponent(host);
  document.body.appendChild(f.nativeElement as HTMLElement);
  f.detectChanges();
  await settle(f);
  fixture = f as ComponentFixture<unknown>;
  return { fixture: f, stub };
}

function trigger(label: string): HTMLButtonElement {
  return document.querySelector(`button[aria-label="${label}"]`) as HTMLButtonElement;
}

function menuItems(): HTMLElement[] {
  return Array.from(document.querySelectorAll('[role="menuitem"]')) as HTMLElement[];
}

describe('popup overlay in a real browser (WI-150)', () => {
  afterEach(() => {
    fixture?.destroy();
    document.body.replaceChildren();
    window.scrollTo(0, 0);
  });

  it('TEST-001 menu items are topmost and clickable above the next panel', async () => {
    const { fixture: f } = await render(RepoGroupsShapeHost);
    await userEvent.click(trigger('Actions for Group 1'));
    await settle(f);
    const items = menuItems();
    expect(items.length).toBe(5);
    for (const item of items) expectTopmost(item);
    await userEvent.click(items[2]);
    await settle(f);
    expect(f.componentInstance.picked).toEqual(['edit']);
    expect(document.querySelector('[role="menu"]')).toBeNull();
  });

  it('TEST-002 last row of a scrolling table at the bottom edge opens upwards inside the viewport', async () => {
    const { fixture: f } = await render(RepoGroupsShapeHost);
    f.componentInstance.above.set(460);
    await settle(f);
    const scroller = document.getElementById('groups-scroll') as HTMLElement;
    scroller.scrollTop = scroller.scrollHeight;
    const groups = document.getElementById('groups') as HTMLElement;
    window.scrollTo(0, groups.getBoundingClientRect().bottom + window.scrollY - window.innerHeight);
    await settle(f);
    const last = trigger('Actions for Group 8');
    expect(last.getBoundingClientRect().bottom).toBeGreaterThan(window.innerHeight - 80);
    last.focus({ preventScroll: true });
    await userEvent.keyboard('{Enter}');
    await settle(f);
    const list = document.querySelector('[role="menu"]') as HTMLElement;
    expectInsideViewport(list);
    expect(list.getBoundingClientRect().bottom).toBeLessThanOrEqual(last.getBoundingClientRect().top);
    const items = menuItems();
    for (const item of items) expectTopmost(item);
    await userEvent.click(items[4]);
    await settle(f);
    expect(f.componentInstance.picked).toEqual(['delete']);
  });

  for (const side of ['left', 'right'] as const) {
    it(`TEST-003 a trigger flush with the ${side} edge keeps the menu inside the viewport`, async () => {
      const { fixture: f } = await render(EdgesHost);
      await userEvent.click(trigger(`Actions at ${side} edge`));
      await settle(f);
      const list = document.querySelector('[role="menu"]') as HTMLElement;
      const rect = list.getBoundingClientRect();
      expect(rect.left).toBeGreaterThanOrEqual(8 - 0.5);
      expect(rect.right).toBeLessThanOrEqual(window.innerWidth - 8 + 0.5);
      for (const item of menuItems()) expectTopmost(item);
    });
  }

  it('TEST-007 layers are defined once on :root and ordered sticky < modal < menu < notice', () => {
    const root = getComputedStyle(document.documentElement);
    const token = (name: string) => Number(root.getPropertyValue(`--layer-${name}`).trim());
    const [sticky, modal, menu, notice] = ['sticky', 'modal', 'menu', 'notice'].map(token);
    expect([sticky, modal, menu, notice].every((n) => Number.isFinite(n) && n > 0)).toBe(true);
    expect(sticky < modal && modal < menu && menu < notice).toBe(true);
    const expected: Record<string, number> = { 'sticky-head': sticky, 'modal-backdrop': modal, 'action-menu-list': menu, notices: notice };
    for (const [cls, layer] of Object.entries(expected)) {
      const el = document.createElement('div');
      el.className = cls;
      document.body.appendChild(el);
      expect(Number(getComputedStyle(el).zIndex), cls).toBe(layer);
    }
  });

  it('TEST-008 notices stay above an open menu, and a menu inside a modal is above that modal', async () => {
    const { fixture: f } = await render(LayersHost);
    await userEvent.click(trigger('Actions near the notice'));
    await settle(f);
    const list = (document.querySelector('[role="menu"]') as HTMLElement).getBoundingClientRect();
    const notice = (document.querySelector('.notice') as HTMLElement).getBoundingClientRect();
    const x = (Math.max(list.left, notice.left) + Math.min(list.right, notice.right)) / 2;
    const y = (Math.max(list.top, notice.top) + Math.min(list.bottom, notice.bottom)) / 2;
    expect(list.bottom > notice.top && list.right > notice.left, 'the menu overlaps the notice').toBe(true);
    expect(document.elementFromPoint(x, y)?.closest('.notice')).not.toBeNull();
    await userEvent.keyboard('{Escape}');
    await settle(f);

    f.componentInstance.modal.set(true);
    await settle(f);
    await userEvent.click(trigger('Actions in the modal'));
    await settle(f);
    const items = menuItems();
    expect(items.length).toBe(5);
    for (const item of items) expectTopmost(item);
    await userEvent.click(items[0]);
    await settle(f);
    expect(f.componentInstance.picked).toEqual(['details']);
  });

  it('TEST-014 opening AI Assistance closes the open menu, and nothing of it shows over the modal', async () => {
    const { fixture: f } = await render(RepoGroupsShapeHost);
    await userEvent.click(trigger('Actions for Group 1'));
    await settle(f);
    const menu = document.querySelector('[role="menu"]') as HTMLElement;
    const rect = menu.getBoundingClientRect();
    const ai = document.querySelectorAll('button[data-ai-assist]')[0] as HTMLButtonElement;
    expect(ai.getBoundingClientRect().bottom, "the menu does not cover the AI button").toBeLessThanOrEqual(rect.top);
    await userEvent.click(ai);
    await settle(f);
    expect(document.querySelector('[role="menu"]')).toBeNull();
    const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
    expect(hit?.closest('.modal-backdrop')).not.toBeNull();
  });

  it('TEST-004 AI Assistance opened from a clipped table row covers the viewport and Cancel works', async () => {
    const { fixture: f, stub } = await render(RepoGroupsShapeHost);
    const button = document.querySelectorAll('button[data-ai-assist]')[0] as HTMLButtonElement;
    await userEvent.click(button);
    await settle(f);
    const backdrop = document.querySelector('.modal-backdrop') as HTMLElement;
    const rect = backdrop.getBoundingClientRect();
    expect([rect.left, rect.top, rect.right, rect.bottom]).toEqual([0, 0, window.innerWidth, window.innerHeight]);
    for (const [x, y] of [[4, 4], [window.innerWidth - 4, 4], [4, window.innerHeight - 4], [window.innerWidth - 4, window.innerHeight - 4]]) {
      expect(backdrop.contains(document.elementFromPoint(x, y))).toBe(true);
    }
    const cancel = Array.from(backdrop.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Cancel') as HTMLButtonElement;
    expectTopmost(cancel);
    await userEvent.click(cancel);
    await settle(f);
    expect(document.querySelector('[role="dialog"]')).toBeNull();
    expect(stub.launches).toEqual([]);
  });
});
