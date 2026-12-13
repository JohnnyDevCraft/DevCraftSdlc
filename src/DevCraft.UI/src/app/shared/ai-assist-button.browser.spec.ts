import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { userEvent } from 'vitest/browser';
import { AiAssistButtonComponent } from './ai-assist-button.component';
import { AssistApiStub, provideAssistApiStub } from './api-stub.testing';
import { expectTopmost, settle } from './popup-testing.browser';

type Placement = 'row' | 'form-heading' | 'page-head';

/**
 * The AI Assistance button in each shape the app places it (WI-150 R11): a `td.right` cell of a table in a clipped
 * panel (Repos, Situational People / Log entry / Summary, Work Items list), a form heading in a panel (Projects edit),
 * and a page head outside any panel (Work Item Detail, Feature Detail, Situational). Another panel follows each.
 */
@Component({
  imports: [AiAssistButtonComponent],
  template: `
    @switch (placement()) {
      @case ('row') {
        <section class="panel crud" style="height: 140px">
          <div class="table-wrap">
            <table class="table">
              <tbody>
                <tr>
                  <td>api</td>
                  <td class="right"><dc-ai-assist-button targetType="Repo" targetId="r1" label="api" /></td>
                </tr>
              </tbody>
            </table>
          </div>
        </section>
      }
      @case ('form-heading') {
        <section class="panel pad" style="height: 140px">
          <form class="editor">
            <h3 class="label accent">Edit project <dc-ai-assist-button targetType="Project" targetId="p1" label="API" /></h3>
          </form>
        </section>
      }
      @case ('page-head') {
        <header class="page-head"><h1>Work Item</h1><dc-ai-assist-button targetType="WorkItem" targetId="w1" label="#7" /></header>
      }
    }
    <section class="panel pad" id="next" style="height: 1000px"><p>The next panel</p></section>
  `,
})
class PlacementHost {
  readonly placement = signal<Placement>('row');
}

let fixture: ComponentFixture<PlacementHost>;

async function render(placement: Placement) {
  const stub = new AssistApiStub();
  await TestBed.configureTestingModule({ imports: [PlacementHost], providers: provideAssistApiStub(stub) }).compileComponents();
  fixture = TestBed.createComponent(PlacementHost);
  fixture.componentInstance.placement.set(placement);
  document.body.appendChild(fixture.nativeElement as HTMLElement);
  fixture.detectChanges();
  await settle(fixture);
  return stub;
}

const button = () => document.querySelector('button[data-ai-assist]') as HTMLButtonElement;
const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement | null;
const cancel = () => Array.from(dialog()!.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Cancel') as HTMLButtonElement;

describe('AI Assistance modal in a real browser (WI-150)', () => {
  afterEach(() => {
    fixture?.destroy();
    document.body.replaceChildren();
  });

  for (const placement of ['row', 'form-heading', 'page-head'] as const) {
    it(`TEST-026 opened from a ${placement} it covers the viewport and Cancel is clickable`, async () => {
      const stub = await render(placement);
      await userEvent.click(button());
      await settle(fixture);
      const backdrop = document.querySelector('.modal-backdrop') as HTMLElement;
      for (const [x, y] of [[4, 4], [window.innerWidth - 4, 4], [4, window.innerHeight - 4], [window.innerWidth - 4, window.innerHeight - 4]]) {
        expect(backdrop.contains(document.elementFromPoint(x, y)), `backdrop at ${x},${y}`).toBe(true);
      }
      expectTopmost(cancel());
      await userEvent.click(cancel());
      await settle(fixture);
      expect(dialog()).toBeNull();
      expect(stub.launches).toEqual([]);
    });
  }

  it('TEST-037 a keyboard user lands in the portaled dialog, stays in it on Tab, and returns to the button', async () => {
    const stub = await render('row');
    button().focus();
    await userEvent.keyboard('{Enter}');
    await settle(fixture);
    const focused = document.activeElement as HTMLElement;
    expect(dialog()?.contains(focused)).toBe(true);
    expectTopmost(focused);
    await userEvent.keyboard('{Tab}');
    await settle(fixture);
    expect(dialog()?.contains(document.activeElement)).toBe(true);
    cancel().focus();
    await userEvent.keyboard('{Enter}');
    await settle(fixture);
    expect(dialog()).toBeNull();
    expect(document.activeElement).toBe(button());
    expect(stub.launches).toEqual([]);
  });
});
