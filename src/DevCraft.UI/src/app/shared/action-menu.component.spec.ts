import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActionMenuComponent, ActionMenuItem } from './action-menu.component';

@Component({
  imports: [ActionMenuComponent],
  template: `<dc-action-menu [items]="items()" label="Actions for Login API" (picked)="picked.set($event)" /><button type="button" id="outside">outside</button>`,
})
class HostComponent {
  readonly items = signal<ActionMenuItem[]>([
    { id: 'run', label: 'Run' },
    { id: 'open-vscode', label: 'Open in VS Code', disabled: true, reason: 'No working copy.' },
    { id: 'cancel', label: 'Cancel', danger: true },
  ]);
  readonly picked = signal<string | null>(null);
}

async function render() {
  await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  const element = fixture.nativeElement as HTMLElement;
  document.body.appendChild(element);
  const trigger = element.querySelector('button[aria-haspopup="menu"]') as HTMLButtonElement;
  const key = (target: Element, k: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true }));
    fixture.detectChanges();
  };
  const items = () => Array.from(element.querySelectorAll('[role="menuitem"]')) as HTMLButtonElement[];
  return { fixture, element, trigger, key, items };
}

describe('ActionMenuComponent', () => {
  afterEach(() => document.body.replaceChildren());

  it('Enter, Space and ArrowDown open and focus first item', async () => {
    for (const k of ['Enter', ' ', 'ArrowDown']) {
      TestBed.resetTestingModule();
      const { trigger, key, items } = await render();
      trigger.focus();
      key(trigger, k);
      expect(items().length).toBe(3);
      expect(document.activeElement).toBe(items()[0]);
      document.body.replaceChildren();
    }
  });

  it('arrows wrap, Home and End move', async () => {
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
    const { fixture, element, trigger, key, items } = await render();
    key(trigger, 'Enter');
    const outside = element.querySelector('#outside') as HTMLButtonElement;
    outside.focus();
    outside.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    fixture.detectChanges();
    expect(items().length).toBe(0);
    expect(document.activeElement).toBe(outside);
  });

  it('list is fixed to the trigger so a scrolling table cannot clip it (PR #16 review S7b)', async () => {
    const { trigger, key } = await render();
    key(trigger, 'Enter');
    const list = document.querySelector('[role="menu"]') as HTMLElement;
    expect(getComputedStyle(list).position).toBe('fixed');
    const rect = trigger.getBoundingClientRect();
    expect(list.style.right).toBe(`${Math.max(0, window.innerWidth - rect.right)}px`);
    expect(list.style.top !== '' || list.style.bottom !== '').toBe(true);
  });

  it('disabled item is focusable and exposes its reason', async () => {
    const { fixture, trigger, key, items } = await render();
    key(trigger, 'Enter');
    key(items()[0], 'ArrowDown');
    const disabled = items()[1];
    expect(document.activeElement).toBe(disabled);
    expect(disabled.getAttribute('aria-disabled')).toBe('true');
    expect(disabled.hasAttribute('disabled')).toBe(false);
    expect(disabled.title).toBe('No working copy.');
    expect(disabled.querySelector('.sr-only')?.textContent).toContain('No working copy.');
    disabled.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.picked()).toBeNull();
    items()[2].click();
    fixture.detectChanges();
    expect(fixture.componentInstance.picked()).toBe('cancel');
  });

  it('trigger has aria-haspopup, aria-expanded and an accessible name naming the row', async () => {
    const { trigger, key } = await render();
    expect(trigger.getAttribute('aria-label')).toBe('Actions for Login API');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(trigger.classList).toContain('icon-btn');
    key(trigger, 'Enter');
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    expect(document.querySelector('[role="menu"]')?.getAttribute('aria-label')).toBe('Actions for Login API');
  });
});
