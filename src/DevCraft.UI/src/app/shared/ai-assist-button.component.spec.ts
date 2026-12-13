import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AiAssistButtonComponent } from './ai-assist-button.component';
import { AssistApiStub, provideAssistApiStub } from './api-stub.testing';

@Component({
  imports: [AiAssistButtonComponent],
  template: `
    <section class="panel">
      <table>
        <tbody>
          <tr>
            <td class="right">
              @if (shown()) {
                <dc-ai-assist-button targetType="Repo" targetId="r1" label="api" />
              }
            </td>
          </tr>
        </tbody>
      </table>
    </section>
  `,
})
class HostComponent {
  readonly shown = signal(true);
}

async function render() {
  const stub = new AssistApiStub();
  await TestBed.configureTestingModule({ imports: [HostComponent], providers: provideAssistApiStub(stub) }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  const element = fixture.nativeElement as HTMLElement;
  document.body.appendChild(element);
  fixture.detectChanges();
  await fixture.whenStable();
  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
    await fixture.whenStable();
  };
  const button = element.querySelector('button[data-ai-assist]') as HTMLButtonElement;
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement | null;
  const cancel = () => Array.from(dialog()!.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Cancel') as HTMLButtonElement;
  return { fixture, element, stub, settle, button, dialog, cancel };
}

describe('AiAssistButtonComponent (WI-150)', () => {
  afterEach(() => document.body.replaceChildren());

  it('TEST-027 the modal is portaled out of the clipped row and cleaned up on Cancel and on destroy', async () => {
    const { fixture, element, stub, settle, button, dialog, cancel } = await render();
    button.click();
    await settle();
    expect(dialog()?.closest('body > .dc-overlay-root')).not.toBeNull();
    expect(element.contains(dialog())).toBe(false);
    cancel().click();
    await settle();
    expect(dialog()).toBeNull();
    expect(document.querySelector('.dc-overlay-root')).toBeNull();

    button.click();
    await settle();
    expect(dialog()).not.toBeNull();
    fixture.componentInstance.shown.set(false);
    await settle();
    expect(dialog()).toBeNull();
    expect(document.querySelector('.dc-overlay-root')).toBeNull();
    expect(stub.launches).toEqual([]);
  });

  it('TEST-036 opening moves focus into the dialog; Cancel and a backdrop click return it to the button', async () => {
    const { settle, button, dialog, cancel } = await render();
    button.focus();
    button.click();
    await settle();
    expect(dialog()?.contains(document.activeElement)).toBe(true);
    cancel().click();
    await settle();
    expect(document.activeElement).toBe(button);

    button.click();
    await settle();
    expect(dialog()?.contains(document.activeElement)).toBe(true);
    (document.querySelector('.modal-backdrop') as HTMLElement).click();
    await settle();
    expect(dialog()).toBeNull();
    expect(document.activeElement).toBe(button);
  });
});
