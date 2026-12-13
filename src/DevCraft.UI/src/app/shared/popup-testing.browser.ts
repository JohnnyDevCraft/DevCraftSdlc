import { expect } from 'vitest';

/** Lets signals, effects, after-render hooks and resolved promises settle after an action. */
export async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }): Promise<void> {
  for (let i = 0; i < 3; i++) {
    fixture.detectChanges();
    await fixture.whenStable();
    await new Promise((resolve) => requestAnimationFrame(() => resolve(null)));
  }
}

/** The element at the centre of `el` is `el` or inside it, so a real click there reaches it (WI-150 hit-test). */
export function expectTopmost(el: Element): void {
  const rect = el.getBoundingClientRect();
  const x = rect.left + rect.width / 2;
  const y = rect.top + rect.height / 2;
  const hit = document.elementFromPoint(x, y);
  expect(hit && el.contains(hit), `topmost at ${Math.round(x)},${Math.round(y)} is ${describe(hit)}, not ${describe(el)}`).toBe(true);
}

/** The whole element lies inside the viewport. */
export function expectInsideViewport(el: Element): void {
  const rect = el.getBoundingClientRect();
  expect(rect.top).toBeGreaterThanOrEqual(-0.5);
  expect(rect.left).toBeGreaterThanOrEqual(-0.5);
  expect(rect.bottom).toBeLessThanOrEqual(window.innerHeight + 0.5);
  expect(rect.right).toBeLessThanOrEqual(window.innerWidth + 0.5);
}

function describe(el: Element | null): string {
  if (!el) return 'nothing';
  const id = el.id ? `#${el.id}` : '';
  const cls = el.classList.length ? `.${Array.from(el.classList).join('.')}` : '';
  return `${el.tagName.toLowerCase()}${id}${cls} "${(el.textContent ?? '').trim().slice(0, 30)}"`;
}
