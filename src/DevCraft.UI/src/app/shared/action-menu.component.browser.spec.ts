import { Component, computed, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { userEvent } from 'vitest/browser';
import { ActionMenuComponent, ActionMenuItem } from './action-menu.component';
import { expectInsideViewport, expectTopmost, settle } from './popup-testing.browser';

/**
 * Placement, scrolling and keyboard of the portaled action menu in a real browser at 960x600 (WI-150 R4 to R8). The
 * trigger sits in a small clipped `.panel`, as in the app, so a list that is not portaled is cut off.
 */
@Component({
  imports: [ActionMenuComponent],
  template: `
    <section class="panel" id="trigger-panel" style="position: fixed; width: 240px; height: 44px" [style.top.px]="top()" [style.left.px]="left()">
      <span style="position: absolute; right: 8px; top: 6px">
        <dc-action-menu [items]="items()" label="Row actions" [up]="up()" (picked)="picked.push($event)" />
      </span>
    </section>
    <button type="button" id="after">after</button>
    <p id="blank" style="position: fixed; left: 16px; bottom: 16px; margin: 0">blank area</p>
    <div style="height: 2000px"></div>
  `,
})
class PlacementHost {
  readonly top = signal(40);
  readonly left = signal(300);
  readonly up = signal(false);
  readonly count = signal(5);
  readonly items = computed<ActionMenuItem[]>(() => Array.from({ length: this.count() }, (_, i) => ({ id: `a${i + 1}`, label: `Action ${i + 1}` })));
  readonly picked: string[] = [];
}

let fixture: ComponentFixture<PlacementHost>;

async function render(setup: Partial<{ top: number; left: number; up: boolean; count: number }> = {}) {
  await TestBed.configureTestingModule({ imports: [PlacementHost] }).compileComponents();
  fixture = TestBed.createComponent(PlacementHost);
  const host = fixture.componentInstance;
  if (setup.top !== undefined) host.top.set(setup.top);
  if (setup.left !== undefined) host.left.set(setup.left);
  if (setup.up !== undefined) host.up.set(setup.up);
  if (setup.count !== undefined) host.count.set(setup.count);
  document.body.appendChild(fixture.nativeElement as HTMLElement);
  fixture.detectChanges();
  await settle(fixture);
  return host;
}

const trigger = () => document.querySelector('button[aria-label="Row actions"]') as HTMLButtonElement;
const list = () => document.querySelector('[role="menu"]') as HTMLElement | null;
const items = () => Array.from(document.querySelectorAll('[role="menuitem"]')) as HTMLElement[];

async function open(): Promise<HTMLElement> {
  await userEvent.click(trigger());
  await settle(fixture);
  const menu = list();
  expect(menu).not.toBeNull();
  return menu as HTMLElement;
}

describe('ActionMenuComponent in a real browser (WI-150)', () => {
  afterEach(() => {
    fixture?.destroy();
    document.body.replaceChildren();
    window.scrollTo(0, 0);
  });

  it('TEST-009 opens below when it fits, 4px from the trigger', async () => {
    await render({ top: 40 });
    const menu = (await open()).getBoundingClientRect();
    const t = trigger().getBoundingClientRect();
    expect(Math.abs(menu.top - t.bottom - 4)).toBeLessThanOrEqual(1);
    expectInsideViewport(list() as HTMLElement);
    for (const item of items()) expectTopmost(item);
  });

  it('TEST-009 opens above when it does not fit below, 4px from the trigger', async () => {
    await render({ top: 520 });
    const menu = (await open()).getBoundingClientRect();
    const t = trigger().getBoundingClientRect();
    expect(Math.abs(t.top - menu.bottom - 4)).toBeLessThanOrEqual(1);
    expectInsideViewport(list() as HTMLElement);
    for (const item of items()) expectTopmost(item);
  });

  it('TEST-010 up is a preference: with no room above it opens below', async () => {
    await render({ top: 10, up: true });
    const menu = (await open()).getBoundingClientRect();
    expect(menu.top).toBeGreaterThanOrEqual(trigger().getBoundingClientRect().bottom);
    expectInsideViewport(list() as HTMLElement);
    for (const item of items()) expectTopmost(item);
  });

  it('TEST-010 up with room above opens above', async () => {
    await render({ top: 400, up: true });
    const menu = (await open()).getBoundingClientRect();
    expect(menu.bottom).toBeLessThanOrEqual(trigger().getBoundingClientRect().top);
    for (const item of items()) expectTopmost(item);
  });

  it('TEST-011 a tall menu is capped to the viewport, keeps its corners and scrolls inside', async () => {
    const host = await render({ top: 100, count: 40 });
    const menu = await open();
    expectInsideViewport(menu);
    const scroller = menu.querySelector('.action-menu-scroll') as HTMLElement;
    expect(scroller.scrollHeight).toBeGreaterThan(scroller.clientHeight);
    const before = menu.getBoundingClientRect();
    scroller.scrollTop = scroller.scrollHeight;
    await settle(fixture);
    expect(list()).not.toBeNull();
    const after = menu.getBoundingClientRect();
    expect([after.top, after.left, after.bottom, after.right]).toEqual([before.top, before.left, before.bottom, before.right]);
    // the corner lines are drawn on the list itself, not on the scrolling content, so they stay at its corners
    expect(getComputedStyle(menu, '::before').top).toBe('0px');
    expect(getComputedStyle(menu, '::after').bottom).toBe('0px');
    const last = items()[39];
    expectTopmost(last);
    await userEvent.click(last);
    await settle(fixture);
    expect(host.picked).toEqual(['a40']);
  });

  it('TEST-016 scrolling inside the menu keeps it open; a page scroll closes it', async () => {
    await render({ top: 100, count: 40 });
    const menu = await open();
    const scroller = menu.querySelector('.action-menu-scroll') as HTMLElement;
    scroller.scrollTop = 200;
    await settle(fixture);
    expect(list()).not.toBeNull();
    window.scrollTo(0, 50);
    await settle(fixture);
    expect(list()).toBeNull();
  });

  it('TEST-020 Escape returns focus to the trigger; Tab moves on from the trigger', async () => {
    await render({ top: 40 });
    trigger().focus();
    await userEvent.keyboard('{Enter}');
    await settle(fixture);
    expect(document.activeElement).toBe(items()[0]);
    expectTopmost(items()[0]);
    await userEvent.keyboard('{Escape}');
    await settle(fixture);
    expect(list()).toBeNull();
    expect(document.activeElement).toBe(trigger());

    await userEvent.keyboard('{Enter}');
    await settle(fixture);
    expect(list()).not.toBeNull();
    await userEvent.keyboard('{Tab}');
    await settle(fixture);
    expect(list()).toBeNull();
    expect(document.activeElement?.id).toBe('after');
  });

  it('TEST-021 an outside click closes the menu without moving focus to the trigger', async () => {
    await render({ top: 40 });
    await open();
    for (const item of items()) expectTopmost(item);
    await userEvent.click(document.getElementById('blank') as HTMLElement);
    await settle(fixture);
    expect(list()).toBeNull();
    expect(document.activeElement).not.toBe(trigger());
  });
});
